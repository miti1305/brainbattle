// View models for F7 Daily Challenge (Farin).
using BrainBattle.Models;

namespace BrainBattle.ViewModels;

public class DailyRankingEntry
{
    public int Rank { get; set; }
    public string Username { get; set; }
    public int Score { get; set; }
    public int HintsUsed { get; set; }
    public int Seconds { get; set; }
    public bool IsMe { get; set; }
}

public class DailyViewModel
{
    public string Date { get; set; }
    public string Type { get; set; }
    public string Difficulty { get; set; }
    public PuzzleAttempt Attempt { get; set; } // my attempt today (null = not started)
    public long SolvedCount { get; set; }
    public int StreakCurrent { get; set; }
    public int StreakBest { get; set; }
    public List<DailyRankingEntry> Ranking { get; set; } = new();

    public bool Done => Attempt != null && (Attempt.Solved || Attempt.GaveUp);
}
