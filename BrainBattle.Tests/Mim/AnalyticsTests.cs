// Unit tests for F15 (Mim): win rate, accuracy and strongest/weakest category.
// Run from the repo root: dotnet test BrainBattle.Tests
using BrainBattle.Models;
using BrainBattle.Services;
using Xunit;

namespace BrainBattle.Tests.Mim;

public class AnalyticsTests
{
    [Fact]
    public void Win_rate_accuracy_and_categories()
    {
        const string u = "me";
        var matches = new List<Match>
        {
            new()
            {
                Mode = "ranked", FinishedAt = new DateTime(2026, 1, 1), Category = "sci",
                Players = new List<MatchPlayer>
                {
                    new()
                    {
                        User = u, Result = "win", Score = 300, RatingAfter = 1216,
                        Answers = new List<MatchAnswer> { new() { IsCorrect = true }, new() { IsCorrect = true }, new() { IsCorrect = false } },
                    },
                },
            },
            new()
            {
                Mode = "private", FinishedAt = new DateTime(2026, 1, 2), Category = "math",
                Players = new List<MatchPlayer>
                {
                    new()
                    {
                        User = u, Result = "loss", Score = 100,
                        Answers = new List<MatchAnswer> { new() { IsCorrect = false }, new() { IsCorrect = true }, new() { IsCorrect = false } },
                    },
                },
            },
        };
        var names = new Dictionary<string, string> { ["sci"] = "Science", ["math"] = "Maths" };
        var s = AnalyticsService.BuildStats(matches, u, names);
        Assert.Equal(2, s.Totals.Played);
        Assert.Equal(50, s.Totals.WinRate);
        Assert.Equal(50, s.Totals.Accuracy);
        Assert.Equal("Science", s.Strongest.Category);
        Assert.Equal("Maths", s.Weakest.Category);
        Assert.Single(s.RatingHistory);
    }
}
