"""
SymbiotixEngine - Webcam Gesture Capture Module (MediaPipe Tasks API)

Captures hand gesture data using OpenCV and MediaPipe Tasks HandLandmarker.
Supports both LIVE_STREAM (asynchronous, non-blocking for real-time inference)
and VIDEO (synchronous, deterministic for dataset recording) modes.
Compatible with mediapipe 0.10.30+ (where mp.solutions was removed).

Controls:
    r - Start recording gesture
    s - Stop recording and save data
    q - Quit application

Usage:
    python backend/capture/webcam_capture.py
"""

import cv2
import mediapipe as mp
import json
import os
import time
import sys
import threading
from typing import TypedDict, List, Any, Optional

class LandmarkDict(TypedDict):
    id: int
    x: float
    y: float
    z: float

class WristAbsoluteDict(TypedDict):
    x: float
    y: float
    z: float

class HandDataDict(TypedDict):
    hand: str
    landmarks: List[LandmarkDict]
    wrist_absolute: WristAbsoluteDict


# ─────────────────────────── Path Configuration ───────────────────────────

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))

if PROJECT_ROOT not in sys.path:
    sys.path.insert(0, PROJECT_ROOT)

from backend.capture.sequence_buffer import SequenceBuffer
import backend.config as config


# ─────────────────────────── Constants ───────────────────────────

CAMERA_INDEX = config.CAMERA_INDEX
CAMERA_WIDTH = config.FRAME_WIDTH
CAMERA_HEIGHT = config.FRAME_HEIGHT
MIN_DETECTION_CONFIDENCE = config.MIN_DETECTION_CONFIDENCE
MIN_PRESENCE_CONFIDENCE = config.MIN_PRESENCE_CONFIDENCE
MIN_TRACKING_CONFIDENCE = config.MIN_TRACKING_CONFIDENCE
MAX_NUM_HANDS = config.MAX_HANDS

DATA_RAW_DIR = os.path.join(PROJECT_ROOT, "data", "raw")
VALID_HANDS = ("left", "right", "both")
VALID_SPEEDS = ("slow", "medium", "fast")

# Configure OpenCV for low CPU contention & Intel Iris Xe OpenCL GPU preprocessing
cv2.setNumThreads(config.OPENCV_NUM_THREADS)
OPENCL_ACTIVE = False
if config.USE_OPENCL_GPU and cv2.ocl.haveOpenCL():
    cv2.ocl.setUseOpenCL(True)
    OPENCL_ACTIVE = cv2.ocl.useOpenCL()


def preprocess_frame_gpu(bgr_frame: Any, flip: bool = True, resize_to: tuple[int, int] | None = None) -> tuple[Any, Any]:
    """
    Runs mirror flip, RGB conversion, and optional downscaling on the Intel Iris Xe GPU
    via OpenCV OpenCL (cv2.UMat), keeping CPU usage minimal.
    Returns (display_bgr_numpy, inference_rgb_numpy).
    """
    if OPENCL_ACTIVE:
        u_frame = cv2.UMat(bgr_frame)
        if flip:
            u_frame = cv2.flip(u_frame, 1)
        display_bgr = u_frame.get()
        if resize_to is not None:
            u_small = cv2.resize(u_frame, resize_to, interpolation=cv2.INTER_LINEAR)
            u_rgb = cv2.cvtColor(u_small, cv2.COLOR_BGR2RGB)
        else:
            u_rgb = cv2.cvtColor(u_frame, cv2.COLOR_BGR2RGB)
        return display_bgr, u_rgb.get()

    display_bgr = cv2.flip(bgr_frame, 1) if flip else bgr_frame
    if resize_to is not None:
        small = cv2.resize(display_bgr, resize_to, interpolation=cv2.INTER_LINEAR)
        rgb = cv2.cvtColor(small, cv2.COLOR_BGR2RGB)
    else:
        rgb = cv2.cvtColor(display_bgr, cv2.COLOR_BGR2RGB)
    return display_bgr, rgb
