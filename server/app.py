"""
Consent Camera Ops - Linux server

This server keeps track of online Windows clients, lets an operator request
camera access, receives JPEG frames over WebSocket, and shows them in a simple
browser UI.

Security model:
  - Device clients must provide OPS_SHARED_TOKEN.
  - Admin HTTP/WebSocket actions must provide OPS_ADMIN_TOKEN.
  - The server can only request video. The Windows client must ask the local
    logged-in user for consent before opening the camera.

Run:
  export OPS_SHARED_TOKEN="replace-with-a-long-random-device-token"
  export OPS_ADMIN_TOKEN="replace-with-a-long-random-admin-token"
  uvicorn app:app --host 0.0.0.0 --port 8000
"""

from __future__ import annotations

import asyncio
import base64
import json
import os
import secrets
import time
from dataclasses import dataclass, field
from typing import Dict, Optional, Set

from fastapi import FastAPI, HTTPException, Query, WebSocket, WebSocketDisconnect
from fastapi.responses import HTMLResponse, JSONResponse


SHARED_TOKEN = os.getenv("OPS_SHARED_TOKEN", "")
ADMIN_TOKEN = os.getenv("OPS_ADMIN_TOKEN", "")

if not SHARED_TOKEN or not ADMIN_TOKEN:
    raise RuntimeError("OPS_SHARED_TOKEN and OPS_ADMIN_TOKEN must be set before starting the server.")

app = FastAPI(title="Consent Camera Ops Server")


@dataclass
class DeviceState:
    """In-memory state for one connected Windows client."""

    device_id: str
    websocket: WebSocket
    name: str = ""
    connected_at: float = field(default_factory=time.time)
    last_seen: float = field(default_factory=time.time)
    streaming: bool = False
    active_session_id: Optional[str] = None
    last_frame_b64: Optional[str] = None
    last_frame_ts: Optional[float] = None
    last_error: Optional[str] = None


devices: Dict[str, DeviceState] = {}
viewers: Dict[str, Set[WebSocket]] = {}
state_lock = asyncio.Lock()


def require_admin(token: str) -> None:
    """Reject admin requests unless the configured admin token matches."""

    if not secrets.compare_digest(token or "", ADMIN_TOKEN):
        raise HTTPException(status_code=401, detail="invalid admin token")


def require_device_token(token: str) -> bool:
    """Constant-time token check for device WebSocket connections."""

    return secrets.compare_digest(token or "", SHARED_TOKEN)


async def send_device(device_id: str, payload: dict) -> None:
    """Send one JSON command to a connected device."""

    async with state_lock:
        device = devices.get(device_id)
    if not device:
        raise HTTPException(status_code=404, detail="device is not online")
    await device.websocket.send_text(json.dumps(payload, ensure_ascii=False))


async def broadcast_frame(device_id: str, frame_b64: str) -> None:
    """Forward a received frame to all active browser viewers."""

    dead: list[WebSocket] = []
    for viewer in list(viewers.get(device_id, set())):
        try:
            await viewer.send_text(frame_b64)
        except Exception:
            dead.append(viewer)
    for viewer in dead:
        viewers.get(device_id, set()).discard(viewer)


