using CommunityToolkit.Mvvm.ComponentModel;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.Painting.Effects;
using Microsoft.Extensions.Logging;
using MotionLink.Models;
using MotionLink.Repositories;
using SkiaSharp;

namespace MotionLink.ViewModels;

public partial class SwingDetailViewModel : BaseViewModel, IQueryAttributable
{
    private const double TempoScaleMax = 6;
    private const double TempoReferenceMin = 2.5;
    private const double TempoReferenceMax = 3.5;
    private static readonly SKColor CurrentSwingColor = SKColor.Parse("#3C82C7");
    private static readonly SKColor ReferenceSwingColor = SKColor.Parse("#B65AC2");

    private readonly ILogger<SwingDetailViewModel> _logger;
    private readonly IMotionLinkRepository _repo;
    private SwingTrace? _comparison;
    private int _comparisonRequest;

    [ObservableProperty]
    private int? _id;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTempo), nameof(ShowTempoReference), nameof(TempoMarkerBounds),
        nameof(TempoDisplay), nameof(TempoTimingDisplay), nameof(TempoFeedback))]
    [NotifyPropertyChangedFor(nameof(HasMetrics), nameof(PeakRotationDisplay), nameof(PeakAccelerationDisplay),
        nameof(ClubheadSpeedDisplay), nameof(FaceDriftDisplay))]
    private Swing? _selectedSwing;

    [ObservableProperty]
    private SwingReplay? _replay;

    [ObservableProperty]
    private SwingReplay? _referenceReplay;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChooseComparison))]
    private ComparisonChoice[] _comparisonChoices = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasComparisonMessage))]
    private string? _comparisonMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasComparison))]
    private string? _comparisonTiming;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTimeline))]
    private ISeries[] _timelineSeries = [];

    [ObservableProperty]
    private RectangularSection[] _timelineSections = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPhaseMarkers))]
    private string? _phaseMarkers;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSensorData))]
    private ISeries[] _accelSeries = [];

    [ObservableProperty]
    private ISeries[] _gyroSeries = [];

    private double? TempoRatio => SelectedSwing is { HasTempo: true } swing ? swing.TempoRatio : null;

    public bool HasTempo => TempoRatio.HasValue;
    public bool ShowTempoReference => HasTempo &&
        !string.Equals(SelectedSwing?.ClubName, "Putter", StringComparison.OrdinalIgnoreCase);
    public Rect TempoMarkerBounds => new(Math.Min((TempoRatio ?? 0) / TempoScaleMax, 1), 0.5, 4, 22);
    public Rect TempoReferenceBounds => new(0.5, 0.5, (TempoReferenceMax - TempoReferenceMin) / TempoScaleMax, 10);
    public string TempoReferenceDisplay => $"Full-swing reference {TempoReferenceMin:F1}:1–{TempoReferenceMax:F1}:1";
    public string? TempoDisplay => SelectedSwing?.TempoDisplay;

    public string? TempoTimingDisplay =>
        SelectedSwing?.BackswingDurationMs is > 0 and var backswing &&
        SelectedSwing.DownswingDurationMs is > 0 and var downswing
            ? $"Backswing {backswing:F0} ms   ·   Downswing {downswing:F0} ms"
            : null;

    public string? TempoFeedback => ShowTempoReference
        ? TempoRatio switch
        {
            < TempoReferenceMin => "Shorter backswing relative to the downswing",
            > TempoReferenceMax => "Longer backswing relative to the downswing",
            _ => "Within the reference range"
        }
        : null;

    public bool HasTimeline => TimelineSeries.Length > 0;
    public bool HasPhaseMarkers => PhaseMarkers is not null;
    public bool HasSensorData => AccelSeries.Length > 0;
    public bool HasMetrics => SelectedSwing is not null;
    public bool CanChooseComparison => ComparisonChoices.Length > 1;
    public bool HasComparison => ComparisonTiming is not null;
    public bool HasComparisonMessage => ComparisonMessage is not null;

    public string? PeakRotationDisplay => SelectedSwing is { } swing ? $"{swing.PeakRotation:F0} °/s" : null;
    public string? PeakAccelerationDisplay => SelectedSwing?.PeakAccelerationDisplay;
    public string ClubheadSpeedDisplay => SelectedSwing?.ClubheadSpeedValue ?? "—";
    public string FaceDriftDisplay => SelectedSwing?.FaceAngleDriftDeg switch
    {
        > 0 and var angle => $"{angle:F1}° open",
        < 0 and var angle => $"{-angle:F1}° closed",
        0 => "0.0°",
        _ => "—"
    };

    public Axis[] TimelineTimeAxes { get; } =
    [
        new Axis { MinLimit = 0, Labeler = seconds => $"{seconds:0.##} s", MinStep = 0.1 }
    ];

    public Axis[] TimelineSpeedAxes { get; } =
    [
        new Axis { MinLimit = 0 }
    ];

    public SwingDetailViewModel(ILogger<SwingDetailViewModel> logger, IMotionLinkRepository repo)
    {
        _logger = logger;
        _repo = repo;
    }

    public override async Task LoadAsync()
    {
        if (Id is not int id)
            return;

        if (SelectedSwing?.Id == id)
        {
            OnPropertyChanged(nameof(PeakAccelerationDisplay));
            OnPropertyChanged(nameof(ClubheadSpeedDisplay));
            return;
        }

        var swing = await _repo.GetSwingByIdAsync(id);
        if (Id != id)
            return;

        SelectedSwing = swing;
        ReferenceReplay = null;
        Replay = swing is null ? null : SwingReplay.Create(swing);
        _comparisonRequest++;
        _comparison = null;
        ComparisonChoices = [];
        ComparisonMessage = null;
        ComparisonTiming = null;
        TimelineSeries = [];
        TimelineSections = [];
        PhaseMarkers = null;
        AccelSeries = [];
        GyroSeries = [];

        if (swing is null)
        {
            _logger.LogWarning("Saved swing {SwingId} could not be found", id);
            return;
        }

        var samples = swing.Data;
        if (samples.Count == 0)
            return;

        AccelSeries =
        [
            CreateSensorSeries(samples.Select(sample => sample.Ax), "Acc X", SKColors.Blue),
            CreateSensorSeries(samples.Select(sample => sample.Ay), "Acc Y", SKColors.Red),
            CreateSensorSeries(samples.Select(sample => sample.Az), "Acc Z", SKColors.Green)
        ];
        GyroSeries =
        [
            CreateSensorSeries(samples.Select(sample => sample.Gx), "Gyro X", SKColors.Blue),
            CreateSensorSeries(samples.Select(sample => sample.Gy), "Gyro Y", SKColors.Red),
            CreateSensorSeries(samples.Select(sample => sample.Gz), "Gyro Z", SKColors.Green)
        ];

        BuildTimeline(swing);
        if (!HasPhaseMarkers)
            return;

        if (swing.ClubId is null && string.IsNullOrWhiteSpace(swing.ClubName))
        {
            ComparisonMessage = "A recorded club is needed to compare this swing.";
            return;
        }

        try
        {
            var comparableSwings = await _repo.GetComparableSwingsAsync(swing);
            if (SelectedSwing != swing || Id != id)
                return;

            if (comparableSwings.Count == 0)
            {
                ComparisonMessage = "Record another swing with this club to compare.";
                return;
            }

            ComparisonChoices =
            [
                new ComparisonChoice(null, "No comparison"),
                .. comparableSwings.Select(candidate => new ComparisonChoice(candidate.Id,
                    candidate.TempoRatio is double ratio
                        ? $"{candidate.TakeawayTime:g} · {ratio:F2}:1 · #{candidate.Id}"
                        : $"{candidate.TakeawayTime:g} · #{candidate.Id}"))
            ];
        }
        catch (Exception ex)
        {
            if (SelectedSwing == swing && Id == id)
                ComparisonMessage = "Could not load comparison swings.";
            _logger.LogError(ex, "Could not load comparisons for swing {SwingId}", id);
        }
    }

    public async Task SelectComparisonAsync(ComparisonChoice? choice)
    {
        if (SelectedSwing is not { } current || !CanChooseComparison)
            return;

        int request = ++_comparisonRequest;
        ReferenceReplay = null;
        if (_comparison is not null)
        {
            _comparison = null;
            BuildTimeline(current);
        }

        ComparisonMessage = null;
        if (choice?.SwingId is not int comparisonId)
            return;

        ComparisonMessage = "Loading comparison…";
        try
        {
            var reference = await _repo.GetSwingByIdAsync(comparisonId);
            if (request != _comparisonRequest || Id != current.Id)
                return;

            if (reference is null || GetSwingTrace(reference) is not { Impact: not null } trace)
            {
                ComparisonMessage = "This reference swing has no usable impact timing.";
                return;
            }

            _comparison = trace;
            ReferenceReplay = SwingReplay.Create(reference);
            ComparisonMessage = null;
            BuildTimeline(current);
        }
        catch (Exception ex)
        {
            if (request == _comparisonRequest && Id == current.Id)
                ComparisonMessage = "Could not load the reference swing.";
            _logger.LogError(ex, "Could not load reference swing {SwingId}", comparisonId);
        }
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        Id = (int)query["SwingId"];
    }

    private void BuildTimeline(Swing swing)
    {
        if (GetSwingTrace(swing) is not { } current)
            return;

        var comparison = _comparison;
        var timeAxis = TimelineTimeAxes[0];
        timeAxis.MinLimit = comparison is null ? 0 : null;
        timeAxis.MinStep = comparison is null ? 0.1 : 0.5;
        timeAxis.ForceStepToMin = comparison is not null;
        double origin = comparison is null ? 0 : current.Impact!.Value;
        if (current.Top is double top && current.Impact is double impact)
        {
            TimelineSections =
            [
                CreatePhaseSection(-origin, top - origin, new SKColor(82, 140, 224)),
                CreatePhaseSection(top - origin, impact - origin, new SKColor(227, 139, 66)),
                CreatePhaseSection(impact - origin, current.Points[^1].X!.Value - origin, new SKColor(50, 167, 131)),
                CreatePhaseMarker(top - origin),
                CreatePhaseMarker(impact - origin)
            ];
            if (comparison is null)
                PhaseMarkers = $"Top {top:F2} s   ·   Detected impact {impact:F2} s";
        }

        var currentSeries = CreateTimelineSeries(current, "Current swing", CurrentSwingColor, origin, dashed: false);
        if (comparison is null)
        {
            TimelineSeries = [currentSeries];
            ComparisonTiming = null;
            return;
        }

        double currentDownswing = current.Impact!.Value - current.Top!.Value;
        double referenceDownswing = comparison.Impact!.Value - comparison.Top!.Value;
        TimelineSections = [.. TimelineSections, CreatePhaseMarker(-referenceDownswing, ReferenceSwingColor)];
        PhaseMarkers = $"Current top {-currentDownswing:F2} s   ·   Reference top {-referenceDownswing:F2} s";
        TimelineSeries =
        [
            currentSeries,
            CreateTimelineSeries(comparison, "Reference swing", ReferenceSwingColor, comparison.Impact.Value, dashed: true)
        ];
        ComparisonTiming = $"Backswing {FormatTimingDelta(current.Top.Value - comparison.Top.Value)}\n" +
                           $"Downswing {FormatTimingDelta(currentDownswing - referenceDownswing)}";
    }

    private static SwingTrace? GetSwingTrace(Swing swing)
    {
        var timedSamples = swing.Data.Where(sample => sample.TimeStamp != default)
            .OrderBy(sample => sample.TimeStamp).ToArray();
        if (timedSamples.Length < 2 || timedSamples[0].TimeStamp == timedSamples[^1].TimeStamp)
            return null;

        var firstTime = timedSamples[0].TimeStamp;
        var lastTime = timedSamples[^1].TimeStamp;
        bool hasPhases = swing.TakeawayTime is DateTime takeaway && takeaway >= firstTime &&
            swing.TopTime is DateTime top && top > takeaway &&
            swing.ImpactTime is DateTime impact && impact > top && impact <= lastTime;
        var start = hasPhases ? swing.TakeawayTime!.Value : firstTime;
        double ElapsedSeconds(DateTime time) => (time - start).TotalSeconds;

        var points = timedSamples.Where(sample => sample.TimeStamp >= start)
            .Select(sample => new ObservablePoint(ElapsedSeconds(sample.TimeStamp),
                Math.Sqrt(sample.Gx * sample.Gx + sample.Gy * sample.Gy + sample.Gz * sample.Gz)))
            .Where(point => point.Y is double speed && double.IsFinite(speed))
            .ToArray();
        if (points.Length < 2 || points[0].X == points[^1].X)
            return null;

        return new SwingTrace(points, hasPhases ? ElapsedSeconds(swing.TopTime!.Value) : null,
            hasPhases ? ElapsedSeconds(swing.ImpactTime!.Value) : null);
    }

    private static LineSeries<ObservablePoint> CreateTimelineSeries(
        SwingTrace trace, string name, SKColor color, double origin, bool dashed)
    {
        var stroke = new SolidColorPaint(color) { StrokeThickness = 3 };
        if (dashed)
            stroke.PathEffect = new DashEffect([7, 4]);

        return new LineSeries<ObservablePoint>
        {
            Values = origin == 0 ? trace.Points : trace.Points.Select(point => new ObservablePoint(point.X - origin, point.Y)).ToArray(),
            Name = name,
            GeometrySize = 0,
            Fill = null,
            LineSmoothness = 0,
            Stroke = stroke,
            XToolTipLabelFormatter = point => $"{point.Coordinate.SecondaryValue:F2} s",
            YToolTipLabelFormatter = point =>
            {
                var seconds = point.Coordinate.SecondaryValue + origin;
                string? phase = trace.Top is null ? null
                    : seconds < trace.Top ? "Backswing"
                    : seconds < trace.Impact ? "Downswing"
                    : "Follow-through";
                var speed = $"{point.Coordinate.PrimaryValue:F0} °/s";
                return phase is null ? $"{name} · {speed}" : $"{name} · {phase} · {speed}";
            }
        };
    }

    private static string FormatTimingDelta(double seconds)
    {
        double milliseconds = Math.Round(seconds * 1000);
        return milliseconds switch
        {
            < 0 => $"{-milliseconds:F0} ms shorter",
            > 0 => $"{milliseconds:F0} ms longer",
            _ => "same duration"
        };
    }

    private static RectangularSection CreatePhaseSection(double from, double to, SKColor color) => new()
    {
        Xi = from,
        Xj = to,
        Fill = new SolidColorPaint(color.WithAlpha(60))
    };

    private static RectangularSection CreatePhaseMarker(double seconds) => new()
    {
        Xi = seconds,
        Xj = seconds,
        Stroke = new SolidColorPaint(new SKColor(118, 127, 142)) { StrokeThickness = 1.5f }
    };

    private static RectangularSection CreatePhaseMarker(double seconds, SKColor color) => new()
    {
        Xi = seconds,
        Xj = seconds,
        Stroke = new SolidColorPaint(color) { StrokeThickness = 1.5f, PathEffect = new DashEffect([5, 4]) }
    };

    private static LineSeries<double> CreateSensorSeries(IEnumerable<double> values, string name, SKColor color) => new()
    {
        Values = values.ToArray(),
        Name = name,
        GeometrySize = 0,
        Stroke = new SolidColorPaint(color) { StrokeThickness = 4 }
    };

    public sealed record ComparisonChoice(int? SwingId, string Label);

    private sealed record SwingTrace(ObservablePoint[] Points, double? Top, double? Impact);
}
