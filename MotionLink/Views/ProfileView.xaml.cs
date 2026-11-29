using MotionLink.ViewModels;

namespace MotionLink.Views;

public partial class ProfileView : BaseContentPage
{
    public ProfileView(ProfileViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
