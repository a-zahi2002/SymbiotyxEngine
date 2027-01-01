"""
openvino_hand_tracker.py
------------------------
Hardware-accelerated 21-landmark Hand Tracker running directly on
Intel Iris Xe (iGPU) via Intel OpenVINO GPU plugin (FP16).

Uses the exact two-stage MediaPipe architecture extracted from hand_landmarker.task:
  1. hand_detector.tflite (192x192, 2016 anchors) -> runs ONLY when acquiring a new hand
     or periodically checking for a second hand (~27ms on Iris Xe).
  2. hand_landmarks_detector.tflite (224x224) -> runs on tracked hand ROIs (~9ms on Iris Xe!).

Returns a MediaPipe-compatible result object (.hand_landmarks, .handedness) so all
downstream SymbiotixEngine modules work seamlessly with zero changes.
"""

import math
import os
from dataclasses import dataclass
from typing import Any, List, Optional, Tuple

import cv2
import numpy as np

import backend.config as config


@dataclass
class _Landmark:
    x: float
    y: float
    z: float


@dataclass
class _Category:
    category_name: str
    score: float


@dataclass
class OpenVINOHandResult:
    hand_landmarks: List[List[_Landmark]]
    handedness: List[List[_Category]]


def _generate_palm_anchors_192() -> np.ndarray:
    """
    Generate the exact 2016 SSD anchors for MediaPipe Palm Detector v2 (192x192):
      - Stride 8  (24x24 grid) x 2 anchors = 1152
      - Stride 16 (12x12 grid) x 6 anchors = 864
    Returns array of shape (2016, 2) with (cx, cy) in [0, 1].
    """
    anchors = []
    for grid_size, num_per_cell in ((24, 2), (12, 6)):
        for y in range(grid_size):
            cy = (y + 0.5) / grid_size
            for x in range(grid_size):
                cx = (x + 0.5) / grid_size
                for _ in range(num_per_cell):
                    anchors.append((cx, cy))
    return np.array(anchors, dtype=np.float32)


def _sigmoid(x: np.ndarray) -> np.ndarray:
    return 1.0 / (1.0 + np.exp(-np.clip(x, -20.0, 20.0)))


def _nms_boxes(boxes: np.ndarray, scores: np.ndarray, iou_thresh: float = 0.3, max_keep: int = 2) -> List[int]:
    if len(boxes) == 0:
        return []
    order = np.argsort(scores)[::-1]
    keep: List[int] = []
    while len(order) > 0 and len(keep) < max_keep:
        i = int(order[0])
        keep.append(i)
        if len(order) == 1:
            break
        rest = order[1:]
        xx1 = np.maximum(boxes[i, 0], boxes[rest, 0])
        yy1 = np.maximum(boxes[i, 1], boxes[rest, 1])
        xx2 = np.minimum(boxes[i, 2], boxes[rest, 2])
        yy2 = np.minimum(boxes[i, 3], boxes[rest, 3])
        inter = np.maximum(0.0, xx2 - xx1) * np.maximum(0.0, yy2 - yy1)
        area_i = (boxes[i, 2] - boxes[i, 0]) * (boxes[i, 3] - boxes[i, 1])
        area_r = (boxes[rest, 2] - boxes[rest, 0]) * (boxes[rest, 3] - boxes[rest, 1])
        iou = inter / np.maximum(area_i + area_r - inter, 1e-6)
        order = rest[iou < iou_thresh]
    return keep