@app.get("/", response_class=HTMLResponse)
async def index() -> str:
    """Operator page. Put the admin token in the page field, not in source."""

    return """
<!doctype html>
<html lang="zh-CN">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1" />
  <title>Consent Camera Ops</title>
  <style>
    body { margin: 0; font-family: Segoe UI, Arial, sans-serif; background: #f6f7f9; color: #1d2433; }
    header { padding: 16px 22px; background: #fff; border-bottom: 1px solid #d9dee7; display: flex; gap: 12px; align-items: center; }
    header input { width: 320px; max-width: 45vw; padding: 8px 10px; border: 1px solid #c4cad4; border-radius: 6px; }
    main { display: grid; grid-template-columns: 360px 1fr; min-height: calc(100vh - 65px); }
    aside { padding: 16px; border-right: 1px solid #d9dee7; background: #fff; }
    section { padding: 16px; }
    button { padding: 8px 12px; border: 1px solid #b8c0cc; border-radius: 6px; background: #fff; cursor: pointer; }
    button.primary { background: #1769e0; color: white; border-color: #1769e0; }
    button.danger { background: #b42318; color: white; border-color: #b42318; }
    .device { border: 1px solid #d9dee7; border-radius: 8px; padding: 12px; margin-bottom: 10px; background: #fbfcfe; }
    .device h3 { margin: 0 0 6px; font-size: 15px; }
    .row { display: flex; gap: 8px; margin-top: 10px; flex-wrap: wrap; }
    canvas { width: 100%; max-width: 1280px; background: #0b0f18; border-radius: 8px; }
    .muted { color: #667085; font-size: 13px; }
    .status { margin: 8px 0 16px; color: #475467; }
  </style>
</head>
<body>
  <header>
    <strong>Consent Camera Ops</strong>
    <input id="token" type="password" placeholder="Admin token" />
    <button onclick="loadDevices()">刷新设备</button>
  </header>
  <main>
    <aside>
      <div id="devices"></div>
    </aside>
    <section>
      <div class="status" id="status">选择在线设备后可以请求摄像头。客户端本地用户同意后才会推流。</div>
      <canvas id="video" width="1280" height="720"></canvas>
    </section>
  </main>
<script>
let selectedDevice = null;
let viewerSocket = null;

function adminToken() {
  return document.getElementById("token").value;
}

async function loadDevices() {
  const res = await fetch(`/api/devices?token=${encodeURIComponent(adminToken())}`);
  if (!res.ok) {
    document.getElementById("devices").textContent = "认证失败或服务端不可用";
    return;
  }
  const data = await res.json();
  const root = document.getElementById("devices");
  root.innerHTML = "";
  for (const d of data.devices) {
    const box = document.createElement("div");
    box.className = "device";
    box.innerHTML = `
      <h3>${d.device_id}</h3>
      <div class="muted">${d.name || ""}</div>
      <div class="muted">在线 ${Math.round(Date.now()/1000 - d.connected_at)} 秒，推流：${d.streaming ? "是" : "否"}</div>
      <div class="row">
        <button class="primary">请求视频</button>
        <button>观看</button>
        <button class="danger">停止</button>
      </div>`;
    const [startBtn, watchBtn, stopBtn] = box.querySelectorAll("button");
    startBtn.onclick = () => requestStart(d.device_id);
    watchBtn.onclick = () => watch(d.device_id);
    stopBtn.onclick = () => requestStop(d.device_id);
    root.appendChild(box);
  }
}

async function requestStart(deviceId) {
  selectedDevice = deviceId;
  document.getElementById("status").textContent = `已向 ${deviceId} 发起请求，等待本地用户确认...`;
  await fetch(`/api/devices/${encodeURIComponent(deviceId)}/request-stream?token=${encodeURIComponent(adminToken())}`, { method: "POST" });
  watch(deviceId);
}

async function requestStop(deviceId) {
  await fetch(`/api/devices/${encodeURIComponent(deviceId)}/stop-stream?token=${encodeURIComponent(adminToken())}`, { method: "POST" });
  document.getElementById("status").textContent = `已请求 ${deviceId} 停止推流`;
}

function watch(deviceId) {
  selectedDevice = deviceId;
  if (viewerSocket) viewerSocket.close();
  const scheme = location.protocol === "https:" ? "wss" : "ws";
  viewerSocket = new WebSocket(`${scheme}://${location.host}/ws/viewer/${encodeURIComponent(deviceId)}?token=${encodeURIComponent(adminToken())}`);
  viewerSocket.onmessage = ev => drawFrame(ev.data);
  viewerSocket.onopen = () => document.getElementById("status").textContent = `正在观看 ${deviceId}`;
  viewerSocket.onclose = () => document.getElementById("status").textContent = `观看连接已关闭`;
}

function drawFrame(frameB64) {
  const img = new Image();
  img.onload = () => {
    const canvas = document.getElementById("video");
    const ctx = canvas.getContext("2d");
    canvas.width = img.width;
    canvas.height = img.height;
    ctx.drawImage(img, 0, 0);
  };
  img.src = `data:image/jpeg;base64,${frameB64}`;
}

setInterval(() => { if (adminToken()) loadDevices(); }, 5000);
</script>
</body>
</html>
"""


@app.get("/api/devices")
async def api_devices(token: str = Query(default="")) -> JSONResponse:
    """Return online device status for the operator UI."""

    require_admin(token)
    async with state_lock:
        payload = [
            {
                "device_id": d.device_id,
                "name": d.name,
                "connected_at": d.connected_at,
                "last_seen": d.last_seen,
                "streaming": d.streaming,
                "active_session_id": d.active_session_id,
                "last_frame_ts": d.last_frame_ts,
                "last_error": d.last_error,
            }
            for d in devices.values()
        ]
    return JSONResponse({"devices": payload})


