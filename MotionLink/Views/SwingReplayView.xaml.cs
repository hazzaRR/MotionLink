using System.Diagnostics;
using MotionLink.Models;

namespace MotionLink.Views;

public partial class SwingReplayView : ContentView
{
    public static readonly BindableProperty ReplayProperty = BindableProperty.Create(
        nameof(Replay), typeof(SwingReplay), typeof(SwingReplayView),
        propertyChanged: (view, _, value) => ((SwingReplayView)view).LoadReplay((SwingReplay?)value));

    public static readonly BindableProperty ReferenceReplayProperty = BindableProperty.Create(
        nameof(ReferenceReplay), typeof(SwingReplay), typeof(SwingReplayView),
        propertyChanged: (view, _, _) => ((SwingReplayView)view).UpdateReference());

    public static readonly BindableProperty HasReferenceSelectionProperty = BindableProperty.Create(
        nameof(HasReferenceSelection), typeof(bool), typeof(SwingReplayView),
        propertyChanged: (view, _, _) => ((SwingReplayView)view).UpdateReferenceLabel());

    private readonly ClubReplayDrawable _club = new();
    private readonly Stopwatch _playbackClock = new();
    private readonly IDispatcherTimer _timer;
    private double _playbackStart;
    private double _firstFrame;
    private double _lastFrame;
    private bool _updatingSlider;
    private bool _fullScreen;
    private bool _sideBySideLayout;
    private float _orbitStartYaw;
    private float _orbitStartPitch;

    public event EventHandler? FullScreenRequested;

    public SwingReplay? Replay
    {
        get => (SwingReplay?)GetValue(ReplayProperty);
        set => SetValue(ReplayProperty, value);
    }

    public SwingReplay? ReferenceReplay
    {
        get => (SwingReplay?)GetValue(ReferenceReplayProperty);
        set => SetValue(ReferenceReplayProperty, value);
    }

    public bool HasReferenceSelection
    {
        get => (bool)GetValue(HasReferenceSelectionProperty);
        set => SetValue(HasReferenceSelectionProperty, value);
    }

    private SwingReplay? AlignedReference => Replay?.Impact is not null && ReferenceReplay?.Impact is not null
        ? ReferenceReplay
        : null;

    private double Position => _firstFrame + PositionSlider.Value;

    public SwingReplayView()
    {
        InitializeComponent();
        Scene.Drawable = _club;
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(33);
        _timer.Tick += OnPlaybackTick;
        Unloaded += (_, _) => Pause();
    }

    public void Pause()
    {
        _timer.Stop();
        _playbackClock.Reset();
        PlayButton.Text = "Play at ¼ speed";
    }

    internal void EnableFullScreen()
    {
        _fullScreen = true;
        FullScreenButton.IsVisible = false;
        PivotLabel.IsVisible = false;
        OrbitHint.IsVisible = true;
        Scene.HeightRequest = -1;
        var orbit = new PanGestureRecognizer();
        orbit.PanUpdated += OnCameraDragged;
        Scene.GestureRecognizers.Add(orbit);
    }

