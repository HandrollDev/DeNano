using System.Diagnostics;
using System.Text.Json;

namespace DeNano.Core;

public sealed record ChromeDetectionResult
{
    public bool ChromeInstalled { get; init; }
    public bool ChromeIsRunning { get; init; }
    public string? UserDataDir { get; init; }
    public string? LocalStatePath { get; init; }
    public bool LocalStateExists { get; init; }

    public string? WeightsBinPath { get; init; }
    public bool WeightsBinExists { get; init; }
    public long WeightsBinSizeBytes { get; init; }

    public string? OptGuideFolderPath { get; init; }
    public long OptGuideFolderTotalBytes { get; init; }

    /// <summary>Flag names that are currently present in Local State at their correct disabled @N value.</summary>
    public IReadOnlyList<string> FlagsAtDisabledState { get; init; } = [];

    /// <summary>Flag names that are present in Local State but at a non-disabled @N value (e.g. an Enabled variant).</summary>
    public IReadOnlyList<string> FlagsAtOtherState { get; init; } = [];

    public bool ModelPresent => WeightsBinExists;
    public string FormattedReclaimableSize => FormatBytes(OptGuideFolderTotalBytes);
    public string FormattedWeightsSize => FormatBytes(WeightsBinSizeBytes);

    public static string FormatBytes(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024L * 1024 => $"{bytes / 1024.0:F1} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):F1} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):F2} GB"
    };
}

public sealed class Detector
{
    /// <summary>
    /// Chrome flag names → the @N index that means "Disabled" in that flag's dropdown.
    /// Empirically verified on Chrome (2026-05-28).
    /// To add a new flag: open chrome://flags, set it to Disabled, then read the
    /// resulting entry in %LOCALAPPDATA%\Google\Chrome\User Data\Local State.
    /// Flags not present in this table are silently skipped by all operations.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, int> GeminiNanoFlags = new Dictionary<string, int>
    {
        ["optimization-guide-on-device-model"] = 4,
        ["prompt-api-for-gemini-nano"] = 3,
        ["prompt-api-for-gemini-nano-multimodal-input"] = 2,
        ["writer-api-for-gemini-nano"] = 3,
        ["rewriter-api-for-gemini-nano"] = 3,
        ["proofreader-api-for-gemini-nano"] = 2,
        ["summarizer-api-for-gemini-nano"] = 3,
    };

    public ChromeDetectionResult Detect()
    {
        var userDataDir = ResolveUserDataDir();
        var chromeRunning = IsChromeRunning();

        if (userDataDir is null)
        {
            return new ChromeDetectionResult
            {
                ChromeInstalled = false,
                ChromeIsRunning = chromeRunning
            };
        }

        var localStatePath = Path.Combine(userDataDir, "Local State");
        var optGuideFolder = Path.Combine(userDataDir, "OptGuideOnDeviceModel");
        var weightsBinPath = Path.Combine(optGuideFolder, "weights.bin");

        var weightsBinExists = File.Exists(weightsBinPath);
        var weightsBinSize = weightsBinExists ? SafeFileSize(weightsBinPath) : 0L;
        var optGuideTotalSize = Directory.Exists(optGuideFolder) ? SafeDirectorySize(optGuideFolder) : 0L;

        var (atDisabled, atOther) = ReadFlagStates(localStatePath);

        return new ChromeDetectionResult
        {
            ChromeInstalled = true,
            ChromeIsRunning = chromeRunning,
            UserDataDir = userDataDir,
            LocalStatePath = localStatePath,
            LocalStateExists = File.Exists(localStatePath),
            WeightsBinPath = weightsBinPath,
            WeightsBinExists = weightsBinExists,
            WeightsBinSizeBytes = weightsBinSize,
            OptGuideFolderPath = optGuideFolder,
            OptGuideFolderTotalBytes = optGuideTotalSize,
            FlagsAtDisabledState = atDisabled,
            FlagsAtOtherState = atOther
        };
    }

    private static string? ResolveUserDataDir()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(localAppData)) return null;
        var path = Path.Combine(localAppData, "Google", "Chrome", "User Data");
        return Directory.Exists(path) ? path : null;
    }

    private static bool IsChromeRunning()
    {
        try { return Process.GetProcessesByName("chrome").Length > 0; }
        catch { return false; }
    }

    private static long SafeFileSize(string path)
    {
        try { return new FileInfo(path).Length; }
        catch { return 0; }
    }

    private static long SafeDirectorySize(string path)
    {
        try
        {
            long total = 0;
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                try { total += new FileInfo(file).Length; } catch { }
            }
            return total;
        }
        catch { return 0; }
    }

    private static (List<string> atDisabled, List<string> atOther) ReadFlagStates(string localStatePath)
    {
        var atDisabled = new List<string>();
        var atOther = new List<string>();
        if (!File.Exists(localStatePath)) return (atDisabled, atOther);

        try
        {
            using var stream = File.OpenRead(localStatePath);
            using var doc = JsonDocument.Parse(stream);

            if (!doc.RootElement.TryGetProperty("browser", out var browser)) return (atDisabled, atOther);
            if (!browser.TryGetProperty("enabled_labs_experiments", out var experiments)) return (atDisabled, atOther);
            if (experiments.ValueKind != JsonValueKind.Array) return (atDisabled, atOther);

            foreach (var entry in experiments.EnumerateArray())
            {
                var raw = entry.GetString();
                if (raw is null) continue;
                var atIdx = raw.LastIndexOf('@');
                if (atIdx <= 0) continue;
                var flagName = raw[..atIdx];
                var nStr = raw[(atIdx + 1)..];

                if (!GeminiNanoFlags.TryGetValue(flagName, out var expectedN)) continue;
                if (!int.TryParse(nStr, out var actualN)) continue;

                if (actualN == expectedN) atDisabled.Add(flagName);
                else atOther.Add(flagName);
            }
        }
        catch
        {
        }

        return (atDisabled, atOther);
    }
}
