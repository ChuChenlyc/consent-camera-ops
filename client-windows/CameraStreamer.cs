using System.Net.WebSockets;
using Microsoft.Extensions.Options;
using OpenCvSharp;

namespace ConsentCameraOps.Client;

public sealed class CameraStreamer(
    IOptions<ClientOptions> options,
    ILogger<CameraStreamer> logger)
{
    private readonly ClientOptions _options = options.Value;

    public async Task StreamAsync(string sessionId, CancellationToken cancellationToken)
    {
        using var ws = new ClientWebSocket();
        var streamUri = BuildStreamWebSocketUri(sessionId);

        logger.LogInformation("Connecting video stream channel: {Uri}", streamUri);
        await ws.ConnectAsync(streamUri, cancellationToken);

        // DirectShow backend is selected explicitly because this service targets
        // Windows and DirectShow usually exposes USB webcams consistently.
        using var capture = new VideoCapture(_options.CameraIndex, VideoCaptureAPIs.DSHOW);
        if (!capture.IsOpened())
            throw new InvalidOperationException($"Could not open camera index {_options.CameraIndex}.");

        // These are requests, not guarantees. The camera driver may choose the
        // nearest supported format. The actual frame size is logged below.
        capture.Set(VideoCaptureProperties.FrameWidth, _options.Width);
        capture.Set(VideoCaptureProperties.FrameHeight, _options.Height);
        capture.Set(VideoCaptureProperties.Fps, _options.Fps);

        using var frame = new Mat();
        var frameInterval = TimeSpan.FromSeconds(1.0 / _options.Fps);
        var encodeParams = new[] { (int)ImwriteFlags.JpegQuality, _options.JpegQuality };

        logger.LogInformation("Camera opened. Requested {Width}x{Height}@{Fps}fps",
            _options.Width, _options.Height, _options.Fps);

        try
        {
            while (!cancellationToken.IsCancellationRequested && ws.State == WebSocketState.Open)
            {
                var started = DateTimeOffset.UtcNow;

                if (!capture.Read(frame) || frame.Empty())
                {
                    await Task.Delay(100, cancellationToken);
                    continue;
                }

                Cv2.ImEncode(".jpg", frame, out var jpg, encodeParams);
                await ws.SendAsync(
                    jpg,
                    WebSocketMessageType.Binary,
                    endOfMessage: true,
                    cancellationToken);

                var elapsed = DateTimeOffset.UtcNow - started;
                var delay = frameInterval - elapsed;
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, cancellationToken);
                }
            }
        }
        finally
        {
            // Disposing VideoCapture closes the webcam immediately. This is the
            // most important cleanup path for minimizing camera occupation time.
            capture.Release();

            if (ws.State == WebSocketState.Open)
            {
                await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "stream stopped", CancellationToken.None);
            }
        }
    }

    private Uri BuildStreamWebSocketUri(string sessionId)
    {
        var root = new Uri(_options.ServerUrl.TrimEnd('/'));
        var scheme = root.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws";
        var builder = new UriBuilder(root)
        {
            Scheme = scheme,
            Path = $"/ws/stream/{Uri.EscapeDataString(_options.DeviceId)}",
            Query =
                $"token={Uri.EscapeDataString(_options.SharedToken)}&session_id={Uri.EscapeDataString(sessionId)}"
        };
        return builder.Uri;
    }
}
