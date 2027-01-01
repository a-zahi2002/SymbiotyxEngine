# Computer Vision & Capture Pipeline

## Overview
The computer vision pipeline extracts 3D hand landmarks from webcam video using **OpenCV** (`640×480 @ 30 FPS`, `CAP_DSHOW` on Windows) and **MediaPipe Tasks `HandLandmarker`** (`RunningMode.LIVE_STREAM`).

## Pipeline Stages
1. **Frame Acquisition (`initialize_camera`)**: Captures mirrored frames at `640×480` with `CAP_PROP_BUFFERSIZE = 1` to minimize capture queue lag and reduce pixel workload by ~67% compared to 720p.
2. **Asynchronous Hand Tracking (`HandLandmarkerWrapper`)**: Uses `backend/models/hand_landmarker.task` via `detect_async(mp_image, timestamp_ms)` so MediaPipe inference never stalls the OpenCV UI loop.
3. **Landmark Extraction & One-Euro Filtering**:
   - `extract_landmarks()` outputs 21 wrist-relative landmarks plus `wrist_absolute` (`x, y, z`).
   - `HandLandmarksFilter` applies per-coordinate adaptive One-Euro smoothing to eliminate jitter.
4. **Static Mudras & Temporal Consensus**:
   - `GestureEngine` classifies all 11 mudras using palm-size-normalized thresholds (`dist(wrist, middle_mcp)`), making detection invariant to hand-to-camera distance.
   - `GestureSmoother` applies a 3-frame majority-vote filter to suppress single-frame flickers.
5. **Velocity & Qi Energy**:
   - `intensity_analysis.compute_frame_velocity()` computes true 3D wrist speed from `wrist_absolute`, driving live intensity and `SpellEngine` Qi gathering.
6. **Dynamic Gestures & Runes**:
   - `POINTING` / `PINCH` trajectories feed `DollarOneRecognizer` ($1 2D stroke recognizer).
   - Completed gesture windows feed `HybridDynamicGestureEngine`, which fuses kinematic rules with the pure-NumPy GRU (`backend/models/gesture_model.npz`, < 0.2 ms CPU inference).
