using System.Runtime.InteropServices;
using Microsoft.Extensions.Options;

namespace ConsentCameraOps.Client;

public sealed class ConsentPrompt(
    IOptions<ClientOptions> options,
    ILogger<ConsentPrompt> logger)
{
    private readonly ClientOptions _options = options.Value;

    public Task<bool> RequestConsentAsync(string title, string message, TimeSpan timeout, CancellationToken ct)
    {
        // Windows services run in Session 0 and cannot reliably show normal
        // PowerShell/WinForms UI on the logged-in desktop. WTSSendMessage is the
        // supported service-to-user prompt mechanism. A PowerShell helper script
        // is included for interactive testing, but the service uses WTS here.
        return Task.Run(() => RequestConsentWithWts(title, BuildMessage(message), timeout), ct);
    }

    private string BuildMessage(string message)
    {
        return
            $"{message}\r\n\r\n" +
            $"设备: {_options.DeviceName} ({_options.DeviceId})\r\n" +
            "选择“是”才会临时打开摄像头；选择“否”或超时将拒绝。";
    }

    private bool RequestConsentWithWts(string title, string message, TimeSpan timeout)
    {
        var sessionId = WTSGetActiveConsoleSessionId();
        if (sessionId == 0xFFFFFFFF)
        {
            logger.LogWarning("No active console session is available for consent prompt");
            return false;
        }

        var result = 0;
        var ok = WTSSendMessage(
            WTS_CURRENT_SERVER_HANDLE,
            sessionId,
            title,
            title.Length * 2,
            message,
            message.Length * 2,
            MB_YESNO | MB_ICONQUESTION | MB_SETFOREGROUND,
            (int)Math.Ceiling(timeout.TotalSeconds),
            out result,
            wait: true);

        if (!ok)
        {
            logger.LogWarning("WTSSendMessage failed with Win32 error {Error}", Marshal.GetLastWin32Error());
            return false;
        }

        return result == IDYES;
    }

    private const int MB_YESNO = 0x00000004;
    private const int MB_ICONQUESTION = 0x00000020;
    private const int MB_SETFOREGROUND = 0x00010000;
    private const int IDYES = 6;
    private static readonly IntPtr WTS_CURRENT_SERVER_HANDLE = IntPtr.Zero;

    [DllImport("kernel32.dll")]
    private static extern uint WTSGetActiveConsoleSessionId();

    [DllImport("wtsapi32.dll", EntryPoint = "WTSSendMessageW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool WTSSendMessage(
        IntPtr hServer,
        uint sessionId,
        string pTitle,
        int titleLength,
        string pMessage,
        int messageLength,
        int style,
        int timeout,
        out int pResponse,
        bool wait);
}
