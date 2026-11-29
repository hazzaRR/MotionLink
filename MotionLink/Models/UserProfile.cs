namespace MotionLink.Models;

public sealed record UserProfile(string DisplayName, string Region, string Theme, string SpeedUnit,
    string AccelerationUnit, bool IsRightHanded)
{
    private const string HandednessKey = "SwingRightHanded";

    public static UserProfile Load() => new(
        Preferences.Default.Get("Profile.DisplayName", "Golfer"),
        Preferences.Default.Get("Profile.Region", string.Empty),
        Preferences.Default.Get("Profile.Theme", "System"),
        Preferences.Default.Get("Profile.SpeedUnit", "mph"),
        Preferences.Default.Get("Profile.AccelerationUnit", "g"),
        Preferences.Default.Get(HandednessKey, true));

    public void Save()
    {
        Preferences.Default.Set("Profile.DisplayName", DisplayName);
        Preferences.Default.Set("Profile.Region", Region);
        Preferences.Default.Set("Profile.Theme", Theme);
        Preferences.Default.Set("Profile.SpeedUnit", SpeedUnit);
        Preferences.Default.Set("Profile.AccelerationUnit", AccelerationUnit);
        SaveHandedness(IsRightHanded);
    }

    public static void SaveHandedness(bool isRightHanded) =>
        Preferences.Default.Set(HandednessKey, isRightHanded);

    public void ApplyTheme()
    {
        if (Application.Current is { } app)
            app.UserAppTheme = Theme switch
            {
                "Light" => AppTheme.Light,
                "Dark" => AppTheme.Dark,
                _ => AppTheme.Unspecified
            };
    }

    public static string FormatSpeed(double metresPerSecond) =>
        Preferences.Default.Get("Profile.SpeedUnit", "mph") switch
        {
            "m/s" => $"{metresPerSecond:F1} m/s",
            "km/h" => $"{metresPerSecond * 3.6:F1} km/h",
            _ => $"{metresPerSecond / 0.44704:F1} mph"
        };

    public static string FormatAcceleration(double g) =>
        Preferences.Default.Get("Profile.AccelerationUnit", "g") == "m/s²"
            ? $"{g * 9.80665:F1} m/s²"
            : $"{g:F1} g";
}