# Standard 21-landmark MediaPipe Hand skeleton connections (no mp.solutions dependency)
HAND_CONNECTIONS = (
    (0, 1), (1, 2), (2, 3), (3, 4),          # Thumb
    (0, 5), (5, 6), (6, 7), (7, 8),          # Index
    (5, 9), (9, 10), (10, 11), (11, 12),     # Middle
    (9, 13), (13, 14), (14, 15), (15, 16),   # Ring
    (13, 17), (0, 17), (17, 18), (18, 19), (19, 20),  # Pinky + Palm base
)


# ─────────────────────────── MediaPipe Tasks Wrapper ───────────────────────────

class HandLandmarkerWrapper:
    """
    Clean wrapper around MediaPipe Tasks HandLandmarker supporting both
    LIVE_STREAM (async non-blocking) and VIDEO (synchronous) modes.
    """

    def __init__(
        self,
        model_path: Optional[str] = None,
        max_num_hands: int = MAX_NUM_HANDS,
        min_detection_confidence: float = MIN_DETECTION_CONFIDENCE,
        min_presence_confidence: float = MIN_PRESENCE_CONFIDENCE,
        min_tracking_confidence: float = MIN_TRACKING_CONFIDENCE,
        live_stream: bool = False,
    ) -> None:
        self.model_path = model_path or config.HAND_LANDMARKER_MODEL_PATH
        if not os.path.exists(self.model_path):
            raise FileNotFoundError(
                f"MediaPipe HandLandmarker model not found at: {self.model_path}\n"
                "Download float16/1/hand_landmarker.task into backend/models/hand_landmarker.task."
            )

        self.live_stream = live_stream
        self._lock = threading.Lock()
        self._latest_result: Any = None
        self._last_timestamp_ms: int = 0

        BaseOptions = mp.tasks.BaseOptions
        HandLandmarker = mp.tasks.vision.HandLandmarker
        HandLandmarkerOptions = mp.tasks.vision.HandLandmarkerOptions
        VisionRunningMode = mp.tasks.vision.RunningMode

        if live_stream:
            options = HandLandmarkerOptions(
                base_options=BaseOptions(model_asset_path=self.model_path),
                running_mode=VisionRunningMode.LIVE_STREAM,
                num_hands=max_num_hands,
                min_hand_detection_confidence=min_detection_confidence,
                min_hand_presence_confidence=min_presence_confidence,
                min_tracking_confidence=min_tracking_confidence,
                result_callback=self._on_live_result,
            )
        else:
            options = HandLandmarkerOptions(
                base_options=BaseOptions(model_asset_path=self.model_path),
                running_mode=VisionRunningMode.VIDEO,
                num_hands=max_num_hands,
                min_hand_detection_confidence=min_detection_confidence,
                min_hand_presence_confidence=min_presence_confidence,
                min_tracking_confidence=min_tracking_confidence,
            )

        self._landmarker = HandLandmarker.create_from_options(options)

    def _on_live_result(self, result: Any, output_image: Any, timestamp_ms: int) -> None:
        with self._lock:
            self._latest_result = result

    def _next_timestamp_ms(self) -> int:
        ts = int(time.monotonic() * 1000)
        if ts <= self._last_timestamp_ms:
            ts = self._last_timestamp_ms + 1
        self._last_timestamp_ms = ts
        return ts

    def process(self, bgr_frame: Any, rgb_frame: Any = None) -> Any:
        """Process a BGR (or pre-converted GPU-resized RGB) frame and return the latest HandLandmarkerResult."""
        if rgb_frame is None:
            _, rgb_frame = preprocess_frame_gpu(
                bgr_frame,
                flip=False,
                resize_to=(config.INFERENCE_WIDTH, config.INFERENCE_HEIGHT),
            )
        mp_image = mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb_frame)
        ts = self._next_timestamp_ms()

        if self.live_stream:
            self._landmarker.detect_async(mp_image, ts)
            with self._lock:
                return self._latest_result
        else:
            return self._landmarker.detect_for_video(mp_image, ts)

    def close(self) -> None:
        if self._landmarker is not None:
            self._landmarker.close()
            self._landmarker = None


