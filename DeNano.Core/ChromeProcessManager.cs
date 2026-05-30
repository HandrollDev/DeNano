using System.Diagnostics;

namespace DeNano.Core;

public static class ChromeProcessManager
{
    /// <summary>
    /// Asks all running Chrome processes to close gracefully (equivalent to clicking the window's X).
    /// Never force-kills — that pattern looks like malware behaviour to AV/Defender heuristics.
    /// Returns true if all Chrome processes are confirmed gone within the timeout, false otherwise.
    /// </summary>
    public static async Task<bool> CloseChromeAsync(TimeSpan gracefulTimeout, CancellationToken ct = default)
    {
        var initial = Process.GetProcessesByName("chrome");
        if (initial.Length == 0) return true;

        // Politely ask each Chrome window to close (same signal as clicking the X).
        foreach (var p in initial)
        {
            try
            {
                if (!p.HasExited && p.MainWindowHandle != IntPtr.Zero)
                    p.CloseMainWindow();
            }
            catch { }
        }

        // Poll until they're gone or we time out. No force kill — if Chrome doesn't comply,
        // we surface that to the user as an "please close it yourself" message.
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < gracefulTimeout)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(150, ct);
            if (Process.GetProcessesByName("chrome").Length == 0) return true;
        }

        return false;
    }
}
