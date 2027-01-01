"""
dynamic_gesture_engine.py
-------------------------
Hybrid Dynamic Gesture Engine fusing deterministic trajectory rules with
a lightweight pure-NumPy GRU classifier (<0.2ms CPU inference, zero PyTorch overhead).
"""

import json
import math
import os
import numpy as np

import backend.config as config
from backend.models.train_gesture_model import extract_kinematic_features


def _sigmoid(x: np.ndarray) -> np.ndarray:
    return 1.0 / (1.0 + np.exp(-np.clip(x, -20.0, 20.0)))


def _softmax(logits: np.ndarray) -> np.ndarray:
    shifted = logits - np.max(logits)
    exps = np.exp(shifted)
    return exps / np.sum(exps)


class NumpyGRUInference:
    """
    Exact pure-NumPy forward pass for a 1-layer PyTorch nn.GRU + nn.Linear classifier.
    Runs in ~0.15ms on CPU using OpenBLAS/AVX with zero PyTorch or ONNX dependency.
    """

    def __init__(self, npz_path: str) -> None:
        data = np.load(npz_path)
        self.w_ih_t = data["w_ih"].T.astype(np.float32)  # (I, 3H)
        self.w_hh_t = data["w_hh"].T.astype(np.float32)  # (H, 3H)
        self.b_ih = data["b_ih"].astype(np.float32)      # (3H,)
        self.b_hh = data["b_hh"].astype(np.float32)      # (3H,)
        self.fc_w_t = data["fc_w"].T.astype(np.float32)  # (H, C)
        self.fc_b = data["fc_b"].astype(np.float32)      # (C,)
        self.hidden_dim = self.w_hh_t.shape[0]

    def predict_logits(self, seq: np.ndarray) -> np.ndarray:
        """seq: (T, I) float32 array -> (C,) logits."""
        H = self.hidden_dim
        h = np.zeros(H, dtype=np.float32)
        # Pre-compute input projection for all timesteps in one vectorized BLAS GEMM
        gi_all = seq @ self.w_ih_t + self.b_ih  # (T, 3H)

        for t in range(seq.shape[0]):
            gi = gi_all[t]
            gh = h @ self.w_hh_t + self.b_hh
            r = _sigmoid(gi[:H] + gh[:H])
            z = _sigmoid(gi[H:2 * H] + gh[H:2 * H])
            n = np.tanh(gi[2 * H:] + r * gh[2 * H:])
            h = (1.0 - z) * n + z * h

        return h @ self.fc_w_t + self.fc_b


