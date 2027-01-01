# System Architecture Overview

## Overview
**SymbiotixEngine** is a real-time multimodal HCI and Cultivation Gesture Magic engine connecting a Python computer-vision backend with a Unity 6 (URP) 3D frontend (**AetherUI**).

## Single-Process, Zero-IPC Backend (`start.py`)
To eliminate HTTP-per-frame overhead and keep CPU/GPU usage within a laptop's shared thermal envelope (e.g., Intel Core i7-1185G7 + Iris Xe):
1. **Background WebSocket Thread** (`backend/server/websocket_server.py`): FastAPI + Uvicorn runs in a lightweight daemon thread listening on `ws://localhost:8000/ws`.
2. **Main-Thread CV & Inference Loop** (`backend/server/inference_runner.py`):
   - **Capture**: OpenCV at `640×480 @ 30 FPS` (`CAP_DSHOW` on Windows, `BUFFERSIZE=1`).
   - **Tracking**: MediaPipe Tasks `HandLandmarker` (`RunningMode.LIVE_STREAM` with `backend/models/hand_landmarker.task`).
   - **Smoothing**: One-Euro 3D landmark filter (`backend/filters/one_euro_filter.py`) + 3-frame mudra consensus smoother.
   - **Recognition Engines**:
     - Static 11-Mudra palm-normalized geometric engine (`backend/core/gesture_engine.py`).
     - Hybrid Dynamic Gesture Engine (`backend/gestures/dynamic_gesture_engine.py`) fusing kinematic rules with a compact pure-NumPy 1-layer GRU (`backend/models/gesture_model.npz`, < 0.2 ms CPU inference, zero PyTorch runtime overhead).
     - $1 2D Rune Recognizer (`backend/runes/dollar_one_recognizer.py`).
     - Dual-Hand Engine (`backend/dual_hand/dual_hand_engine.py`) & Combo Engine (`backend/combos/combo_engine.py`).
   - **Intensity & Qi State Machine**: Wrist-absolute velocity (`backend/intensity/intensity_analysis.py`) drives live intensity and `SpellEngine` (`IDLE → PREPARING → GATHERING_QI → CHARGING → CASTING → COOLDOWN`) via `EventBus`.
   - **Direct Dispatch**: Events broadcast directly via `broadcast_sync()` (`asyncio.run_coroutine_threadsafe`) with < 1 ms latency.

## Unity 6 Frontend (`unity/AetherUI`)
- **`CommandReceiver.cs`**: NativeWebSocket client on `BackendReceiver` with auto-reconnect, `Application.runInBackground = true`, and 60 FPS frame pacing (`Application.targetFrameRate = 60`).
- **`OrbEffects.cs`**: Smoothly tracks hand coordinates, drives HDR emission via `MaterialPropertyBlock`, holds spell colors on cast, and delegates to `SpellEffectsManager`.
- **`SpellEffectsManager.cs`**: Procedural 3D VFX for all 10 cultivation spells using cached shared materials and re-triggerable `CameraShake`.
- **`CultivationHUD.cs`**: Zero-asset runtime overlay displaying connection status, mudra, Qi energy bar, active/cast spell, and FPS (`H` to toggle).
