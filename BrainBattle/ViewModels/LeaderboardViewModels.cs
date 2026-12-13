// View models for F3 Leaderboards (Abrar).
using BrainBattle.Models;

namespace BrainBattle.ViewModels;

public class LeaderboardEntry
{
    public int Rank { get; set; }
    public string UserId { get; set; }
    public string Username { get; set; }
    public int Rating { get; set; }
    public string Tier { get; set; }
    public int Wins { get; set; }
    public int GamesPlayed { get; set; }
    public int Value { get; set; } // rating, weekly points or category points (depends on the type)
}

public class LeaderboardViewModel
{
    public static readonly (string Key, string Label)[] Tabs =
        { ("global", "Global"), ("weekly", "This week"), ("category", "By category"), ("friends", "Friends") };

    public string Type { get; set; } = "global";
    public string Category { get; set; }
    public List<Category> Categories { get; set; } = new();
    public List<LeaderboardEntry> Entries { get; set; } = new();
    public LeaderboardEntry Me { get; set; }

    public string ValueLabel => Type == "weekly" ? "Weekly points" : Type == "category" ? "Points" : "Rating";
}