class OpenVINOHandTracker:
    """
    Drop-in GPU-accelerated replacement for MediaPipe HandLandmarker on Intel Iris Xe.
    """

    def __init__(
        self,
        model_dir: Optional[str] = None,
        device: str = "GPU",
        max_num_hands: int = config.MAX_HANDS,
        min_detection_confidence: float = 0.45,
        min_presence_confidence: float = 0.50,
    ) -> None:
        import openvino as ov

        self.model_dir = model_dir or os.path.join(config.PROJECT_ROOT, "backend", "models", "openvino")
        self.cache_dir = os.path.join(self.model_dir, "cache")
        os.makedirs(self.cache_dir, exist_ok=True)

        det_path = os.path.join(self.model_dir, "hand_detector.tflite")
        lm_path = os.path.join(self.model_dir, "hand_landmarks_detector.tflite")
        if not os.path.exists(det_path) or not os.path.exists(lm_path):
            # Auto-extract .tflite models from hand_landmarker.task archive if needed
            if os.path.exists(config.HAND_LANDMARKER_MODEL_PATH):
                import zipfile
                os.makedirs(self.model_dir, exist_ok=True)
                with zipfile.ZipFile(config.HAND_LANDMARKER_MODEL_PATH, "r") as zf:
                    zf.extractall(self.model_dir)
            if not os.path.exists(det_path) or not os.path.exists(lm_path):
                raise FileNotFoundError(f"OpenVINO TFLite models not found in {self.model_dir}")

        self.max_num_hands = max_num_hands
        self.min_det_conf = min_detection_confidence
        self.min_pres_conf = min_presence_confidence

        core = ov.Core()
        available = core.available_devices
        self.device = device if device in available else "CPU"

        compile_cfg = {
            "PERFORMANCE_HINT": "LATENCY",
            "PERFORMANCE_HINT_NUM_REQUESTS": 1,
            "CACHE_DIR": self.cache_dir,
        }
        if self.device == "GPU":
            compile_cfg["INFERENCE_PRECISION_HINT"] = "f16"
            # Prevent Intel GPU driver from busy-spin-waiting on CPU while Iris Xe computes
            compile_cfg["GPU_HOST_TASK_PRIORITY"] = "LOW"
            compile_cfg["GPU_QUEUE_THROTTLE"] = "MEDIUM"

        det_model = core.read_model(det_path)
        lm_model = core.read_model(lm_path)
        self.det_compiled = core.compile_model(det_model, self.device, compile_cfg)
        self.lm_compiled = core.compile_model(lm_model, self.device, compile_cfg)
        self.det_req = self.det_compiled.create_infer_request()
        self.lm_req = self.lm_compiled.create_infer_request()

        self.anchors = _generate_palm_anchors_192()
        # Tracked ROIs: list of (cx_px, cy_px, size_px, rotation_rad)
        self._tracked_rois: List[Tuple[float, float, float, float]] = []
        self._frame_counter = 0

        dev_name = core.get_property(self.device, "FULL_DEVICE_NAME")
        print(f"[OpenVINO] HandTracker compiled on {self.device}: {dev_name}")

    def _letterbox(self, rgb: np.ndarray, target_size: int) -> Tuple[np.ndarray, float, float, float]:
        """Square letterbox preserving aspect ratio. Returns (padded, scale, pad_x, pad_y)."""
        h, w = rgb.shape[:2]
        scale = target_size / max(h, w)
        nw, nh = int(round(w * scale)), int(round(h * scale))
        resized = cv2.resize(rgb, (nw, nh), interpolation=cv2.INTER_LINEAR)
        pad_x = (target_size - nw) // 2
        pad_y = (target_size - nh) // 2
        canvas = np.zeros((target_size, target_size, 3), dtype=np.uint8)
        canvas[pad_y:pad_y + nh, pad_x:pad_x + nw] = resized
        return canvas, scale, float(pad_x), float(pad_y)

    def _detect_palms(self, rgb: np.ndarray) -> List[Tuple[float, float, float, float]]:
        """Run 192x192 palm detector on Intel Iris Xe GPU and return rotated hand ROIs."""
        h, w = rgb.shape[:2]
        canvas, scale, pad_x, pad_y = self._letterbox(rgb, 192)
        inp = (canvas.astype(np.float32) / 255.0)[None, ...]

        self.det_req.infer({0: inp})
        raw_boxes = self.det_req.get_output_tensor(0).data[0]     # (2016, 18)
        raw_scores = self.det_req.get_output_tensor(1).data[0, :, 0]  # (2016,)

        scores = _sigmoid(raw_scores)
        mask = scores >= self.min_det_conf
        if not np.any(mask):
            return []

        idxs = np.where(mask)[0]
        sel_scores = scores[idxs]
        sel_boxes = raw_boxes[idxs]
        sel_anchors = self.anchors[idxs]

        # Decode boxes in 192x192 normalized letterbox coords
        cx = sel_anchors[:, 0] + sel_boxes[:, 0] / 192.0
        cy = sel_anchors[:, 1] + sel_boxes[:, 1] / 192.0
        bw = sel_boxes[:, 2] / 192.0
        bh = sel_boxes[:, 3] / 192.0

        xyxy = np.stack([cx - bw * 0.5, cy - bh * 0.5, cx + bw * 0.5, cy + bh * 0.5], axis=1)
        keep = _nms_boxes(xyxy, sel_scores, iou_thresh=0.3, max_keep=self.max_num_hands)

        rois: List[Tuple[float, float, float, float]] = []
        for k in keep:
            # Keypoint 0 (wrist) & Keypoint 2 (middle MCP) for hand orientation
            kp0_x = (sel_anchors[k, 0] + sel_boxes[k, 4] / 192.0) * 192.0
            kp0_y = (sel_anchors[k, 1] + sel_boxes[k, 5] / 192.0) * 192.0
            kp2_x = (sel_anchors[k, 0] + sel_boxes[k, 8] / 192.0) * 192.0
            kp2_y = (sel_anchors[k, 1] + sel_boxes[k, 9] / 192.0) * 192.0

            # Convert center & size back to original RGB image pixels
            c_x_px = (cx[k] * 192.0 - pad_x) / scale
            c_y_px = (cy[k] * 192.0 - pad_y) / scale
            box_size_px = max(bw[k], bh[k]) * 192.0 / scale

            # Rotation so wrist -> middle MCP points straight UP (-Y)
            angle = math.atan2(kp2_y - kp0_y, kp2_x - kp0_x) + math.pi * 0.5

            # Shift box center along hand up-axis to cover fingers
            shift = 0.5 * box_size_px
            c_x_px += shift * math.sin(angle)
            c_y_px -= shift * math.cos(angle)
            roi_size = max(box_size_px * 2.6, 64.0)
            rois.append((c_x_px, c_y_px, roi_size, angle))

        return rois

    def _run_landmarks(
        self, rgb: np.ndarray, roi: Tuple[float, float, float, float]
    ) -> Optional[Tuple[List[_Landmark], _Category, Tuple[float, float, float, float]]]:
        """Crop rotated 224x224 ROI, run landmark CNN on Iris Xe GPU, and unproject 21 landmarks."""
        h, w = rgb.shape[:2]
        cx, cy, size, angle = roi

        # Build affine transform mapping ROI -> 224x224 upright square
        cos_a = math.cos(-angle)
        sin_a = math.sin(-angle)
        scale = 224.0 / max(size, 1.0)
        M = np.array([
            [cos_a * scale, -sin_a * scale, 112.0 - (cx * cos_a - cy * sin_a) * scale],
            [sin_a * scale,  cos_a * scale, 112.0 - (cx * sin_a + cy * cos_a) * scale],
        ], dtype=np.float32)

        crop = cv2.warpAffine(rgb, M, (224, 224), flags=cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT)
        inp = (crop.astype(np.float32) / 255.0)[None, ...]

        self.lm_req.infer({0: inp})
        raw_lms = self.lm_req.get_output_tensor(0).data[0].reshape(21, 3)  # (21, 3) in [0..224]
        presence = float(self.lm_req.get_output_tensor(1).data.flat[0])
        handedness_val = float(self.lm_req.get_output_tensor(2).data.flat[0])

        if presence < self.min_pres_conf:
            return None

        # Invert affine matrix to map crop coords back to original image pixels
        M_inv = cv2.invertAffineTransform(M)
        ones = np.ones((21, 1), dtype=np.float32)
        pts_crop = np.hstack([raw_lms[:, :2], ones])  # (21, 3)
        pts_img = pts_crop @ M_inv.T                  # (21, 2)

        landmarks: List[_Landmark] = []
        for i in range(21):
            nx = float(pts_img[i, 0] / w)
            ny = float(pts_img[i, 1] / h)
            nz = float(raw_lms[i, 2] / (224.0 * max(w / size, 1e-4)))
            landmarks.append(_Landmark(x=nx, y=ny, z=nz))

        # MediaPipe handedness: >0.5 -> Right (for mirrored selfie image)
        label = "Right" if handedness_val >= 0.5 else "Left"
        cat = _Category(category_name=label, score=handedness_val if label == "Right" else 1.0 - handedness_val)

        # Compute tight next-frame ROI from detected landmarks (avoids re-running palm detector!)
        min_x, max_x = float(np.min(pts_img[:, 0])), float(np.max(pts_img[:, 0]))
        min_y, max_y = float(np.min(pts_img[:, 1])), float(np.max(pts_img[:, 1]))
        next_cx = 0.5 * (min_x + max_x)
        next_cy = 0.5 * (min_y + max_y)
        next_size = max(max(max_x - min_x, max_y - min_y) * 1.95, 72.0)
        next_angle = math.atan2(pts_img[9, 1] - pts_img[0, 1], pts_img[9, 0] - pts_img[0, 0]) + math.pi * 0.5

        return landmarks, cat, (next_cx, next_cy, next_size, next_angle)

    def process(self, bgr_frame: Any, rgb_frame: Any = None) -> OpenVINOHandResult:
        """Process a frame on Intel Iris Xe GPU and return MediaPipe-compatible landmarks."""
        if rgb_frame is None:
            rgb = cv2.cvtColor(bgr_frame, cv2.COLOR_BGR2RGB)
        else:
            rgb = rgb_frame

        self._frame_counter += 1

        # Check for a 2nd hand every 3 frames (~0.15s) for near-instant dual-hand pickup
        need_detect = (
            len(self._tracked_rois) == 0
            or (len(self._tracked_rois) < self.max_num_hands and self._frame_counter % 3 == 0)
        )
        if need_detect:
            detected_rois = self._detect_palms(rgb)
            if len(self._tracked_rois) == 0:
                self._tracked_rois = detected_rois
            else:
                # Merge any newly detected hand (tight 0.22 radius so close dual-hand mudras never merge)
                for droi in detected_rois:
                    if len(self._tracked_rois) >= self.max_num_hands:
                        break
                    is_dup = any(
                        math.hypot(droi[0] - troi[0], droi[1] - troi[1]) < 0.22 * max(droi[2], troi[2])
                        for troi in self._tracked_rois
                    )
                    if not is_dup:
                        self._tracked_rois.append(droi)

        out_landmarks: List[List[_Landmark]] = []
        out_handedness: List[List[_Category]] = []
        next_rois: List[Tuple[float, float, float, float]] = []

        for roi in self._tracked_rois:
            res = self._run_landmarks(rgb, roi)
            if res is not None:
                lms, cat, nroi = res
                out_landmarks.append(lms)
                out_handedness.append([cat])
                next_rois.append(nroi)

        # If 2 hands are detected with the same handedness label, disambiguate by screen X
        # (in mirrored view: user's left hand is on the left side of screen, right on the right)
        if len(out_landmarks) == 2 and out_handedness[0][0].category_name == out_handedness[1][0].category_name:
            if out_landmarks[0][0].x < out_landmarks[1][0].x:
                out_handedness[0][0].category_name = "Left"
                out_handedness[1][0].category_name = "Right"
            else:
                out_handedness[0][0].category_name = "Right"
                out_handedness[1][0].category_name = "Left"

        self._tracked_rois = next_rois
        return OpenVINOHandResult(hand_landmarks=out_landmarks, handedness=out_handedness)

    def close(self) -> None:
        self._tracked_rois.clear()
