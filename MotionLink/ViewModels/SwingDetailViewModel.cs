using CommunityToolkit.Mvvm.ComponentModel;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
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

    private readonly ILogger<SwingDetailViewModel> _logger;
    private readonly IMotionLinkRepository _repo;

    [ObservableProperty]
    private int? _id;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTempo), nameof(ShowTempoReference), nameof(TempoMarkerBounds),
        nameof(TempoDisplay), nameof(TempoTimingDisplay), nameof(TempoFeedback))]
    private Swing? _selectedSwing;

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

    private double? TempoRatio => SelectedSwing?.TempoRatio is double ratio && double.IsFinite(ratio) && ratio > 0
        ? ratio
        : null;

    public bool HasTempo => TempoRatio.HasValue;
    public bool ShowTempoReference => HasTempo &&
        !string.Equals(SelectedSwing?.ClubName, "Putter", StringComparison.OrdinalIgnoreCase);
    public Rect TempoMarkerBounds => new(Math.Min((TempoRatio ?? 0) / TempoScaleMax, 1), 0.5, 4, 22);
    public Rect TempoReferenceBounds => new(0.5, 0.5, (TempoReferenceMax - TempoReferenceMin) / TempoScaleMax, 10);
    public string TempoReferenceDisplay => $"Full-swing reference {TempoReferenceMin:F1}:1–{TempoReferenceMax:F1}:1";
    public string? TempoDisplay => TempoRatio is double ratio ? $"{ratio:F2}:1" : null;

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

        var swing = await _repo.GetSwingByIdAsync(id);
        if (Id != id)
            return;

        SelectedSwing = swing;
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
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        Id = (int)query["SwingId"];
    }

    private void BuildTimeline(Swing swing)
    {
        var timedSamples = swing.Data.Where(sample => sample.TimeStamp != default)
            .OrderBy(sample => sample.TimeStamp).ToArray();
        if (timedSamples.Length < 2 || timedSamples[0].TimeStamp == timedSamples[^1].TimeStamp)
            return;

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
            return;

        double? topSeconds = null;
        double? impactSeconds = null;
        if (hasPhases)
        {
            topSeconds = ElapsedSeconds(swing.TopTime!.Value);
            impactSeconds = ElapsedSeconds(swing.ImpactTime!.Value);
            TimelineSections =
            [
                CreatePhaseSection(0, topSeconds.Value, new SKColor(82, 140, 224)),
                CreatePhaseSection(topSeconds.Value, impactSeconds.Value, new SKColor(227, 139, 66)),
                CreatePhaseSection(impactSeconds.Value, ElapsedSeconds(lastTime), new SKColor(50, 167, 131)),
                CreatePhaseMarker(topSeconds.Value),
                CreatePhaseMarker(impactSeconds.Value)
            ];
            PhaseMarkers = $"Top {topSeconds:F2} s   ·   Detected impact {impactSeconds:F2} s";
        }

        TimelineSeries =
        [
            new LineSeries<ObservablePoint>
            {
                Values = points,
                Name = "Rotational speed",
                GeometrySize = 0,
                Fill = null,
                LineSmoothness = 0,
                Stroke = new SolidColorPaint(new SKColor(60, 130, 199)) { StrokeThickness = 3 },
                XToolTipLabelFormatter = point => $"{point.Coordinate.SecondaryValue:F2} s",
                YToolTipLabelFormatter = point =>
                {
                    var seconds = point.Coordinate.SecondaryValue;
                    string? phase = topSeconds is null ? null
                        : seconds < topSeconds ? "Backswing"
                        : seconds < impactSeconds ? "Downswing"
                        : "Follow-through";
                    return phase is null ? $"{point.Coordinate.PrimaryValue:F0} °/s"
                        : $"{phase} · {point.Coordinate.PrimaryValue:F0} °/s";
                }
            }
        ];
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

    private static LineSeries<double> CreateSensorSeries(IEnumerable<double> values, string name, SKColor color) => new()
    {
        Values = values.ToArray(),
        Name = name,
        GeometrySize = 0,
        Stroke = new SolidColorPaint(color) { StrokeThickness = 4 }
    };
}