# ─────────────────────────── Camera Setup ───────────────────────────

def initialize_camera(index: int = CAMERA_INDEX, width: int = CAMERA_WIDTH, height: int = CAMERA_HEIGHT):
    """Open the webcam at an efficient resolution (default 640x480)."""
    if sys.platform == "win32":
        cap = cv2.VideoCapture(index, cv2.CAP_DSHOW)
        if not cap.isOpened():
            cap = cv2.VideoCapture(index)
    else:
        cap = cv2.VideoCapture(index)

    if not cap.isOpened():
        raise RuntimeError(
            f"[ERROR] Cannot open camera at index {index}. "
            "Check that a webcam is connected and not in use by another application."
        )

    cap.set(cv2.CAP_PROP_FRAME_WIDTH, width)
    cap.set(cv2.CAP_PROP_FRAME_HEIGHT, height)
    cap.set(cv2.CAP_PROP_FPS, config.TARGET_CV_FPS)
    # Minimize internal OpenCV frame queue to eliminate capture latency
    cap.set(cv2.CAP_PROP_BUFFERSIZE, 1)

    actual_w = int(cap.get(cv2.CAP_PROP_FRAME_WIDTH))
    actual_h = int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT))
    print(f"[INFO] Camera opened at {actual_w}x{actual_h}")

    return cap


# ─────────────────────────── MediaPipe Setup ───────────────────────────

def initialize_hands(live_stream: bool = False):
    """Create and return a GPU-accelerated OpenVINO HandTracker (Intel Iris Xe)
    when available, falling back seamlessly to MediaPipe Tasks HandLandmarker (CPU).

    Returns:
        Tuple of (tracker, None, HAND_CONNECTIONS) for backward compatibility.
    """
    if config.USE_OPENVINO_GPU:
        try:
            from backend.capture.openvino_hand_tracker import OpenVINOHandTracker

            ov_tracker = OpenVINOHandTracker(device="GPU", max_num_hands=MAX_NUM_HANDS)
            if ov_tracker.device == "GPU":
                print("[INFO] Using Intel OpenVINO GPU HandTracker (Intel Iris Xe hardware acceleration)")
                return ov_tracker, None, HAND_CONNECTIONS
        except Exception as e:
            print(f"[WARN] OpenVINO GPU tracker unavailable ({e}). Falling back to MediaPipe CPU.")

    wrapper = HandLandmarkerWrapper(live_stream=live_stream)
    mode_label = "LIVE_STREAM" if live_stream else "VIDEO"
    print(f"[INFO] MediaPipe Tasks HandLandmarker initialized ({mode_label} mode)")
    return wrapper, None, HAND_CONNECTIONS


# ─────────────────────────── Frame Processing ───────────────────────────

def process_frame(frame, hands: HandLandmarkerWrapper, rgb_frame=None):
    """Run MediaPipe hand detection on a single BGR (or GPU-preprocessed RGB) frame."""
    return hands.process(frame, rgb_frame=rgb_frame)


