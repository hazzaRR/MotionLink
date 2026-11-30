using MotionLink.ViewModels;

namespace MotionLink.Views;

public partial class SessionDetailPage
{
	public SessionDetailPage(SessionDetailViewModel vm)
	{
		BindingContext = vm;
		InitializeComponent();
	}
}