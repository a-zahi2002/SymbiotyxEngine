# WebSocket & Networking Integration

## Overview
SymbiotixEngine uses a full-duplex WebSocket server (`ws://localhost:8000/ws`) powered by FastAPI + Uvicorn, running in a daemon thread inside the same Python process as the main-thread OpenCV inference loop (`start.py`).

## Zero-IPC Broadcast
Instead of serializing HTTP requests across subprocesses, `inference_runner.py` invokes `broadcast_sync(payload)` directly, scheduling `manager.broadcast(payload)` on Uvicorn's `asyncio` loop via `asyncio.run_coroutine_threadsafe`.

## JSON Payload Schema
```json
{
  "command": "fireball",
  "intensity": 2.15,
  "gesture": "OPEN_PALM",
  "dynamic_gesture": "none",
  "rune": "FIRE_CIRCLE",
  "spell": "FIREBALL",
  "active_spell": "FIREBALL",
  "state": "CASTING",
  "qi_level": 20.0,
  "velocity": 0.84,
  "confidence": 0.95,
  "hand_x": 0.52,
  "hand_y": 0.44,
  "hand_z": -0.02,
  "has_hand": true
}
```

## Endpoints
- `ws://localhost:8000/ws` — Real-time stream consumed by Unity's `CommandReceiver.cs`.
- `GET http://localhost:8000/status` — Health check returning connected client count and timestamp.
- `POST http://localhost:8000/send_command` — Manual/external broadcast trigger for testing and automation.
