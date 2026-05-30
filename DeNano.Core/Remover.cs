using System.Text.Json.Nodes;

namespace DeNano.Core;

public sealed record RemovalResult(
    bool Success,
    bool ChromeWasRunning,
    int FlagsDisabled,
    bool ModelFolderDeleted,
    long BytesFreed,
    string? ErrorMessage);

public sealed record ResetResult(
    bool Success,
    bool ChromeWasRunning,
    int EntriesRemoved,
    string? ErrorMessage);

public sealed class Remover
{
    public RemovalResult Apply(ChromeDetectionResult state)
    {
        if (state.ChromeIsRunning)
            return new RemovalResult(false, true, 0, false, 0,
                "Chrome is running. Close all Chrome windows and try again.");

        if (state.LocalStatePath is null || !state.ChromeInstalled)
            return new RemovalResult(false, false, 0, false, 0,
                "Chrome user data directory not found.");

        int flagsDisabled;
        try
        {
            flagsDisabled = WriteDisabledFlags(state.LocalStatePath);
        }
        catch (Exception ex)
        {
            return new RemovalResult(false, false, 0, false, 0,
                $"Failed to update Local State: {ex.Message}");
        }

        bool modelFolderDeleted = false;
        long bytesFreed = 0;
        try
        {
            if (state.OptGuideFolderPath is not null && Directory.Exists(state.OptGuideFolderPath))
            {
                bytesFreed = state.OptGuideFolderTotalBytes;
                Directory.Delete(state.OptGuideFolderPath, recursive: true);
                modelFolderDeleted = true;
            }
        }
        catch (Exception ex)
        {
            return new RemovalResult(false, false, flagsDisabled, false, 0,
                $"Disabled flags, but failed to delete model files: {ex.Message}");
        }

        return new RemovalResult(true, false, flagsDisabled, modelFolderDeleted, bytesFreed, null);
    }

    public ResetResult Reset(ChromeDetectionResult state)
    {
        if (state.ChromeIsRunning)
            return new ResetResult(false, true, 0, "Chrome is running. Close all Chrome windows and try again.");

        if (state.LocalStatePath is null || !state.ChromeInstalled || !File.Exists(state.LocalStatePath))
            return new ResetResult(false, false, 0, "Chrome user data directory not found.");

        try
        {
            var removed = RemoveOurEntries(state.LocalStatePath);
            return new ResetResult(true, false, removed, null);
        }
        catch (Exception ex)
        {
            return new ResetResult(false, false, 0, $"Failed to update Local State: {ex.Message}");
        }
    }

    private static int WriteDisabledFlags(string localStatePath)
    {
        if (!File.Exists(localStatePath)) return 0;

        var (root, experiments) = LoadExperiments(localStatePath);

        // Remove any existing entries for our flags (so we don't end up with duplicates or stale @N).
        RemoveOurFlagEntries(experiments);

        // Add each known flag with its empirically-correct disabled-@N.
        foreach (var (flag, disabledN) in Detector.GeminiNanoFlags)
        {
            experiments.Add($"{flag}@{disabledN}");
        }

        WriteAtomically(localStatePath, root.ToJsonString());
        return Detector.GeminiNanoFlags.Count;
    }

    private static int RemoveOurEntries(string localStatePath)
    {
        if (!File.Exists(localStatePath)) return 0;

        var (root, experiments) = LoadExperiments(localStatePath);

        var removedCount = RemoveOurFlagEntries(experiments);
        if (removedCount > 0)
        {
            WriteAtomically(localStatePath, root.ToJsonString());
        }
        return removedCount;
    }

    private static (JsonObject root, JsonArray experiments) LoadExperiments(string localStatePath)
    {
        var json = File.ReadAllText(localStatePath);
        var root = JsonNode.Parse(json) as JsonObject
            ?? throw new InvalidDataException("Local State root is not a JSON object.");

        var browser = root["browser"] as JsonObject;
        if (browser is null)
        {
            browser = new JsonObject();
            root["browser"] = browser;
        }

        var experiments = browser["enabled_labs_experiments"] as JsonArray;
        if (experiments is null)
        {
            experiments = new JsonArray();
            browser["enabled_labs_experiments"] = experiments;
        }

        return (root, experiments);
    }

    private static int RemoveOurFlagEntries(JsonArray experiments)
    {
        var toRemove = new List<JsonNode>();
        foreach (var node in experiments)
        {
            if (node?.GetValue<string>() is not { } s) continue;
            var at = s.LastIndexOf('@');
            var name = at > 0 ? s[..at] : s;
            if (Detector.GeminiNanoFlags.ContainsKey(name)) toRemove.Add(node);
        }
        foreach (var node in toRemove) experiments.Remove(node);
        return toRemove.Count;
    }

    private static void WriteAtomically(string path, string content)
    {
        var tempPath = path + ".denano.tmp";
        File.WriteAllText(tempPath, content);
        File.Move(tempPath, path, overwrite: true);
    }
}
