// View models for F14 Activity Feed & Result Sharing (Mim).
using BrainBattle.Models;

namespace BrainBattle.ViewModels;

public class FeedItem
{
    public static readonly string[] Emojis = { "👍", "🎉", "🔥", "😮", "👏" };

    public static readonly Dictionary<string, string> Icons = new()
    {
        ["match_won"] = "⚔️", ["badge_earned"] = "🏅", ["quiz_published"] = "📝",
        ["puzzle_solved"] = "🧩", ["tournament_won"] = "🏆", ["shared_result"] = "📣",
    };

    public Activity Activity { get; set; }
    public Dictionary<string, int> ReactionCounts { get; set; } = new();
    public string MyReaction { get; set; }
    public bool IsMine { get; set; }
}

public class RecentResult
{
    public string MatchId { get; set; }
    public string Result { get; set; }
    public int Score { get; set; }
    public List<string> Opponents { get; set; } = new();
}

public class FeedViewModel
{
    public string Scope { get; set; } = "friends"; // friends | public
    public int Page { get; set; } = 1;
    public bool HasMore { get; set; }
    public List<FeedItem> Items { get; set; } = new();
    public List<RecentResult> Recent { get; set; } = new();
    public ProfileSettings Settings { get; set; }
}
