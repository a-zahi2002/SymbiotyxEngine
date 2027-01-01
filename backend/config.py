"""
config.py
---------
Centralized configuration for the SymbiotixEngine backend.
Tuned for low-latency, thermally efficient execution on laptop CPUs (e.g., Intel i7-1185G7 + Iris Xe).
"""

import os

PROJECT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))

# Webcam settings (640x480 capture, 320x240 GPU-resized inference @ 20 FPS for low CPU usage)
CAMERA_INDEX = 0
FRAME_WIDTH = 640
FRAME_HEIGHT = 480
INFERENCE_WIDTH = 320
INFERENCE_HEIGHT = 240
TARGET_CV_FPS = 20
OPENCV_NUM_THREADS = 2
USE_OPENCL_GPU = True
USE_OPENVINO_GPU = True

# Hand tracking settings (MediaPipe Tasks HandLandmarker)
MAX_HANDS = 2
MIN_DETECTION_CONFIDENCE = 0.65
MIN_PRESENCE_CONFIDENCE = 0.60
MIN_TRACKING_CONFIDENCE = 0.60

# Model paths
HAND_LANDMARKER_MODEL_PATH = os.path.join(PROJECT_ROOT, "backend", "models", "hand_landmarker.task")
NPZ_GESTURE_MODEL_PATH = os.path.join(PROJECT_ROOT, "backend", "models", "gesture_model.npz")
ONNX_GESTURE_MODEL_PATH = os.path.join(PROJECT_ROOT, "backend", "models", "gesture_model.onnx")
ONNX_CLASS_MAP_PATH = os.path.join(PROJECT_ROOT, "backend", "models", "gesture_classes.json")
PYTORCH_GESTURE_MODEL_PATH = os.path.join(PROJECT_ROOT, "backend", "models", "gesture_model.pth")

# Server settings
WS_HOST = "0.0.0.0"
WS_PORT = 8000

# Optional subsystems (kept lightweight for laptop shared-TDP headroom)
ENABLE_AUDIO_DEFAULT = True
ENABLE_VFX2D_DEFAULT = False
