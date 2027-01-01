"""
gesture_engine.py
-----------------
Expanded static gesture engine using scale- and rotation-invariant geometric rules.
Identifies all 11 cultivation mudras from hand landmarks with palm-size normalization
and optional temporal consensus smoothing to eliminate single-frame flicker.
"""

from collections import deque, Counter


class GestureSmoother:
    """
    Lightweight temporal majority-vote filter to prevent single-frame mudra flickering.
    """

    def __init__(self, window_size: int = 3) -> None:
        self.window_size = max(1, window_size)
        self._history: deque[str] = deque(maxlen=self.window_size)

    def smooth(self, gesture: str) -> str:
        self._history.append(gesture)
        if len(self._history) < self.window_size:
            return gesture
        most_common, count = Counter(self._history).most_common(1)[0]
        if count >= (self.window_size // 2) + 1:
            return most_common
        return gesture

    def reset(self) -> None:
        self._history.clear()


class GestureEngine:
    """
    Analyzes hand landmarks provided by MediaPipe to detect finger states
    and classify all 11 static cultivation mudras using palm-normalized thresholds.
    """

    def __init__(self) -> None:
        pass

    def analyze(self, landmarks: list) -> dict:
        """
        Processes a list of 21 landmarks to determine which fingers are extended
        and classifies the overall static gesture.

        Args:
            landmarks (list): A list of dictionaries, each containing 'id', 'x', 'y', 'z'.

        Returns:
            dict: Gesture name, confidence, and internal finger states.
        """
        if not landmarks or len(landmarks) < 21:
            return {
                "gesture": "UNKNOWN",
                "confidence": 0.0,
                "thumb": False, "index": False, "middle": False,
                "ring": False, "pinky": False,
            }

        lm_dict = {lm["id"]: lm for lm in landmarks}

        # Translate landmarks so wrist (0) is at (0, 0, 0)
        wrist = lm_dict.get(0, {"x": 0.0, "y": 0.0, "z": 0.0})
        wx, wy, wz = wrist["x"], wrist["y"], wrist["z"]

        coords = {
            lm_id: {
                "x": lm["x"] - wx,
                "y": lm["y"] - wy,
                "z": lm["z"] - wz,
            }
            for lm_id, lm in lm_dict.items()
        }

        def get_dist(id1: int, id2: int) -> float:
            c1, c2 = coords[id1], coords[id2]
            return ((c1["x"] - c2["x"]) ** 2 + (c1["y"] - c2["y"]) ** 2 + (c1["z"] - c2["z"]) ** 2) ** 0.5

        # Palm size reference: distance from wrist (0) to middle MCP (9).
        # Normalizing distance thresholds by palm_size makes detection distance-invariant.
        palm_size = get_dist(0, 9)
        if palm_size < 1e-4:
            palm_size = 0.1  # safe fallback for degenerate synthetic data

        # Finger extension ratios (already scale-invariant)
        idx_ratio = get_dist(8, 5) / max(get_dist(6, 5), 1e-5)
        mid_ratio = get_dist(12, 9) / max(get_dist(10, 9), 1e-5)
        rng_ratio = get_dist(16, 13) / max(get_dist(14, 13), 1e-5)
        pnk_ratio = get_dist(20, 17) / max(get_dist(18, 17), 1e-5)
        thb_ratio = get_dist(4, 2) / max(get_dist(3, 2), 1e-5)

        index_up = idx_ratio > 1.25
        middle_up = mid_ratio > 1.25
        ring_up = rng_ratio > 1.25
        pinky_up = pnk_ratio > 1.25

        # Thumb extended: tip far from MCP 2 AND separated from Index MCP 5 (palm-normalized)
        thumb_up = thb_ratio > 1.15 and (get_dist(4, 5) / palm_size) > 0.62

        # Semi-bent claw states for TIGER_SEAL
        index_semi = 0.92 <= idx_ratio <= 1.25
        middle_semi = 0.92 <= mid_ratio <= 1.25
        ring_semi = 0.92 <= rng_ratio <= 1.25
        pinky_semi = 0.92 <= pnk_ratio <= 1.25

        # Palm-normalized pairwise distances
        index_middle_norm = get_dist(8, 12) / palm_size
        thumb_index_norm = get_dist(4, 8) / palm_size
        thumb_dy_norm = (coords[4]["y"] - coords[2]["y"]) / palm_size

        gesture = "UNKNOWN"
        confidence = 0.5

        # 1. PINCH: Thumb tip and index tip very close
        if thumb_index_norm < 0.35:
            gesture = "PINCH"
            confidence = 0.95

        # 2. OPEN_PALM: All 5 fingers extended
        elif index_up and middle_up and ring_up and pinky_up and thumb_up:
            gesture = "OPEN_PALM"
            confidence = 0.95

        # 3. SWORD_SIGN: Index & Middle extended and pressed together, Ring/Pinky folded
        elif index_up and middle_up and not ring_up and not pinky_up and index_middle_norm < 0.42:
            gesture = "SWORD_SIGN"
            confidence = 0.95

        # 4. PEACE_SIGN: Index & Middle extended and spread, Thumb extended, Ring/Pinky folded
        elif index_up and middle_up and not ring_up and not pinky_up and thumb_up and index_middle_norm >= 0.42:
            gesture = "PEACE_SIGN"
            confidence = 0.90

        # 5. VICTORY: Index & Middle extended and spread, Thumb folded, Ring/Pinky folded
        elif index_up and middle_up and not ring_up and not pinky_up and not thumb_up and index_middle_norm >= 0.42:
            gesture = "VICTORY"
            confidence = 0.90

        # 6. LOTUS_SEAL: Thumb, Index, Pinky extended; Middle & Ring folded
        elif thumb_up and index_up and pinky_up and not middle_up and not ring_up:
            gesture = "LOTUS_SEAL"
            confidence = 0.95

        # 7. POINTING: Only Index extended
        elif index_up and not middle_up and not ring_up and not pinky_up:
            gesture = "POINTING"
            confidence = 0.95

        # 8. THUMB_UP: Thumb extended upward, other 4 fingers folded (checked BEFORE FIST!)
        elif thumb_up and not index_up and not middle_up and not ring_up and not pinky_up and thumb_dy_norm < -0.18:
            gesture = "THUMB_UP"
            confidence = 0.90

        # 9. THUMB_DOWN: Thumb extended downward, other 4 fingers folded (checked BEFORE FIST!)
        elif thumb_up and not index_up and not middle_up and not ring_up and not pinky_up and thumb_dy_norm > 0.18:
            gesture = "THUMB_DOWN"
            confidence = 0.90

        # 10. TIGER_SEAL: All 4 fingers semi-bent in a claw shape (checked BEFORE FIST!)
        elif index_semi and middle_semi and ring_semi and pinky_semi:
            gesture = "TIGER_SEAL"
            confidence = 0.85

        # 11. FIST: All 4 fingers folded (and not thumb_up/down or tiger_seal)
        elif not index_up and not middle_up and not ring_up and not pinky_up:
            gesture = "FIST"
            confidence = 0.95

        return {
            "gesture": gesture,
            "confidence": confidence,
            "thumb": bool(thumb_up),
            "index": bool(index_up),
            "middle": bool(middle_up),
            "ring": bool(ring_up),
            "pinky": bool(pinky_up),
        }
