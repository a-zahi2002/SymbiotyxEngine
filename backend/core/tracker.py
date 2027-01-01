"""
tracker.py
----------
Hand tracking logic using MediaPipe Tasks HandLandmarker.
Processes raw camera frames to detect and draw hand landmarks.
"""

import cv2
import numpy as np
from backend.capture.webcam_capture import (
    HandLandmarkerWrapper,
    draw_landmarks as _draw_landmarks,
    HAND_CONNECTIONS,
)


class HandTracker:
    """
    Wraps MediaPipe Tasks HandLandmarker to detect and draw landmarks on hand images.
    """

    def __init__(
        self,
        max_hands: int = 2,
        min_detection_confidence: float = 0.5,
        min_tracking_confidence: float = 0.5,
        live_stream: bool = False,
    ) -> None:
        self.landmarker = HandLandmarkerWrapper(
            max_num_hands=max_hands,
            min_detection_confidence=min_detection_confidence,
            min_tracking_confidence=min_tracking_confidence,
            live_stream=live_stream,
        )
        self._last_result = None

    def process(self, frame: np.ndarray) -> list:
        """Process a BGR frame and return a list of detected hand landmark lists."""
        result = self.landmarker.process(frame)
        self._last_result = result
        if result is not None and getattr(result, "hand_landmarks", None):
            return result.hand_landmarks
        return []

    def draw_landmarks(self, frame: np.ndarray, landmarks_list: list | None = None) -> None:
        """Draw detected landmarks and connections on the provided frame."""
        if self._last_result is not None:
            _draw_landmarks(frame, self._last_result, None, HAND_CONNECTIONS)
            return

        if not landmarks_list:
            return

        h, w = frame.shape[:2]
        for hand_landmarks in landmarks_list:
            pts = [(int(lm.x * w), int(lm.y * h)) for lm in hand_landmarks]
            for s, e in HAND_CONNECTIONS:
                if s < len(pts) and e < len(pts):
                    cv2.line(frame, pts[s], pts[e], (230, 230, 230), 2, cv2.LINE_AA)
            for px, py in pts:
                cv2.circle(frame, (px, py), 3, (0, 255, 128), -1, cv2.LINE_AA)

    def close(self) -> None:
        self.landmarker.close()
