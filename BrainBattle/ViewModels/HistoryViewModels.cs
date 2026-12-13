// View models for F5 Match History & Review (Abrar).
namespace BrainBattle.ViewModels;

public class HistoryItem
{
    public string Id { get; set; }
    public string Mode { get; set; }
    public string Category { get; set; }
    public DateTime? FinishedAt { get; set; }
    public string Result { get; set; }
    public int Score { get; set; }
    public int CorrectCount { get; set; }
    public int TotalQuestions { get; set; }
    public int? RatingChange { get; set; }
    public List<string> Opponents { get; set; } = new();
}

public class HistoryListViewModel
{
    public string Mode { get; set; }
    public string From { get; set; }
    public string To { get; set; }
    public int Page { get; set; } = 1;
    public int Pages { get; set; } = 1;
    public long Total { get; set; }
    public List<HistoryItem> Items { get; set; } = new();

    // Link to another page with the same filters.
    public string PageUrl(int page) =>
        $"/history?mode={Uri.EscapeDataString(Mode ?? "")}&from={Uri.EscapeDataString(From ?? "")}&to={Uri.EscapeDataString(To ?? "")}&page={page}";

    public static string ResultColor(string result) => result switch
    {
        "win" => "success",
        "draw" => "warning",
        "forfeit" => "danger",
        _ => "secondary",
    };
}

public class ReviewPlayer
{
    public string Username { get; set; }
    public int Score { get; set; }
    public int CorrectCount { get; set; }
    public string Result { get; set; }
}

public class ReviewQuestion
{
    public string Text { get; set; }
    public List<string> Options { get; set; } = new();
    public int CorrectIndex { get; set; }
    public string Explanation { get; set; }
    public int? MyChoice { get; set; }
    public bool IsCorrect { get; set; }
    public int Points { get; set; }
    public long? TimeMs { get; set; }
}

public class MatchReviewViewModel
{
    public string Id { get; set; }
    public string Mode { get; set; }
    public string Category { get; set; }
    public DateTime? FinishedAt { get; set; }
    public List<ReviewPlayer> Players { get; set; } = new();
    public List<ReviewQuestion> Questions { get; set; } = new();
}
