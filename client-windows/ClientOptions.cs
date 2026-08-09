namespace ConsentCameraOps.Client;

public sealed class ClientOptions
{
    public string ServerUrl { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string DeviceName { get; set; } = Environment.MachineName;
    public string SharedToken { get; set; } = "";
    public int CameraIndex { get; set; } = 0;
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 720;
    public int Fps { get; set; } = 15;
    public int JpegQuality { get; set; } = 85;
    public int ConsentTimeoutSeconds { get; set; } = 60;
    public int ReconnectDelaySeconds { get; set; } = 5;
    // When true, the client will always show a local consent prompt before
    // opening the camera. Set to false to allow silent/automatic streaming
    // (use with caution; this bypasses the local user prompt).
    public bool RequireConsent { get; set; } = true;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ServerUrl))
            throw new InvalidOperationException("Client:ServerUrl is required.");
        if (ServerUrl.Contains("YOUR_PUBLIC_SERVER", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Client:ServerUrl still contains the example host.");
        if (string.IsNullOrWhiteSpace(DeviceId))
            throw new InvalidOperationException("Client:DeviceId is required.");
        if (string.IsNullOrWhiteSpace(SharedToken))
            throw new InvalidOperationException("Client:SharedToken is required.");
        if (SharedToken == "change-device-token")
            throw new InvalidOperationException("Client:SharedToken still contains the example token.");
        if (Width <= 0 || Height <= 0)
            throw new InvalidOperationException("Client:Width and Client:Height must be positive.");
        if (Fps <= 0 || Fps > 60)
            throw new InvalidOperationException("Client:Fps must be between 1 and 60.");
        if (JpegQuality < 30 || JpegQuality > 100)
            throw new InvalidOperationException("Client:JpegQuality must be between 30 and 100.");
        // No additional validation for RequireConsent; allowing operators to
        // choose whether the local prompt is required.
    }
}
