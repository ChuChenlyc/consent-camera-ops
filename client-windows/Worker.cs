using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace ConsentCameraOps.Client;

public sealed class Worker(
    IOptions<ClientOptions> options,
    ConsentPrompt consentPrompt,
    CameraStreamer cameraStreamer,
    ILogger<Worker> logger) : BackgroundService
{
    private readonly ClientOptions _options = options.Value;
    private CancellationTokenSource? _streamCts;
    private Task? _streamTask;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Consent Camera Ops Client starting as {DeviceId}", _options.DeviceId);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunControlLoop(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Control connection failed; reconnecting in {DelaySeconds}s",
                    _options.ReconnectDelaySeconds);
                await Task.Delay(TimeSpan.FromSeconds(_options.ReconnectDelaySeconds), stoppingToken);
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await StopStreamingAsync();
        await base.StopAsync(cancellationToken);
    }

    private async Task RunControlLoop(CancellationToken stoppingToken)
    {
        using var ws = new ClientWebSocket();
        var uri = BuildClientWebSocketUri();

        logger.LogInformation("Connecting to server control channel: {Uri}", uri);
        await ws.ConnectAsync(uri, stoppingToken);
        logger.LogInformation("Control channel connected");

        while (ws.State == WebSocketState.Open && !stoppingToken.IsCancellationRequested)
        {
            var command = await ReceiveJsonAsync<ServerCommand>(ws, stoppingToken);
            if (command is null)
            {
                break;
            }

            switch (command.Type)
            {
                case "request_stream":
                    await HandleStreamRequestAsync(ws, command, stoppingToken);
                    break;
                case "stop_stream":
                    await StopStreamingAsync();
                    await SendEventAsync(ws, new ClientEvent { Type = "stream_stopped" }, stoppingToken);
                    break;
                default:
                    logger.LogWarning("Unknown command type: {CommandType}", command.Type);
                    break;
            }
        }
    }

    private async Task HandleStreamRequestAsync(ClientWebSocket controlWs, ServerCommand command, CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(command.SessionId))
        {
            await SendEventAsync(controlWs, new ClientEvent { Type = "error", Message = "missing session_id" }, stoppingToken);
            return;
        }

        // A second request replaces the old stream. This keeps control behavior
        // predictable and ensures only one camera capture loop is active.
        await StopStreamingAsync();

        var consentText = command.Message ??
            "管理员请求临时打开摄像头用于运维协助。是否允许？";

        bool allowed;
        if (!_options.RequireConsent)
        {
            logger.LogWarning("RequireConsent is disabled in configuration — automatically allowing camera request {SessionId}", command.SessionId);
            allowed = true;
        }
        else
        {
            allowed = await consentPrompt.RequestConsentAsync(
                title: "摄像头运维协助请求",
                message: consentText,
                timeout: TimeSpan.FromSeconds(_options.ConsentTimeoutSeconds),
                stoppingToken);
        }

        if (!allowed)
        {
            logger.LogInformation("Local user denied camera request {SessionId}", command.SessionId);
            await SendEventAsync(controlWs, new ClientEvent
            {
                Type = "consent_denied",
                SessionId = command.SessionId
            }, stoppingToken);
            return;
        }

        _streamCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        _streamTask = Task.Run(async () =>
        {
            try
            {
                await cameraStreamer.StreamAsync(command.SessionId, _streamCts.Token);
            }
            catch (OperationCanceledException)
            {
                logger.LogInformation("Camera stream stopped");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Camera stream failed");
            }
        }, CancellationToken.None);

        await SendEventAsync(controlWs, new ClientEvent
        {
            Type = "stream_started",
            SessionId = command.SessionId
        }, stoppingToken);
    }

    private async Task StopStreamingAsync()
    {
        var cts = Interlocked.Exchange(ref _streamCts, null);
        var task = Interlocked.Exchange(ref _streamTask, null);

        if (cts is not null)
        {
            await cts.CancelAsync();
        }

        if (task is not null)
        {
            try
            {
                await task.WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch
            {
                // The capture loop owns hardware cleanup in a finally block.
                // If it does not finish within the short wait, service shutdown
                // will still continue and the process will release resources.
            }
        }

        cts?.Dispose();
    }

    private Uri BuildClientWebSocketUri()
    {
        var root = new Uri(_options.ServerUrl.TrimEnd('/'));
        var scheme = root.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws";
        var builder = new UriBuilder(root)
        {
            Scheme = scheme,
            Path = $"/ws/client/{Uri.EscapeDataString(_options.DeviceId)}",
            Query = $"token={Uri.EscapeDataString(_options.SharedToken)}&name={Uri.EscapeDataString(_options.DeviceName)}"
        };
        return builder.Uri;
    }

    private static async Task<T?> ReceiveJsonAsync<T>(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[8192];
        using var ms = new MemoryStream();

        while (true)
        {
            var result = await ws.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close)
                return default;

            ms.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
                break;
        }

        var json = Encoding.UTF8.GetString(ms.ToArray());
        return JsonSerializer.Deserialize<T>(json);
    }

    private static async Task SendEventAsync(ClientWebSocket ws, ClientEvent evt, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(evt);
        var bytes = Encoding.UTF8.GetBytes(json);
        await ws.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, cancellationToken: ct);
    }
}
