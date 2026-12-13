// Unit tests for F9 (Farin): weakest categories are found from battle answers.
// Run from the repo root: dotnet test BrainBattle.Tests
using BrainBattle.Controllers;
using BrainBattle.Models;
using Xunit;

namespace BrainBattle.Tests.Farin;

public class RecommendationTests
{
    [Fact]
    public void Weakest_category_comes_first()
    {
        const string me = "u1";
        var matches = new List<Match>
        {
            new()
            {
                Category = "sci",
                Players = new List<MatchPlayer> { new() { User = me, Answers = new List<MatchAnswer> { new() { IsCorrect = true }, new() { IsCorrect = true } } } },
            },
            new()
            {
                Category = "math",
                Players = new List<MatchPlayer> { new() { User = me, Answers = new List<MatchAnswer> { new() { IsCorrect = false }, new() { IsCorrect = true } } } },
            },
        };
        var acc = RecommendationController.CategoryAccuracyOf(matches, me);
        Assert.Equal("math", acc[0].CategoryId);
        Assert.Equal(50, acc[0].Accuracy);
    }
}
