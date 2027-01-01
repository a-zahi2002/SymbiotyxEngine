"""
websocket_server.py
-------------------
FastAPI WebSocket server for SymbiotixEngine.

Runs on localhost:8000 with /ws for Unity (AetherUI) clients, plus /status and /send_command.
Supports zero-IPC in-process execution when started in a background thread from start.py
via `start_server_in_background()` + `broadcast_sync(payload)` (<1ms latency).
"""

import asyncio
import json
import os
import sys
import threading
import time
from contextlib import asynccontextmanager

if sys.platform == "win32":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    if hasattr(sys.stderr, "reconfigure"):
        sys.stderr.reconfigure(encoding="utf-8")

from fastapi import FastAPI, WebSocket, WebSocketDisconnect
from fastapi.responses import JSONResponse

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
if PROJECT_ROOT not in sys.path:
    sys.path.insert(0, PROJECT_ROOT)

import backend.config as config


class ConnectionManager:
    def __init__(self) -> None:
        self.active_connections: list[WebSocket] = []

    async def connect(self, websocket: WebSocket) -> None:
        await websocket.accept()
        self.active_connections.append(websocket)
        client = websocket.client
        host = client.host if client else "unknown"
        port = client.port if client else 0
        print(f"[WS] Client connected: {host}:{port} (total: {len(self.active_connections)})")

    def disconnect(self, websocket: WebSocket) -> None:
        if websocket in self.active_connections:
            self.active_connections.remove(websocket)
        client = websocket.client
        host = client.host if client else "unknown"
        port = client.port if client else 0
        print(f"[WS] Client disconnected: {host}:{port} (total: {len(self.active_connections)})")

    async def broadcast(self, data: dict) -> None:
        if not self.active_connections:
            return
        stale: list[WebSocket] = []
        for connection in list(self.active_connections):
            try:
                await connection.send_json(data)
            except Exception:
                stale.append(connection)
        for ws in stale:
            if ws in self.active_connections:
                self.active_connections.remove(ws)

    @property
    def client_count(self) -> int:
        return len(self.active_connections)


manager = ConnectionManager()
app_loop: asyncio.AbstractEventLoop | None = None
_server_ready = threading.Event()
_uvicorn_server = None


def broadcast_sync(payload: dict) -> bool:
    """
    Zero-IPC thread-safe broadcast from the main-thread CV loop to all Unity WebSocket clients.
    Returns True if scheduled, False if no clients or loop not ready.
    """
    if app_loop is None or not app_loop.is_running():
        return False
    if manager.client_count == 0:
        return False
    asyncio.run_coroutine_threadsafe(manager.broadcast(payload), app_loop)
    return True


@asynccontextmanager
async def lifespan(app: FastAPI):
    global app_loop
    app_loop = asyncio.get_running_loop()
    _server_ready.set()
    print("=" * 55)
    print("  SymbiotixEngine WebSocket Server Ready")
    print(f"  WebSocket : ws://localhost:{config.WS_PORT}/ws")
    print(f"  Status    : http://localhost:{config.WS_PORT}/status")
    print("=" * 55)
    yield
    print("[WS] Server shutting down...")
    _server_ready.clear()


app = FastAPI(
    title="SymbiotixEngine WebSocket Server",
    version="1.0.0",
    lifespan=lifespan,
)


@app.websocket("/ws")
async def websocket_endpoint(websocket: WebSocket):
    await manager.connect(websocket)
    try:
        while True:
            data = await websocket.receive_text()
            print(f"[WS] Received from client: {data}")
    except WebSocketDisconnect:
        manager.disconnect(websocket)
    except Exception as e:
        print(f"[WS] Unexpected error: {e}")
        manager.disconnect(websocket)


@app.post("/send_command")
async def send_command(
    command: str = "idle",
    intensity: float = 0.0,
    gesture: str = "UNKNOWN",
    dynamic_gesture: str = "none",
    rune: str = "NONE",
    spell: str = "NONE",
    active_spell: str = "NONE",
    state: str = "IDLE",
    qi_level: float = 0.0,
    velocity: float = 0.0,
    confidence: float = 0.0,
    hand_x: float = 0.5,
    hand_y: float = 0.5,
    hand_z: float = 0.0,
    has_hand: bool = False,
    is_drawing: bool = False,
    draw_x: float = 0.5,
    draw_y: float = 0.5,
    rune_progress: float = 0.0,
):
    payload = {
        "command": command,
        "intensity": round(intensity, 4),
        "gesture": gesture,
        "dynamic_gesture": dynamic_gesture,
        "rune": rune,
        "spell": spell,
        "active_spell": active_spell,
        "state": state,
        "qi_level": round(qi_level, 2),
        "velocity": round(velocity, 4),
        "confidence": round(confidence, 4),
        "hand_x": round(hand_x, 4),
        "hand_y": round(hand_y, 4),
        "hand_z": round(hand_z, 4),
        "has_hand": has_hand,
        "is_drawing": is_drawing,
        "draw_x": round(draw_x, 4),
        "draw_y": round(draw_y, 4),
        "rune_progress": round(rune_progress, 3),
    }
    await manager.broadcast(payload)
    return JSONResponse(content={"status": "sent", "clients": manager.client_count, "payload": payload})


@app.get("/status")
async def server_status():
    return {
        "status": "running",
        "connected_clients": manager.client_count,
        "server_time": time.strftime("%Y-%m-%d %H:%M:%S"),
    }


def start_server_in_background(host: str = config.WS_HOST, port: int = config.WS_PORT) -> threading.Thread:
    """
    Start Uvicorn in a daemon thread so OpenCV can run on the main thread (Windows-safe)
    with zero-IPC direct in-process broadcasting.
    """
    import uvicorn

    global _uvicorn_server
    uv_config = uvicorn.Config(
        app=app,
        host=host,
        port=port,
        log_level="warning",
        access_log=False,
    )
    server = uvicorn.Server(uv_config)
    # Disable signal handlers in background thread (main thread handles Ctrl+C)
    server.install_signal_handlers = lambda: None
    _uvicorn_server = server

    thread = threading.Thread(target=server.run, name="UvicornServerThread", daemon=True)
    thread.start()
    _server_ready.wait(timeout=5.0)
    return thread


def stop_background_server() -> None:
    if _uvicorn_server is not None:
        _uvicorn_server.should_exit = True


if __name__ == "__main__":
    import uvicorn

    uvicorn.run(
        "backend.server.websocket_server:app",
        host=config.WS_HOST,
        port=config.WS_PORT,
        reload=False,
        log_level="info",
    )
