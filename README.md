# SymbiotixEngine

[![Python Version](https://img.shields.io/badge/python-3.10%20%7C%203.11%20%7C%203.12-blue)](https://www.python.org/)
[![FastAPI](https://img.shields.io/badge/FastAPI-0.104.0+-009688.svg?style=flat&logo=FastAPI&logoColor=white)](https://fastapi.tiangolo.com/)
[![MediaPipe](https://img.shields.io/badge/MediaPipe%20Tasks-0.10.30+-007ACC?logo=google&logoColor=white)](https://developers.google.com/mediapipe)
[![Unity](https://img.shields.io/badge/Unity-6000.5%20(URP)-000000?logo=unity&logoColor=white)](https://unity.com/)

**SymbiotixEngine** is a low-latency, multimodal Human-Computer Interaction (HCI) and **Cultivation Gesture Magic Engine** that bridges real-time computer vision, hybrid neural/geometric gesture recognition, and Unity 3D visualization (**AetherUI**).

Optimized for shared-TDP laptop CPUs & integrated GPUs (e.g., Intel Core i7 + Iris Xe): runs at **640×480 @ 30 FPS** with **zero-IPC in-process WebSocket dispatch (< 1 ms)** and a **< 0.2 ms pure-NumPy GRU classifier** (no PyTorch runtime overhead).

---

## Key Features

- **MediaPipe Tasks HandLandmarker (`LIVE_STREAM`)**: Asynchronous 21-landmark 3D tracking for up to 2 hands with One-Euro jitter filtering.
- **Distance-Invariant 11-Mudra Static Engine**: Palm-normalized geometric recognition (`OPEN_PALM`, `FIST`, `POINTING`, `SWORD_SIGN`, `PEACE_SIGN`, `VICTORY`, `LOTUS_SEAL`, `PINCH`, `THUMB_UP`, `THUMB_DOWN`, `TIGER_SEAL`) with 3-frame consensus smoothing.
- **Hybrid Dynamic Gesture Engine**: Fuses deterministic kinematic rules with a compact 1-layer **GRU** trained in PyTorch and exported to pure-NumPy (`gesture_model.npz`, ~18 KB) for sub-millisecond CPU inference across 12 dynamic motions.
- **$1 Rune Recognizer**: Real-time 2D air-drawn seal recognition (`FIRE_CIRCLE`, `TRIANGLE`, `SQUARE`, `STAR`, `SPIRAL`, `Z_SEAL`).
- **Dual-Hand, Combo & Qi Spell State Machine**:
  - 6-state Qi lifecycle: `IDLE → PREPARING → GATHERING_QI → CHARGING → CASTING → COOLDOWN`
  - 10 spells: `FIREBALL`, `SHIELD`, `ENERGY_SLASH`, `HEAL`, `LIGHTNING`, `AURA`, `DRAGON_SUMMON`, `MAGIC_FORMATION`, `EARTHQUAKE`, `BARRIER`.
  - Wrist-absolute velocity drives live intensity and motion-based Qi gathering.
- **Single-Process Low-Latency Bridge**: FastAPI/Uvicorn runs in a background daemon thread while OpenCV runs on the main thread (Windows-safe, zero HTTP-per-frame overhead).
- **AetherUI (Unity 6 URP)**: Procedural 3D VFX for all 10 spells with cached materials, 60 FPS laptop frame pacing, re-triggerable `CameraShake`, persistent orb spell glow, and a built-in **Cultivation HUD** (toggle with `H`).

---

## Quick Start

### 1. Backend Setup
```powershell
git clone https://github.com/a-zahi2002/SymbiotyxEngine.git
cd SymbiotyxEngine

python -m venv .venv
.venv\Scripts\activate
pip install -r requirements.txt
```

### 2. Launch the Engine
```powershell
python start.py
```
Optional flags:
- `python start.py --no-audio` — disable backend sound effects
- `python start.py --vfx2d` — enable optional 2D Pygame/Arcade VFX window
- `python start.py --headless` — run without OpenCV preview window
- `python start.py --demo` — broadcast simulated spells without a webcam

### 3. Connect Unity (AetherUI)
1. Open `unity/AetherUI` in Unity Hub (Unity `6000.5+`).
2. Open `Assets/Scenes/MainScene.unity`.
3. Press **Play** — `CommandReceiver` automatically connects to `ws://localhost:8000/ws`, binds `GestureOrb`, and displays the **Cultivation HUD** (press `H` to toggle).

### 4. Retraining the Dynamic GRU Model
Record custom gesture samples with `python backend/capture/dataset_capture.py`, then retrain and export the lightweight NumPy GRU:
```powershell
python backend/models/train_gesture_model.py
```

### 5. Running the Verification Suite
```powershell
python tests/test_cultivation_system.py
```

---

## Project Structure

```text
SymbiotyxEngine/
├── start.py                     # Single-process zero-IPC launcher
├── backend/
│   ├── config.py                # Centralized resolution, FPS, and model paths
│   ├── capture/                 # MediaPipe Tasks HandLandmarker, webcam & dataset capture
│   ├── core/                    # Camera, HandTracker, 11-mudra GestureEngine + smoother
│   ├── filters/                 # One-Euro 3D landmark smoothing filter
│   ├── intensity/               # Wrist-absolute velocity & spell effect scaling
│   ├── gestures/                # Hybrid rule + pure-NumPy GRU dynamic engine
│   ├── runes/                   # $1 2D stroke/rune recognizer
│   ├── dual_hand/               # Dual-hand mudra combinations
│   ├── combos/                  # Temporal mudra combo state machine
│   ├── spells/                  # 6-state Qi spell engine & 10-spell registry
│   ├── events/                  # Decoupled pub/sub EventBus
│   ├── audio/                   # Non-blocking Pygame/winsound AudioManager
│   ├── effects/                 # Opt-in 2D Pygame/Arcade VFX visualizer
│   ├── models/                  # GRU trainer, hand_landmarker.task, gesture_model.npz
│   └── server/                  # FastAPI WebSocket server & main-thread inference loop
├── unity/AetherUI/              # Unity 6 URP 3D client (CommandReceiver, OrbEffects, SpellEffectsManager, CultivationHUD)
├── data/                        # Raw and processed gesture datasets
├── docs/                        # Architecture and pipeline documentation
└── tests/                       # 10-test verification & latency benchmark suite
```

---

## License
This project is licensed under the MIT License — see [LICENSE](LICENSE) for details.
