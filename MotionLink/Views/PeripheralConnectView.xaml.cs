using MotionLink.ViewModels;

namespace MotionLink.Views;

public partial class PeripheralConnectView
{
	public PeripheralConnectView(PeripheralConnectViewModel peripheralConnectViewModel)
	{
		InitializeComponent();
        BindingContext = peripheralConnectViewModel;
	}
}