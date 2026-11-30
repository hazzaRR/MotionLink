using MotionLink.ViewModels;

namespace MotionLink.Views;

public partial class HistoryView
{
	public HistoryView(HistoryViewModel historyViewModel)
	{
		BindingContext = historyViewModel;
		InitializeComponent();
	}
}