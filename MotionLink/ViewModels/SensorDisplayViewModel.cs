using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using MotionLink.Models;
using MotionLink.Repositories;
using MotionLink.Services;

namespace MotionLink.ViewModels;

public partial class SensorDisplayViewModel : BaseViewModel
{
    private readonly ILogger<SensorDisplayViewModel> _logger;
    private readonly IMotionLinkRepository _repo;
    private readonly INavigationService _navigationService;
    private readonly SemaphoreSlim _sessionGate = new(1, 1);
    private readonly DiagnosticCaptureStore _diagnostics = new();
    private int? _currentSessionId;

    [ObservableProperty]
    private IBleService _bleService;

    [ObservableProperty]
    private bool _isCapturing;

    [ObservableProperty]
    private string? _captureError;

    [ObservableProperty]
    private IReadOnlyList<Club> _clubs = Array.Empty<Club>();

    [ObservableProperty]
    private Club? _selectedClub;

    [ObservableProperty]
    private bool _isRightHanded = UserProfile.Load().IsRightHanded;

    [ObservableProperty]
    private Swing? _lastSavedSwing;

    [ObservableProperty] private bool _captureDiagnostics;
    [ObservableProperty] private bool _hasDiagnosticCapture;
    [ObservableProperty] private string? _diagnosticStatus;
    [ObservableProperty] private string? _replayReport;
    [ObservableProperty] private bool _diagnosticsBusy;

    public string LivePeakForceDisplay => UserProfile.FormatAcceleration(BleService.LiveChartService.PeakGForce);
    public string? LastSwingSpeedDisplay => LastSavedSwing?.ClubheadSpeedDisplay;

    public string? LastSwingForceDisplay => LastSavedSwing is { } swing
        ? $"Swing peak {UserProfile.FormatAcceleration(swing.PeakGForce)}"
        : null;

    partial void OnIsRightHandedChanged(bool value) => UserProfile.SaveHandedness(value);
    partial void OnLastSavedSwingChanged(Swing? value)
    {
        OnPropertyChanged(nameof(LastSwingSpeedDisplay));
        OnPropertyChanged(nameof(LastSwingForceDisplay));
    }

