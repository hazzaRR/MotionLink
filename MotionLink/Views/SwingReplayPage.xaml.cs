namespace MotionLink.Views;

public partial class SwingReplayPage : ContentPage
{
    private readonly SwingReplayView _preview;

    public SwingReplayPage(SwingReplayView preview)
    {
        _preview = preview;
        InitializeComponent();

        FullScreenReplay.EnableFullScreen();
        FullScreenReplay.Replay = preview.Replay;
        FullScreenReplay.ReferenceReplay = preview.ReferenceReplay;
        FullScreenReplay.HasReferenceSelection = preview.HasReferenceSelection;
        FullScreenReplay.CopyPositionFrom(preview);
    }

    protected override void OnDisappearing()
    {
        FullScreenReplay.Pause();
        _preview.CopyPositionFrom(FullScreenReplay);
        base.OnDisappearing();
    }

    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        CloseButton.IsEnabled = false;
        try
        {
            await Navigation.PopModalAsync();
        }
        finally
        {
            CloseButton.IsEnabled = true;
        }
    }
}
