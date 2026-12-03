// View model for F15 Performance Analytics Dashboard (Mim).
using BrainBattle.Services;

namespace BrainBattle.ViewModels;

public class AnalyticsViewModel
{
    public string Username { get; set; }
    public bool IsMe { get; set; }
    public PlayerStats Stats { get; set; }
    public string Error { get; set; } // e.g. "This profile is private"
}