    public SensorDisplayViewModel(ILogger<SensorDisplayViewModel> logger, IBleService bleService,
        IMotionLinkRepository repo, INavigationService navigationService)
    {
        _logger = logger;
        _bleService = bleService;
        _repo = repo;
        _navigationService = navigationService;
        bleService.SwingProcessingService.SwingSaved += swing =>
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (swing.SessionId == _currentSessionId)
                    LastSavedSwing = swing;
            });

        bleService.LiveChartService.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ILiveChartService.PeakGForce))
                OnPropertyChanged(nameof(LivePeakForceDisplay));
        };

        bleService.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(IBleService.IsConnected) && !bleService.IsConnected)
                MainThread.BeginInvokeOnMainThread(async () => await PauseData());
        };
    }

    public async Task InitializeAsync()
    {
        try
        {
            HasDiagnosticCapture = _diagnostics.HasCapture;
            OnPropertyChanged(nameof(LivePeakForceDisplay));
            OnPropertyChanged(nameof(LastSwingSpeedDisplay));
            OnPropertyChanged(nameof(LastSwingForceDisplay));
            if (IsCapturing) return;

            IsRightHanded = UserProfile.Load().IsRightHanded;

            int? selectedId = SelectedClub?.Id;
            Clubs = await _repo.GetBagClubsAsync();
            SelectedClub = Clubs.FirstOrDefault(club => club.Id == selectedId)
                ?? Clubs.FirstOrDefault(club => club.Name == "7-Iron")
                ?? Clubs.FirstOrDefault();
        }
        catch (Exception ex)
        {
            CaptureError = "Could not open local recording storage.";
            _logger.LogError(ex, "Could not initialize recording storage");
        }
    }

    [RelayCommand]
    private Task NavigateToConnect() => _navigationService.NavigateToConnect();

    [RelayCommand]
    private Task ExportDiagnostics() => RunDiagnosticActionAsync(async () =>
    {
        string file = await _diagnostics.PrepareShareAsync();
        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = "Export raw MotionLink telemetry",
            File = new ShareFile(file, "application/json")
        });
    });

    [RelayCommand]
    private Task ReplayDiagnostics() => RunDiagnosticActionAsync(async () =>
    {
        await ShowReplayAsync(await _diagnostics.ReadLastAsync());
    });

    [RelayCommand]
    private Task ImportDiagnostics() => RunDiagnosticActionAsync(async () =>
    {
        var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Open a MotionLink telemetry export" });
        if (file is null) return;

        await using var stream = await file.OpenReadAsync();
        await ShowReplayAsync(await _diagnostics.ReadAsync(stream));
    });

    private async Task RunDiagnosticActionAsync(Func<Task> action)
    {
        if (DiagnosticsBusy || IsCapturing) return;

        DiagnosticsBusy = true;
        DiagnosticStatus = null;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            DiagnosticStatus = "Could not open, replay, or share this telemetry capture.";
            _logger.LogError(ex, "Diagnostic action failed");
        }
        finally
        {
            DiagnosticsBusy = false;
        }
    }

    private async Task ShowReplayAsync(DiagnosticCapture capture)
    {
        ReplayReport = null;
        var result = await Task.Run(() => BleService.SwingProcessingService.Replay(capture));
        const int eventLimit = 60;
        var lines = new List<string>
        {
            $"{capture.Samples.Length:N0} samples · {result.CompletedSwings} completed swings",
            $"Waiting for at end: {result.WaitingFor}"
        };
        if (result.Events.LastOrDefault(entry => entry.Message.Contains(" missed:", StringComparison.Ordinal)) is { } lastMiss)
            lines.Add($"Last missed phase at {lastMiss.ElapsedMs / 1000:F3}s · {lastMiss.Message}");
        if (capture.Truncated) lines.Add("Capture reached its sample limit.");
        if (result.Events.Count > eventLimit) lines.Add($"Showing the last {eventLimit} events.");
        lines.AddRange(result.Events.TakeLast(eventLimit)
            .Select(entry => $"{entry.ElapsedMs / 1000:F3}s  {entry.Message}"));
        ReplayReport = string.Join(Environment.NewLine, lines);
    }

    private async Task SaveDiagnosticCaptureAsync()
    {
        var capture = BleService.SwingProcessingService.TakeDiagnosticCapture();
        if (capture is null) return;
        if (capture.Samples.Length == 0)
        {
            DiagnosticStatus = "This session received no telemetry.";
            return;
        }

        try
        {
            await _diagnostics.SaveAsync(capture);
            HasDiagnosticCapture = true;
            DiagnosticStatus = $"Saved {capture.Samples.Length:N0} raw samples.";
            if (capture.Truncated) DiagnosticStatus += " The capture reached its sample limit.";
        }
        catch (Exception ex)
        {
            DiagnosticStatus = "Could not save the raw telemetry capture.";
            _logger.LogError(ex, "Could not save diagnostic capture");
        }
    }

    [RelayCommand]
    private async Task CaptureData()
    {
        await _sessionGate.WaitAsync();
        try
        {
            var peripheral = BleService.ConnectedPeripheral;
            if (_currentSessionId.HasValue || peripheral is null) return;

            if (SelectedClub is not { ShaftLengthInches: > 0 } club)
            {
                CaptureError = "Select a club before starting the session.";
                return;
            }

            bool isRightHanded = IsRightHanded;
            CaptureError = null;
            var sessionId = await _repo.CreateSessionAsync(DateTime.Now);
            try
            {
                BleService.SwingProcessingService.StartCapture(sessionId, club, isRightHanded, CaptureDiagnostics);
                await BleService.SetRecordingAsync(peripheral, true);
                if (!ReferenceEquals(peripheral, BleService.ConnectedPeripheral))
                    throw new InvalidOperationException("Sensor disconnected during session startup.");

                LastSavedSwing = null;
                ReplayReport = null;
                DiagnosticStatus = null;
                _currentSessionId = sessionId;
                IsCapturing = true;
            }
            catch
            {
                await BleService.SwingProcessingService.StopCaptureAsync();
                BleService.SwingProcessingService.TakeDiagnosticCapture();
                await _repo.DeleteSessionAsync(sessionId);
                throw;
            }
        }
        catch (Exception ex)
        {
            CaptureError = "Could not start the recording session. Try Start Session again.";
            _logger.LogError(ex, "Could not start recording");
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    [RelayCommand]
    private async Task PauseData()
    {
        await _sessionGate.WaitAsync();
        try
        {
            if (_currentSessionId is not int sessionId) return;

            var endTime = DateTime.Now;
            var writes = BleService.SwingProcessingService.StopCaptureAsync();
            try
            {
                if (BleService.ConnectedPeripheral is { } peripheral)
                    await BleService.SetRecordingAsync(peripheral, false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Sensor did not acknowledge stop");
                BleService.RecoverConnection();
            }

            await SaveDiagnosticCaptureAsync();
            var failedWrites = await writes;
            if (failedWrites > 0)
                CaptureError = $"Could not save {failedWrites} detected swing(s).";

            await _repo.UpdateSessionAsync(sessionId, $"session-{endTime}", endTime);
            _currentSessionId = null;
            IsCapturing = false;
            await InitializeAsync();
        }
        catch (Exception ex)
        {
            CaptureError = "Could not close the session. Try ending it again.";
            _logger.LogError(ex, "Could not close recording session");
        }
        finally
        {
            _sessionGate.Release();
        }
    }
}