@app.post("/api/devices/{device_id}/request-stream")
async def request_stream(device_id: str, token: str = Query(default="")) -> dict:
    """Ask a client to show local consent prompt and start streaming if allowed."""

    require_admin(token)
    session_id = secrets.token_urlsafe(16)
    await send_device(
        device_id,
        {
            "type": "request_stream",
            "session_id": session_id,
            "requested_at": time.time(),
            "message": "管理员请求临时打开摄像头用于运维协助。是否允许？",
        },
    )
    async with state_lock:
        if device_id in devices:
            devices[device_id].active_session_id = session_id
            devices[device_id].last_error = None
    return {"ok": True, "session_id": session_id}


@app.post("/api/devices/{device_id}/stop-stream")
async def stop_stream(device_id: str, token: str = Query(default="")) -> dict:
    """Ask a client to stop streaming immediately."""

    require_admin(token)
    await send_device(device_id, {"type": "stop_stream", "requested_at": time.time()})
    async with state_lock:
        if device_id in devices:
            devices[device_id].streaming = False
            devices[device_id].active_session_id = None
    return {"ok": True}


@app.websocket("/ws/client/{device_id}")
async def client_socket(websocket: WebSocket, device_id: str, token: str = Query(default="")) -> None:
    """Control channel used by one Windows service client."""

    if not require_device_token(token):
        await websocket.close(code=4401)
        return

    await websocket.accept()
    name = websocket.query_params.get("name", "")
    state = DeviceState(device_id=device_id, websocket=websocket, name=name)
    async with state_lock:
        old = devices.get(device_id)
        if old:
            try:
                await old.websocket.close(code=4000)
            except Exception:
                pass
        devices[device_id] = state

    try:
        while True:
            raw = await websocket.receive_text()
            msg = json.loads(raw)
            async with state_lock:
                current = devices.get(device_id)
                if current:
                    current.last_seen = time.time()
                    if msg.get("type") == "stream_started":
                        current.streaming = True
                        current.active_session_id = msg.get("session_id")
                        current.last_error = None
                    elif msg.get("type") in {"stream_stopped", "consent_denied"}:
                        current.streaming = False
                        current.active_session_id = None
                    elif msg.get("type") == "error":
                        current.last_error = msg.get("message", "unknown error")
    except WebSocketDisconnect:
        pass
    finally:
        async with state_lock:
            if devices.get(device_id) is state:
                devices.pop(device_id, None)


@app.websocket("/ws/stream/{device_id}")
async def stream_socket(
    websocket: WebSocket,
    device_id: str,
    token: str = Query(default=""),
    session_id: str = Query(default=""),
) -> None:
    """JPEG frame upload channel from the Windows service.

    The client sends binary JPEG frames. The server stores the latest frame and
    broadcasts it as base64 text to browser viewers.
    """

    if not require_device_token(token):
        await websocket.close(code=4401)
        return
    await websocket.accept()

    try:
        while True:
            frame = await websocket.receive_bytes()
            frame_b64 = base64.b64encode(frame).decode("ascii")
            async with state_lock:
                device = devices.get(device_id)
                if device:
                    device.streaming = True
                    device.active_session_id = session_id
                    device.last_frame_b64 = frame_b64
                    device.last_frame_ts = time.time()
                    device.last_seen = time.time()
            await broadcast_frame(device_id, frame_b64)
    except WebSocketDisconnect:
        async with state_lock:
            device = devices.get(device_id)
            if device and device.active_session_id == session_id:
                device.streaming = False
                device.active_session_id = None


@app.websocket("/ws/viewer/{device_id}")
async def viewer_socket(websocket: WebSocket, device_id: str, token: str = Query(default="")) -> None:
    """Browser viewer channel for one device."""

    if not secrets.compare_digest(token or "", ADMIN_TOKEN):
        await websocket.close(code=4401)
        return

    await websocket.accept()
    viewers.setdefault(device_id, set()).add(websocket)

    async with state_lock:
        frame = devices.get(device_id).last_frame_b64 if device_id in devices else None
    if frame:
        await websocket.send_text(frame)

    try:
        while True:
            await websocket.receive_text()
    except WebSocketDisconnect:
        pass
    finally:
        viewers.get(device_id, set()).discard(websocket)