def extract_landmarks(results: Any) -> List[HandDataDict]:
    """Extract wrist-relative landmark data + absolute wrist coords from HandLandmarkerResult."""
    if results is None:
        return []

    hand_landmarks_list = getattr(results, "hand_landmarks", None)
    handedness_list = getattr(results, "handedness", None)

    if not hand_landmarks_list or not handedness_list:
        return []

    hands_data: List[HandDataDict] = []

    for hand_landmarks, handedness in zip(hand_landmarks_list, handedness_list):
        # MediaPipe Tasks handedness category_name is "Left" or "Right"
        label = handedness[0].category_name.lower() if handedness else "right"

        wrist_lm = hand_landmarks[0]

        landmarks: List[LandmarkDict] = []
        for idx, lm in enumerate(hand_landmarks):
            landmarks.append({
                "id": idx,
                "x": round(float(lm.x - wrist_lm.x), 6),
                "y": round(float(lm.y - wrist_lm.y), 6),
                "z": round(float(lm.z - wrist_lm.z), 6),
            })

        hands_data.append({
            "hand": label,
            "landmarks": landmarks,
            "wrist_absolute": {
                "x": round(float(wrist_lm.x), 6),
                "y": round(float(wrist_lm.y), 6),
                "z": round(float(wrist_lm.z), 6),
            },
        })

    return hands_data


def draw_landmarks(frame, results, mp_drawing=None, mp_hands=None):
    """Draw detected hand landmarks and connections directly with OpenCV."""
    if results is None:
        return

    hand_landmarks_list = getattr(results, "hand_landmarks", None)
    if not hand_landmarks_list:
        return

    h, w = frame.shape[:2]
    connections = mp_hands if isinstance(mp_hands, (tuple, list)) else HAND_CONNECTIONS

    for hand_landmarks in hand_landmarks_list:
        pts = [(int(lm.x * w), int(lm.y * h)) for lm in hand_landmarks]

        for start_idx, end_idx in connections:
            if start_idx < len(pts) and end_idx < len(pts):
                cv2.line(frame, pts[start_idx], pts[end_idx], (230, 230, 230), 2, cv2.LINE_AA)

        for px, py in pts:
            cv2.circle(frame, (px, py), 3, (0, 255, 128), -1, cv2.LINE_AA)


# ─────────────────────────── Recording & Saving ───────────────────────────

def get_recording_metadata():
    """Prompt the user for recording metadata via terminal input."""
    print("\n" + "=" * 50)
    print("  SAVE RECORDING")
    print("=" * 50)

    username = input("  Username: ").strip()
    if not username:
        print("[WARN] Empty username — recording discarded.")
        return None

    gesture_name = input("  Gesture name: ").strip()
    if not gesture_name:
        print("[WARN] Empty gesture name — recording discarded.")
        return None

    hand_used = input(f"  Hand used ({'/'.join(VALID_HANDS)}): ").strip().lower()
    if hand_used not in VALID_HANDS:
        print(f"[WARN] Invalid hand '{hand_used}'. Defaulting to 'right'.")
        hand_used = "right"

    speed_label = input(f"  Speed ({'/'.join(VALID_SPEEDS)}): ").strip().lower()
    if speed_label not in VALID_SPEEDS:
        print(f"[WARN] Invalid speed '{speed_label}'. Defaulting to 'medium'.")
        speed_label = "medium"

    return {
        "username": username,
        "gesture_name": gesture_name,
        "hand_used": hand_used,
        "speed_label": speed_label,
    }


def save_recording(frames_data, metadata):
    """Save recorded frames data as a formatted JSON file."""
    if not frames_data:
        print("[WARN] No frame data to save.")
        return None

    output_dir = os.path.join(
        DATA_RAW_DIR,
        metadata["username"],
        metadata["gesture_name"],
    )
    os.makedirs(output_dir, exist_ok=True)

    timestamp_str = str(int(time.time()))
    filename = f"{metadata['hand_used']}_{metadata['speed_label']}_{timestamp_str}.json"
    filepath = os.path.join(output_dir, filename)

    output_payload = {
        "metadata": {
            "username": metadata["username"],
            "gesture_name": metadata["gesture_name"],
            "hand_used": metadata["hand_used"],
            "speed_label": metadata["speed_label"],
            "total_frames": len(frames_data),
            "recorded_at": time.strftime("%Y-%m-%dT%H:%M:%S"),
        },
        "frames": frames_data,
    }

    try:
        with open(filepath, "w", encoding="utf-8") as f:
            json.dump(output_payload, f, indent=2, ensure_ascii=False)
        print(f"[INFO] Saved recording to: {filepath}")
        return filepath
    except OSError as e:
        print(f"[ERROR] Failed to save recording: {e}")
        return None


