using MotionLink.ViewModels;

namespace MotionLink.Views;

public partial class SwingDetailPage : BaseContentPage
{
    private bool _openingReplay;

    public SwingDetailPage(SwingDetailViewModel vm)
    {
        BindingContext = vm;
        InitializeComponent();
    }

    protected override void OnDisappearing()
    {
        OrientationReplay.Pause();
        base.OnDisappearing();
    }

    private void OnSensorDataClicked(object? sender, EventArgs e)
    {
        SensorDataContent.IsVisible = !SensorDataContent.IsVisible;
        SensorDataButton.Text = SensorDataContent.IsVisible ? "Hide sensor data" : "Show sensor data";
    }

    private async void OnComparisonChanged(object? sender, EventArgs e)
    {
        if (sender is Picker picker && BindingContext is SwingDetailViewModel viewModel)
            await viewModel.SelectComparisonAsync(picker.SelectedItem as SwingDetailViewModel.ComparisonChoice);
    }

    private async void OnFullScreenReplayRequested(object? sender, EventArgs e)
    {
        if (_openingReplay || OrientationReplay.Replay is null)
            return;

        _openingReplay = true;
        try
        {
            OrientationReplay.Pause();
            await Navigation.PushModalAsync(new SwingReplayPage(OrientationReplay));
        }
        finally
        {
            _openingReplay = false;
        }
    }
}
