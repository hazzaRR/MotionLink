namespace MotionLink.Models;

public class SessionOverview
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime DateStart { get; set; }
    public DateTime? DateEnd { get; set; }
    public int SwingCount { get; set; } = 0;
    public string? ClubNames { get; set; }

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "Unnamed session" : Name;
    public string ClubsDisplay => ClubNames ?? (SwingCount == 0 ? "—" : "Clubs not recorded");
}