# ─────────────────────────── HUD Overlay ───────────────────────────

def draw_hud(frame, is_recording, frame_count):
    """Draw heads-up display info on the preview frame."""
    h, w = frame.shape[:2]
    cv2.rectangle(frame, (0, 0), (w, 40), (30, 30, 30), -1)
    cv2.putText(
        frame, "SymbiotixEngine Capture",
        (10, 28), cv2.FONT_HERSHEY_SIMPLEX, 0.65, (200, 200, 200), 1,
    )
    cv2.putText(
        frame, "R:Record  S:Stop  Q:Quit",
        (w - 280, 28), cv2.FONT_HERSHEY_SIMPLEX, 0.55, (180, 180, 180), 1,
    )

    if is_recording:
        cv2.circle(frame, (w - 300, 22), 7, (0, 0, 255), -1)
        cv2.putText(
            frame, f"REC {frame_count}",
            (w - 380, 28), cv2.FONT_HERSHEY_SIMPLEX, 0.55, (0, 0, 255), 2,
        )


# ─────────────────────────── Main Loop ───────────────────────────

def main():
    """Main application loop: capture -> detect -> display -> record."""
    print("=" * 50)
    print("  SymbiotixEngine — Webcam Gesture Capture")
    print("=" * 50)
    print("  Controls:")
    print("    r — Start recording")
    print("    s — Stop recording & save")
    print("    q — Quit")
    print("=" * 50 + "\n")

    cap = None
    hands = None

    try:
        cap = initialize_camera()
        hands, mp_drawing, mp_hands = initialize_hands(live_stream=False)

        is_recording = False
        buffer = SequenceBuffer()

        while True:
            ret, frame = cap.read()
            if not ret:
                print("[ERROR] Failed to read frame from camera.")
                break

            frame = cv2.flip(frame, 1)
            results = process_frame(frame, hands)
            draw_landmarks(frame, results, mp_drawing, mp_hands)

            if is_recording:
                hand_data_list = extract_landmarks(results)
                for hand_data in hand_data_list:
                    frame_record = {
                        "timestamp": round(time.time(), 4),
                        "hand": hand_data["hand"],
                        "landmarks": hand_data["landmarks"],
                        "wrist_absolute": hand_data["wrist_absolute"],
                    }
                    buffer.add_frame(frame_record)

            draw_hud(frame, is_recording, len(buffer))
            cv2.imshow("SymbiotixEngine Capture", frame)

            key = cv2.waitKey(1) & 0xFF
            if key == ord("r") and not is_recording:
                is_recording = True
                buffer.clear()
                print("[INFO] Recording started — perform your gesture now.")
            elif key == ord("s") and is_recording:
                is_recording = False
                print(f"[INFO] Recording stopped — {len(buffer)} frames captured.")
                metadata = get_recording_metadata()
                if metadata:
                    save_recording(buffer.get_sequence(), metadata)
                else:
                    print("[INFO] Recording discarded.")
                buffer.clear()
            elif key == ord("q"):
                print("[INFO] Quitting...")
                break

    except RuntimeError as e:
        print(str(e))
        sys.exit(1)
    except KeyboardInterrupt:
        print("\n[INFO] Interrupted by user.")
    except Exception as e:
        print(f"[ERROR] Unexpected error: {e}")
        sys.exit(1)
    finally:
        if hands:
            hands.close()
            print("[INFO] MediaPipe HandLandmarker released.")
        if cap and cap.isOpened():
            cap.release()
            print("[INFO] Camera released.")
        cv2.destroyAllWindows()
        print("[INFO] All windows closed. Goodbye!")


if __name__ == "__main__":
    main()
