# Consent Camera Ops

Consent Camera Ops 是一个“先获得本地用户同意，再允许远程临时查看摄像头”的运维示例项目。

它由一个 Linux/Python 服务端和一个 Windows/.NET 客户端组成：服务端负责设备管理和查看请求，Windows 客户端收到请求后必须在本地弹出确认框，用户确认后才会开启摄像头并推送视频。

> 这是一个用于内网实验、原型验证和安全边界演示的项目，不是可以直接暴露在公网的生产级监控系统。

## 核心原则

- 默认不打开摄像头
- 远程查看前必须经过 Windows 本地用户确认
- 服务端不能绕过客户端确认直接开启摄像头
- 管理端请求和设备连接都需要独立 token
- 客户端断开、请求停止或用户取消后，视频流会结束
- 项目不包含任何真实摄像头数据或默认生产密钥

## 项目结构

```text
consent-camera-ops/
├── server/                         # FastAPI 服务端
│   ├── app.py                      # 设备管理、请求控制和 WebSocket
│   ├── requirements.txt
│   └── systemd/                    # Linux systemd 服务示例
└── client-windows/                 # .NET 8 Windows Worker 客户端
    ├── Worker.cs                   # 控制连接和请求处理
    ├── ConsentPrompt.cs            # 本地用户确认框
    ├── CameraStreamer.cs           # OpenCV 摄像头采集与推流
    ├── appsettings.json            # 示例配置
    └── scripts/                    # Windows 服务安装脚本
```

## 服务端运行

需要 Python 3.10 或更高版本：

```bash
cd server
python3 -m venv .venv
source .venv/bin/activate
python -m pip install -r requirements.txt

export OPS_SHARED_TOKEN="replace-with-a-long-random-device-token"
export OPS_ADMIN_TOKEN="replace-with-a-long-random-admin-token"
uvicorn app:app --host 0.0.0.0 --port 8000
```

Windows PowerShell：

```powershell
cd server
py -3 -m venv .venv
.\.venv\Scripts\Activate.ps1
python -m pip install -r requirements.txt
$env:OPS_SHARED_TOKEN = "replace-with-a-long-random-device-token"
$env:OPS_ADMIN_TOKEN = "replace-with-a-long-random-admin-token"
python -m uvicorn app:app --host 0.0.0.0 --port 8000
```

浏览器访问 `http://服务器地址:8000/`，在页面中输入管理员 token 查看设备并发起临时查看请求。

## Windows 客户端运行

1. 安装 .NET 8 SDK 和 Visual Studio 的 .NET 桌面开发工具。
2. 编辑 `client-windows/appsettings.json`：

   - `ServerUrl`：服务端地址
   - `DeviceId`：设备唯一标识
   - `DeviceName`：设备显示名称
   - `SharedToken`：与服务端 `OPS_SHARED_TOKEN` 完全一致

3. 构建并运行：

```powershell
dotnet build .\client-windows\ConsentCameraOps.Client.csproj
dotnet run --project .\client-windows\ConsentCameraOps.Client.csproj
```

也可以使用 `client-windows/scripts/install-service.ps1` 安装为 Windows 服务。首次部署时请先在交互式终端中验证确认框、摄像头权限和停止流程。

## 安全部署要求

- 只在受信任的内网或经过 VPN 保护的网络中测试。
- 公网部署必须使用 HTTPS/WSS、反向代理、防火墙和额外的访问控制。
- 当前示例会把 token 作为请求参数用于 HTTP/WebSocket 控制流程；生产环境应改为安全 header 或短期会话 token，并避免 token 出现在代理、浏览器和服务器日志中。
- 启动前务必替换所有示例 token，绝不要把真实 token 提交到 Git。
- 摄像头使用必须遵守当地法律、组织政策和被拍摄者的知情同意要求。
- 发现安全问题时，请不要在公开 Issue 中粘贴真实地址、token、视频或日志。

## 许可证

本项目采用 [MIT License](LICENSE)。第三方依赖仍受各自许可证约束。
