using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeNano.Core;
using Wpf.Ui.Controls;

namespace DeNano.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly Detector _detector = new();
    private readonly Remover _remover = new();
    private readonly DispatcherTimer _refreshTimer;

    private ChromeDetectionResult _state = new();
    private bool _isBusy;

    [ObservableProperty] private string _heroSubtitle = "Scanning…";

    [ObservableProperty] private string _modelStatusText = "—";
    [ObservableProperty] private Brush _modelStatusColor = Brushes.Gray;

    [ObservableProperty] private string _reclaimableSize = "—";

    [ObservableProperty] private string _flagsStatusText = "—";
    [ObservableProperty] private Brush _flagsStatusColor = Brushes.Gray;

    [ObservableProperty] private string _chromeStatusText = "—";
    [ObservableProperty] private Brush _chromeStatusColor = Brushes.Gray;

    [ObservableProperty] private string _actionStatusMessage = string.Empty;
    [ObservableProperty] private Brush _actionStatusColor = Brushes.Gray;

    public MainViewModel()
    {
        RefreshSync();

        _refreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1500)
        };
        _refreshTimer.Tick += OnTimerTick;
        _refreshTimer.Start();
    }

    [RelayCommand]
    private void Refresh() => RefreshSync();

    private void RefreshSync()
    {
        _state = _detector.Detect();
        UpdateUiFromState();
    }

    private async void OnTimerTick(object? sender, EventArgs e)
    {
        if (_isBusy) return;
        try
        {
            var detected = await Task.Run(() => _detector.Detect());
            if (_isBusy) return;
            _state = detected;
            UpdateUiFromState();
        }
        catch
        {
            // never let the timer crash the app
        }
    }

    private void UpdateUiFromState()
    {
        var total = Detector.GeminiNanoFlags.Count;

        if (!_state.ChromeInstalled)
        {
            HeroSubtitle = "Chrome not detected on this machine.";
            ModelStatusText = "n/a";
            ModelStatusColor = GetBrush("TextFillColorSecondaryBrush");
            ReclaimableSize = "—";
            FlagsStatusText = "n/a";
            FlagsStatusColor = GetBrush("TextFillColorSecondaryBrush");
            ChromeStatusText = "Not installed";
            ChromeStatusColor = GetBrush("TextFillColorSecondaryBrush");
            return;
        }

        if (_state.WeightsBinExists)
        {
            HeroSubtitle = $"{_state.FormattedReclaimableSize} of disk space taken by Chrome's local AI model.";
            ModelStatusText = $"Present · {_state.FormattedWeightsSize}";
            ModelStatusColor = GetBrush("SystemFillColorCriticalBrush");
            ReclaimableSize = _state.FormattedReclaimableSize;
        }
        else
        {
            HeroSubtitle = "No Gemini Nano model is currently downloaded.";
            ModelStatusText = "Not present";
            ModelStatusColor = GetBrush("SystemFillColorSuccessBrush");
            ReclaimableSize = "0 B";
        }

        var disabledCount = _state.FlagsAtDisabledState.Count;
        if (disabledCount == 0)
        {
            FlagsStatusText = $"Active · 0/{total} disabled";
            FlagsStatusColor = GetBrush("SystemFillColorCriticalBrush");
        }
        else if (disabledCount < total)
        {
            FlagsStatusText = $"Partial · {disabledCount}/{total} disabled";
            FlagsStatusColor = GetBrush("SystemFillColorCautionBrush");
        }
        else
        {
            FlagsStatusText = $"All {total} disabled";
            FlagsStatusColor = GetBrush("SystemFillColorSuccessBrush");
        }

        if (_state.ChromeIsRunning)
        {
            ChromeStatusText = "Running · will close on action";
            ChromeStatusColor = GetBrush("SystemFillColorCautionBrush");
        }
        else
        {
            ChromeStatusText = "Not running · safe to proceed";
            ChromeStatusColor = GetBrush("SystemFillColorSuccessBrush");
        }
    }

    [RelayCommand]
    private async Task RemoveAsync()
    {
        if (_isBusy) return;
        _isBusy = true;
        try
        {
            if (!_state.ChromeInstalled)
            {
                ActionStatusMessage = "Chrome not detected on this machine.";
                ActionStatusColor = GetBrush("TextFillColorSecondaryBrush");
                return;
            }

            var allDisabled = _state.FlagsAtDisabledState.Count >= Detector.GeminiNanoFlags.Count;
            if (allDisabled && !_state.WeightsBinExists)
            {
                ActionStatusMessage = "✓ Already clean — nothing to remove.";
                ActionStatusColor = GetBrush("SystemFillColorSuccessBrush");
                return;
            }

            var primaryText = _state.ChromeIsRunning ? "Close Chrome & remove" : "Yes, remove it";
            var confirmed = await ConfirmAsync("Remove Nano", BuildRemoveMessage(), primaryText);
            if (!confirmed) return;

            if (!await EnsureChromeClosedAsync()) return;

            ActionStatusMessage = "Working…";
            ActionStatusColor = GetBrush("TextFillColorSecondaryBrush");

            var result = await Task.Run(() => _remover.Apply(_state));

            if (result.Success)
            {
                var parts = new List<string>();
                if (result.FlagsDisabled > 0)
                    parts.Add($"disabled {result.FlagsDisabled} flag{(result.FlagsDisabled == 1 ? "" : "s")}");
                if (result.ModelFolderDeleted)
                    parts.Add($"freed {ChromeDetectionResult.FormatBytes(result.BytesFreed)}");
                ActionStatusMessage = parts.Count > 0
                    ? "✓ " + string.Join(", ", parts) + "."
                    : "✓ Already clean.";
                ActionStatusColor = GetBrush("SystemFillColorSuccessBrush");
            }
            else
            {
                ActionStatusMessage = "✗ " + (result.ErrorMessage ?? "Removal failed.");
                ActionStatusColor = GetBrush("SystemFillColorCriticalBrush");
            }
        }
        catch (Exception ex)
        {
            ActionStatusMessage = "✗ Unexpected error: " + ex.Message;
            ActionStatusColor = GetBrush("SystemFillColorCriticalBrush");
        }
        finally
        {
            _isBusy = false;
            RefreshSync();
        }
    }

    [RelayCommand]
    private async Task RestoreAsync()
    {
        if (_isBusy) return;
        _isBusy = true;
        try
        {
            if (!_state.ChromeInstalled)
            {
                ActionStatusMessage = "Chrome not detected on this machine.";
                ActionStatusColor = GetBrush("TextFillColorSecondaryBrush");
                return;
            }

            var hasEntries = _state.FlagsAtDisabledState.Count + _state.FlagsAtOtherState.Count > 0;
            if (!hasEntries)
            {
                ActionStatusMessage = "✓ Nothing to restore — no DeNano flag entries in Chrome's Local State.";
                ActionStatusColor = GetBrush("SystemFillColorSuccessBrush");
                return;
            }

            var primaryText = _state.ChromeIsRunning ? "Close Chrome & restore" : "Yes, restore";
            var confirmed = await ConfirmAsync("Restore Nano", BuildRestoreMessage(), primaryText);
            if (!confirmed) return;

            if (!await EnsureChromeClosedAsync()) return;

            ActionStatusMessage = "Working…";
            ActionStatusColor = GetBrush("TextFillColorSecondaryBrush");

            var result = await Task.Run(() => _remover.Reset(_state));

            if (result.Success)
            {
                ActionStatusMessage = result.EntriesRemoved > 0
                    ? $"✓ Removed {result.EntriesRemoved} flag entr{(result.EntriesRemoved == 1 ? "y" : "ies")} from Chrome's Local State."
                    : "✓ Nothing to restore — no DeNano flag entries were present.";
                ActionStatusColor = GetBrush("SystemFillColorSuccessBrush");
            }
            else
            {
                ActionStatusMessage = "✗ " + (result.ErrorMessage ?? "Restore failed.");
                ActionStatusColor = GetBrush("SystemFillColorCriticalBrush");
            }
        }
        catch (Exception ex)
        {
            ActionStatusMessage = "✗ Restore failed: " + ex.Message;
            ActionStatusColor = GetBrush("SystemFillColorCriticalBrush");
        }
        finally
        {
            _isBusy = false;
            RefreshSync();
        }
    }

    private async Task<bool> EnsureChromeClosedAsync()
    {
        if (!_state.ChromeIsRunning) return true;

        ActionStatusMessage = "Asking Chrome to close…";
        ActionStatusColor = GetBrush("TextFillColorSecondaryBrush");

        var ok = await ChromeProcessManager.CloseChromeAsync(TimeSpan.FromSeconds(5));
        if (!ok)
        {
            ActionStatusMessage = "✗ Chrome didn't close on its own within 5 seconds. Please close all Chrome windows yourself, then click again.";
            ActionStatusColor = GetBrush("SystemFillColorCriticalBrush");
            return false;
        }

        _state = _detector.Detect();
        UpdateUiFromState();
        return true;
    }

    private string BuildRemoveMessage()
    {
        var total = Detector.GeminiNanoFlags.Count;
        var allDisabled = _state.FlagsAtDisabledState.Count >= total;
        var modelPresent = _state.WeightsBinExists;

        string body;
        if (modelPresent && !allDisabled)
            body = $"This will disable Chrome's {total} known Gemini Nano feature flags and delete the model file ({_state.FormattedReclaimableSize}).";
        else if (modelPresent && allDisabled)
            body = $"Flags are already disabled. This will delete the leftover model file ({_state.FormattedReclaimableSize}).";
        else if (!modelPresent && !allDisabled)
            body = $"Gemini Nano is not currently installed in your Chrome browser.\n\nThis will disable the {total} known feature flags so Chrome doesn't download it later.";
        else
            body = "Nothing to do.";

        if (_state.ChromeIsRunning)
            body += "\n\n⚠ Chrome must be closed before DeNano can change its settings. Continuing will ask Chrome to close politely (same as clicking the X on each window). If Chrome doesn't respond in 5 seconds, you'll be asked to close it yourself.";

        return body + "\n\nContinue?";
    }

    private string BuildRestoreMessage()
    {
        var body = "This will turn the Gemini Nano feature flags back on — removing DeNano's entries from Chrome's Local State.\n\n" +
                   "DeNano doesn't download anything. Chrome may decide to re-download Gemini Nano on its own once the flags are back to their default state.";

        if (_state.ChromeIsRunning)
            body += "\n\n⚠ Chrome must be closed before DeNano can change its settings. Continuing will ask Chrome to close politely (same as clicking the X on each window). If Chrome doesn't respond in 5 seconds, you'll be asked to close it yourself.";

        return body + "\n\nAre you sure?";
    }

    private static async Task<bool> ConfirmAsync(string title, string body, string primaryButtonText)
    {
        var box = new Wpf.Ui.Controls.MessageBox
        {
            Title = title,
            Content = body,
            PrimaryButtonText = primaryButtonText,
            CloseButtonText = "Cancel"
        };
        var result = await box.ShowDialogAsync();
        return result == Wpf.Ui.Controls.MessageBoxResult.Primary;
    }

    [RelayCommand]
    private async Task ShowAboutAsync()
    {
        var body =
            "Google Chrome silently downloads Gemini Nano — a ~4 GB on-device AI model — without asking you. " +
            "It's used to power features like 'Help me write', summarization, and a Prompt API that any website can call.\n\n" +
            "Why people want it off:\n" +
            "  •  Reclaim up to ~4 GB of disk space\n" +
            "  •  Avoid background downloads on metered or slow connections\n" +
            "  •  Keep on-device AI features off for privacy\n\n" +
            "What DeNano does:\n" +
            "  •  Sets 7 Gemini Nano-related Chrome flags to Disabled in Chrome's Local State file\n" +
            "  •  Deletes the cached model file if it's present\n" +
            "  •  Restore Nano puts everything back to default — Chrome may then re-download on its own\n\n" +
            "DeNano runs fully locally — no network calls, no telemetry, no data leaves your machine.";

        var box = new Wpf.Ui.Controls.MessageBox
        {
            Title = "What does DeNano do?",
            Content = body,
            CloseButtonText = "Close"
        };
        await box.ShowDialogAsync();
    }

    [RelayCommand]
    private async Task ShowFlagDetailsAsync()
    {
        var lines = new List<string>();
        foreach (var (flag, disabledN) in Detector.GeminiNanoFlags)
        {
            string status;
            if (_state.FlagsAtDisabledState.Contains(flag))
                status = "✓ disabled";
            else if (_state.FlagsAtOtherState.Contains(flag))
                status = "⚠ at non-disabled state";
            else
                status = "○ default (no entry in Local State)";

            lines.Add($"  {flag}\n     → {status}");
        }

        var body = "Chrome flags DeNano manages:\n\n" + string.Join("\n\n", lines);

        var box = new Wpf.Ui.Controls.MessageBox
        {
            Title = "Affected Chrome flags",
            Content = body,
            CloseButtonText = "Close"
        };
        await box.ShowDialogAsync();
    }

    [RelayCommand]
    private void SupportHandroll()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://ko-fi.com/handroll",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ActionStatusMessage = "✗ Could not open link: " + ex.Message;
            ActionStatusColor = GetBrush("SystemFillColorCriticalBrush");
        }
    }

    private static Brush GetBrush(string resourceKey)
    {
        if (Application.Current?.TryFindResource(resourceKey) is Brush brush)
            return brush;
        return Brushes.Gray;
    }
}
