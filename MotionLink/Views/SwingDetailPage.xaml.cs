using MotionLink.ViewModels;

namespace MotionLink.Views;

public partial class SwingDetailPage : BaseContentPage
{
    public SwingDetailPage(SwingDetailViewModel vm)
    {
        BindingContext = vm;
        InitializeComponent();
    }

    private void OnSensorDataClicked(object? sender, EventArgs e)
    {
        SensorDataContent.IsVisible = !SensorDataContent.IsVisible;
        SensorDataButton.Text = SensorDataContent.IsVisible ? "Hide sensor data" : "Show sensor data";
    }
}