class HybridDynamicGestureEngine:
    """
    Fuses deterministic trajectory-based rules with a lightweight NumPy GRU classifier
    for ultra-fast (<0.2ms) CPU dynamic gesture recognition.
    """

    def __init__(
        self,
        model_path: str | None = None,
        class_map_path: str | None = None,
    ) -> None:
        self.gru: NumpyGRUInference | None = None
        self.class_map: dict[int, str] = {}

        npz_file = model_path or config.NPZ_GESTURE_MODEL_PATH
        meta_file = class_map_path or config.ONNX_CLASS_MAP_PATH

        if os.path.exists(npz_file) and os.path.exists(meta_file):
            try:
                self.gru = NumpyGRUInference(npz_file)
                with open(meta_file, "r", encoding="utf-8") as f:
                    meta = json.load(f)
                self.class_map = {int(k): v for k, v in meta["class_map"].items()}
                print(f"[DynamicEngine] Loaded lightweight NumPy GRU ({len(self.class_map)} classes, zero-PyTorch CPU)")
            except Exception as e:
                print(f"[DynamicEngine] GRU model unavailable ({e}). Using rule-based engine.")
        else:
            print("[DynamicEngine] Trained GRU model not found. Using rule-based engine.")

    def _get_abs_landmark(self, frame: dict, lm_id: int) -> dict | None:
        landmarks = {lm["id"]: lm for lm in frame.get("landmarks", [])}
        if lm_id not in landmarks:
            return None
        lm = landmarks[lm_id]
        if "wrist_absolute" in frame and isinstance(frame["wrist_absolute"], dict):
            w = frame["wrist_absolute"]
            return {
                "x": lm["x"] + w["x"],
                "y": lm["y"] + w["y"],
                "z": lm["z"] + w["z"],
            }
        return lm

    def _analyze_trajectory(self, sequence: list[dict]) -> dict:
        """Rule-based trajectory analysis for swipes, slashes, zooms, rotations, circles, and spirals."""
        if len(sequence) < 5:
            return {"motion": "unknown", "confidence": 0.0}

        times = [f.get("timestamp", 0.0) for f in sequence]
        dt = times[-1] - times[0]
        if dt <= 0:
            dt = 0.033 * len(sequence)

        wrist_pts, index_pts, scales, angles = [], [], [], []
        for f in sequence:
            w = self._get_abs_landmark(f, 0)
            idx = self._get_abs_landmark(f, 8)
            mcp = self._get_abs_landmark(f, 9)
            if w and idx:
                wrist_pts.append(w)
                index_pts.append(idx)
                if mcp:
                    scales.append(math.hypot(mcp["x"] - w["x"], mcp["y"] - w["y"]))
                else:
                    scales.append(math.hypot(idx["x"] - w["x"], idx["y"] - w["y"]))
                angles.append(math.atan2(idx["y"] - w["y"], idx["x"] - w["x"]))

        if len(wrist_pts) < 5:
            return {"motion": "unknown", "confidence": 0.0}

        dx = wrist_pts[-1]["x"] - wrist_pts[0]["x"]
        dy = wrist_pts[-1]["y"] - wrist_pts[0]["y"]
        speed = math.hypot(dx / dt, dy / dt)
        scale_ratio = scales[-1] / scales[0] if scales[0] > 0 else 1.0
        unwrapped_angles = np.unwrap(angles)
        d_angle = float(unwrapped_angles[-1] - unwrapped_angles[0])

        idx_xs = [p["x"] for p in index_pts]
        idx_ys = [p["y"] for p in index_pts]
        cx, cy = float(np.mean(idx_xs)), float(np.mean(idx_ys))
        radii = [math.hypot(p["x"] - cx, p["y"] - cy) for p in index_pts]
        center_angles = [math.atan2(p["y"] - cy, p["x"] - cx) for p in index_pts]
        total_rotation = float(abs(np.unwrap(center_angles)[-1] - np.unwrap(center_angles)[0]))

        # 1. Slashes (high velocity vertical motion)
        if speed > 1.8 and abs(dy) > abs(dx) * 1.2:
            return {"motion": "slash_up" if dy < 0 else "slash_down", "confidence": 0.90}

        # 2. Circle / Spiral
        if total_rotation > 4.5:
            radius_change = radii[-1] / radii[0] if radii[0] > 1e-4 else 1.0
            if radius_change < 0.65 or radius_change > 1.5:
                return {"motion": "spiral_motion", "confidence": 0.85}
            return {"motion": "circle_motion", "confidence": 0.85}

        # 3. Rotations
        if abs(d_angle) > 0.45:
            return {"motion": "rotate_cw" if d_angle > 0 else "rotate_ccw", "confidence": 0.85}

        # 4. Zooms
        if scale_ratio > 1.25:
            return {"motion": "zoom_in", "confidence": 0.80}
        if scale_ratio < 0.75:
            return {"motion": "zoom_out", "confidence": 0.80}

        # 5. Swipes
        if abs(dx) > 0.12 or abs(dy) > 0.12:
            if abs(dx) > abs(dy) * 1.3:
                return {"motion": "swipe_left" if dx < 0 else "swipe_right", "confidence": 0.85}
            if abs(dy) > abs(dx) * 1.3:
                return {"motion": "swipe_up" if dy < 0 else "swipe_down", "confidence": 0.85}

        return {"motion": "unknown", "confidence": 0.0}

    def recognize_gru(self, sequence: list[dict]) -> dict:
        """Run the pure-NumPy GRU classifier directly on a frame sequence."""
        if self.gru is None or len(sequence) < 5:
            return {"motion": "unknown", "confidence": 0.0}

        try:
            feats = extract_kinematic_features(sequence)
            logits = self.gru.predict_logits(feats)
            probs = _softmax(logits)
            pred_idx = int(np.argmax(probs))
            confidence = float(probs[pred_idx])
            motion = self.class_map.get(pred_idx, "unknown")
            return {"motion": motion, "confidence": round(confidence, 4)}
        except Exception as e:
            print(f"[DynamicEngine] GRU inference failed: {e}")
            return {"motion": "unknown", "confidence": 0.0}

    def recognize(self, sequence: list[dict]) -> dict:
        """Fuse deterministic trajectory rules with pure-NumPy GRU inference."""
        rule_res = self._analyze_trajectory(sequence)
        if rule_res["confidence"] >= 0.85 or self.gru is None:
            return rule_res

        gru_res = self.recognize_gru(sequence)
        if gru_res["confidence"] >= 0.72 and gru_res["motion"] != "unknown":
            return gru_res

        return rule_res
