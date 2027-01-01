# Webcam & Dataset Capture Instructions

## Prerequisites
- Python **3.10, 3.11, or 3.12** (recommended: 3.12)
- Visual C++ Redistributable (x64) on Windows: https://aka.ms/vs/17/release/vc_redist.x64.exe
- MediaPipe Tasks model at `backend/models/hand_landmarker.task`

## Setup
```powershell
python -m venv .venv
.venv\Scripts\activate
pip install -r requirements.txt
```

## Verify Installation
```powershell
.venv\Scripts\python tests/test_cultivation_system.py
```

## Capture Raw Gestures
```powershell
# Interactive webcam capture (R: Record, S: Stop & Save, Q: Quit)
.venv\Scripts\python backend/capture/webcam_capture.py

# Augmented dataset capture (captures 50-frame samples + 5 augmentations each)
.venv\Scripts\python backend/capture/dataset_capture.py
```
