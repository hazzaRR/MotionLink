using MotionLink.ViewModels;

namespace MotionLink.Views;

public partial class ProfileView
{
    public ProfileView(ProfileViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
