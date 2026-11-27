using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using MotionLink.Models;
using MotionLink.Repositories;

namespace MotionLink.ViewModels;

public partial class ProfileViewModel(IMotionLinkRepository repository, ILogger<ProfileViewModel> logger)
    : BaseViewModel
{
    public string[] ThemeOptions { get; } = ["System", "Light", "Dark"];
    public string[] SpeedUnits { get; } = ["mph", "km/h", "m/s"];
    public string[] AccelerationUnits { get; } = ["g", "m/s²"];

    [ObservableProperty] private string _displayName = string.Empty;
    [ObservableProperty] private string _region = string.Empty;
    [ObservableProperty] private string _selectedTheme = "System";
    [ObservableProperty] private string _speedUnit = "mph";
    [ObservableProperty] private string _accelerationUnit = "g";
    [ObservableProperty] private bool _isRightHanded;
    [ObservableProperty] private ClubEdit[] _clubs = [];
    [ObservableProperty] private string? _status;
    [ObservableProperty] private bool _isReady;

    private bool _savedHandedness;

    public override async Task LoadAsync()
    {
        try
        {
            var profile = UserProfile.Load();
            if (IsReady)
            {
                // Handedness can also be changed on the Analysis page.
                if (IsRightHanded == _savedHandedness)
                    IsRightHanded = profile.IsRightHanded;
                _savedHandedness = profile.IsRightHanded;
                return;
            }

            DisplayName = profile.DisplayName;
            Region = profile.Region;
            SelectedTheme = profile.Theme;
            SpeedUnit = profile.SpeedUnit;
            AccelerationUnit = profile.AccelerationUnit;
            IsRightHanded = _savedHandedness = profile.IsRightHanded;
            Clubs = (await repository.GetClubsAsync()).Select(club => new ClubEdit(club)).ToArray();
            IsReady = true;
        }
        catch (Exception ex)
        {
            Status = "Could not load your profile and golf bag.";
            logger.LogError(ex, "Could not load profile");
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (!IsReady) return;

        var changes = new List<Club>(Clubs.Length);
        foreach (var row in Clubs)
        {
            if (!double.TryParse(row.ShaftLength, NumberStyles.Float, CultureInfo.CurrentCulture, out double length) ||
                !double.IsFinite(length) || length <= 0)
            {
                Status = $"Enter a valid shaft length in inches for {row.Name}.";
                return;
            }

            changes.Add(new Club
            {
                Id = row.Id, Name = row.Name, Category = row.Category,
                ShaftLengthInches = length, IsInBag = row.IsInBag
            });
        }

        var profile = new UserProfile(string.IsNullOrWhiteSpace(DisplayName) ? "Golfer" : DisplayName.Trim(),
            Region?.Trim() ?? string.Empty, SelectedTheme, SpeedUnit, AccelerationUnit, IsRightHanded);
        try
        {
            await repository.UpdateClubsAsync(changes);
            profile.Save();
            profile.ApplyTheme();
            _savedHandedness = profile.IsRightHanded;
            DisplayName = profile.DisplayName;
            Region = profile.Region;
            Status = "Profile and golf bag saved.";
        }
        catch (Exception ex)
        {
            Status = "Could not save your profile and golf bag. Try again.";
            logger.LogError(ex, "Could not save profile");
        }
    }

    public partial class ClubEdit(Club club) : ObservableObject
    {
        public int Id { get; } = club.Id;
        public string Name { get; } = club.Name;
        public string Category { get; } = club.Category;

        [ObservableProperty] private bool _isInBag = club.IsInBag;
        [ObservableProperty] private string _shaftLength = club.ShaftLengthInches.ToString(CultureInfo.CurrentCulture);
    }
}
