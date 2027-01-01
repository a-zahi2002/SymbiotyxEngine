"""
start.py
--------
SymbiotixEngine — Single-Process, Zero-IPC Launcher

Runs the FastAPI/Uvicorn WebSocket server in a lightweight background daemon thread
while executing the MediaPipe Tasks HandLandmarker + OpenCV inference loop on the
main thread (Windows-safe, <1ms Python->Unity latency, low CPU/RAM overhead).

Usage:
    python start.py
    python start.py --no-audio
    python start.py --vfx2d
    python start.py --headless
    python start.py --demo
"""

import argparse
import os
import sys

if sys.platform == "win32":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    if hasattr(sys.stderr, "reconfigure"):
        sys.stderr.reconfigure(encoding="utf-8")

PROJECT_ROOT = os.path.dirname(os.path.abspath(__file__))
if PROJECT_ROOT not in sys.path:
    sys.path.insert(0, PROJECT_ROOT)

import backend.config as config
from backend.server.websocket_server import (
    broadcast_sync,
    start_server_in_background,
    stop_background_server,
)
from backend.server.inference_runner import run_inference


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="SymbiotixEngine — Real-Time HCI & Cultivation Magic Server")
    parser.add_argument("--host", default=config.WS_HOST, help="Server bind host (default: 0.0.0.0)")
    parser.add_argument("--port", type=int, default=config.WS_PORT, help="Server port (default: 8000)")
    parser.add_argument("--camera", type=int, default=config.CAMERA_INDEX, help="Webcam index (default: 0)")
    parser.add_argument("--no-audio", action="store_true", help="Disable backend sound effects")
    parser.add_argument("--vfx2d", action="store_true", help="Enable optional 2D Pygame/Arcade VFX window")
    parser.add_argument("--headless", action="store_true", help="Run without OpenCV preview window")
    parser.add_argument("--demo", action="store_true", help="Run simulated spell demo mode (no webcam)")
    return parser.parse_args()


def main() -> None:
    args = parse_args()

    print("=" * 60)
    print("  SymbiotixEngine — Single-Process Low-Latency Launcher")
    print("=" * 60)
    print(f"  WebSocket endpoint : ws://localhost:{args.port}/ws")
    print(f"  Status endpoint    : http://localhost:{args.port}/status")
    print(f"  Camera resolution  : {config.FRAME_WIDTH}x{config.FRAME_HEIGHT} @ {config.TARGET_CV_FPS} FPS")
    print(f"  Audio feedback     : {'ON' if not args.no_audio else 'OFF'}")
    print(f"  2D VFX Window      : {'ON' if args.vfx2d else 'OFF (Unity primary)'}")
    print()
    print("  1. Open Unity (AetherUI) -> MainScene -> Press Play")
    print("  2. Perform hand mudras, runes, combos, or dynamic swipes")
    print("  3. Press Q in the camera window or Ctrl+C to stop")
    print("=" * 60)
    print()

    start_server_in_background(host=args.host, port=args.port)

    try:
        run_inference(
            broadcast_fn=broadcast_sync,
            camera_index=args.camera,
            enable_audio=not args.no_audio,
            enable_vfx2d=args.vfx2d,
            headless=args.headless,
            demo_mode=args.demo,
        )
    finally:
        stop_background_server()
        print("[START] SymbiotixEngine stopped cleanly.")


if __name__ == "__main__":
    main()