    internal void CopyPositionFrom(SwingReplayView other)
    {
        if (!ReferenceEquals(Replay, other.Replay) || Replay is null)
            return;

        _club.SideView = other._club.SideView;
        _club.SetOrbit(other._club.OrbitYaw, other._club.OrbitPitch);
        UpdateCameraButton();
        Seek(other.Position);
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (!_fullScreen || width <= 0 || height <= 0)
            return;

        bool sideBySide = width >= 580 && width > height;
        if (sideBySide == _sideBySideLayout)
            return;

        _sideBySideLayout = sideBySide;
        ReplayContent.ColumnDefinitions.Clear();
        ReplayContent.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(sideBySide ? 3 : 1, GridUnitType.Star)
        });
        if (sideBySide)
            ReplayContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });

        ReplayContent.ColumnSpacing = sideBySide ? 14 : 0;
        Grid.SetColumn(ReplayCaption, sideBySide ? 1 : 0);
        Grid.SetRow(SceneFrame, sideBySide ? 0 : 1);
        Grid.SetRowSpan(SceneFrame, sideBySide ? 3 : 1);
        Grid.SetColumn(ReplayControls, sideBySide ? 1 : 0);
        Grid.SetRow(ReplayControls, sideBySide ? 1 : 2);
        ReplayControls.VerticalOptions = sideBySide ? LayoutOptions.Center : LayoutOptions.Fill;
    }

    private void LoadReplay(SwingReplay? replay)
    {
        Pause();
        ReplayContent.IsVisible = replay is not null;
        UnavailableLabel.IsVisible = replay is null;
        _club.Shot = replay?.Impact is double impact ? ReplayShot.Create(replay, impact) : null;
        ShotLabel.IsVisible = _club.Shot.HasValue;
        UpdateReferenceLabel();
        if (replay is null)
            return;

        TopButton.IsVisible = replay.Top.HasValue;
        ImpactButton.IsVisible = replay.Impact.HasValue;
        MarkerControls.IsVisible = replay.Top.HasValue || replay.Impact.HasValue;
        SetPlaybackRange(replay, position: null);
    }

    private void UpdateReference()
    {
        UpdateReferenceLabel();
        if (Replay is not { } replay)
            return;

        Pause();
        SetPlaybackRange(replay, Position);
    }

    private void UpdateReferenceLabel()
    {
        ReferenceLabel.IsVisible = AlignedReference is not null || HasReferenceSelection;
        ReferenceLabel.Text = AlignedReference is not null
            ? "Purple ghost club · aligned at detected impact"
            : "The selected swing has no 3D replay that can be aligned at impact.";
    }

    private void SetPlaybackRange(SwingReplay replay, double? position)
    {
        _firstFrame = 0;
        _lastFrame = replay.Duration;
        if (replay.Impact is double impact)
        {
            _lastFrame = Math.Max(_lastFrame, impact + ReplayShot.Duration);
            if (AlignedReference is { } reference)
            {
                double offset = impact - reference.Impact!.Value;
                _firstFrame = Math.Min(0, offset);
                _lastFrame = Math.Max(_lastFrame, offset + reference.Duration);
            }
        }

        _updatingSlider = true;
        PositionSlider.Maximum = _lastFrame - _firstFrame;
        _updatingSlider = false;
        Seek(position ?? _firstFrame);
    }

    private void OnPlayClicked(object? sender, EventArgs e)
    {
        if (_timer.IsRunning)
        {
            Pause();
            return;
        }
        if (Replay is null)
            return;

        _playbackStart = PositionSlider.Value >= PositionSlider.Maximum ? _firstFrame : Position;
        Seek(_playbackStart);
        PlayButton.Text = "Pause";
        _playbackClock.Restart();
        _timer.Start();
    }

    private void OnPlaybackTick(object? sender, EventArgs e)
    {
        if (Replay is null)
            return;

        var position = Math.Min(_lastFrame, _playbackStart + _playbackClock.Elapsed.TotalSeconds / 4);
        Seek(position);
        if (position >= _lastFrame)
            Pause();
    }

    private void OnPositionChanged(object? sender, ValueChangedEventArgs e)
    {
        if (_updatingSlider || Replay is null)
            return;

        Pause();
        DrawFrame(_firstFrame + e.NewValue);
    }

    private void OnTopClicked(object? sender, EventArgs e) => JumpTo(Replay?.Top);
    private void OnImpactClicked(object? sender, EventArgs e) => JumpTo(Replay?.Impact);

    private void JumpTo(double? time)
    {
        if (time is not double position)
            return;

        Pause();
        Seek(position);
    }

    private void OnCameraClicked(object? sender, EventArgs e)
    {
        _club.SideView = !HasCameraOrbit && !_club.SideView;
        _club.SetOrbit(0, 0);
        UpdateCameraButton();
        Scene.Invalidate();
    }

    private void OnCameraDragged(object? sender, PanUpdatedEventArgs e)
    {
        switch (e.StatusType)
        {
            case GestureStatus.Started:
                _orbitStartYaw = _club.OrbitYaw;
                _orbitStartPitch = _club.OrbitPitch;
                break;
            case GestureStatus.Running:
                _club.SetOrbit(_orbitStartYaw - (float)e.TotalX * 0.012f, _orbitStartPitch - (float)e.TotalY * 0.009f);
                UpdateCameraButton();
                Scene.Invalidate();
                break;
        }
    }

    private bool HasCameraOrbit => _club.OrbitYaw != 0 || _club.OrbitPitch != 0;

    private void UpdateCameraButton() =>
        CameraButton.Text = HasCameraOrbit ? "Reset view" : _club.SideView ? "Angled view" : "Side view";

    private void OnFullScreenClicked(object? sender, EventArgs e) => FullScreenRequested?.Invoke(this, EventArgs.Empty);

    private void Seek(double position)
    {
        position = Math.Clamp(position, _firstFrame, _lastFrame);
        _updatingSlider = true;
        PositionSlider.Value = position - _firstFrame;
        _updatingSlider = false;
        DrawFrame(position);
    }

    private void DrawFrame(double seconds)
    {
        if (Replay is not { } replay)
            return;

        _club.ShowCurrent = seconds >= 0;
        _club.Orientation = replay.OrientationAt(seconds);
        _club.GhostOrientation = null;
        double? impactOffset = replay.Impact is double contactTime ? seconds - contactTime : null;
        _club.ShotProgress = impactOffset is double sinceImpact
            ? (float)Math.Clamp(sinceImpact / ReplayShot.Duration, 0, 1)
            : 0;
        if (AlignedReference is { } reference && impactOffset is double offset)
        {
            double referenceTime = reference.Impact!.Value + offset;
            if (referenceTime >= -0.000001 && referenceTime <= reference.Duration + 0.000001)
                _club.GhostOrientation = reference.OrientationAt(referenceTime);
        }
        Scene.Invalidate();

        string? marker = replay.Impact is double impact && Math.Abs(seconds - impact) < 0.0005 ? "Detected impact"
            : replay.Top is double top && Math.Abs(seconds - top) < 0.0005 ? "Top of backswing"
            : seconds < 0 ? "Before current swing"
            : seconds > replay.Duration ? "After current swing"
            : replay.Top is not double transition || replay.Impact is not double contact || transition >= contact ? null
            : seconds < transition ? "Backswing"
            : seconds < contact ? "Downswing"
            : "Follow-through";
        string position = AlignedReference is not null && impactOffset is double relative
            ? $"{relative:+0.00;-0.00;0.00} s from impact"
            : $"{seconds:F2} / {_lastFrame:F2} s";
        PositionLabel.Text = marker is null ? position : $"{marker} · {position}";
    }
}
