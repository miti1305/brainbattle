// Unit tests for F1 (Abrar): battle results and the Elo rating change when a ranked battle ends.
// Run from the repo root: dotnet test BrainBattle.Tests
using BrainBattle.Models;
using BrainBattle.Services;
using Xunit;

namespace BrainBattle.Tests.Abrar;

public class BattleTests
{
    [Fact]
    public void Highest_score_wins_and_forfeit_is_marked()
    {
        var players = new List<MatchPlayer>
        {
            new() { Score = 300 }, new() { Score = 500 }, new() { Score = 900, Forfeited = true },
        };
        BattleService.DecideResults(players);
        Assert.Equal(new[] { "loss", "win", "forfeit" }, players.Select(p => p.Result));
    }

    [Fact]
    public void Equal_top_scores_are_a_draw()
    {
        var players = new List<MatchPlayer> { new() { Score = 400 }, new() { Score = 400 } };
        BattleService.DecideResults(players);
        Assert.Equal(new[] { "draw", "draw" }, players.Select(p => p.Result));
    }

    [Fact]
    public void Player_1200_beats_1400_gains_24()
    {
        var c = EloService.CalculateRatingChanges(new List<EloService.EloPlayer>
        {
            new("a", 1200, 900),
            new("b", 1400, 500),
        });
        Assert.Equal(24, c["a"]);
        Assert.Equal(-24, c["b"]);
    }

    [Fact]
    public void Draw_between_equal_players_changes_nothing()
    {
        var c = EloService.CalculateRatingChanges(new List<EloService.EloPlayer>
        {
            new("a", 1200, 300),
            new("b", 1200, 300),
        });
        Assert.Equal(0, c["a"]);
        Assert.Equal(0, c["b"]);
    }

    [Fact]
    public void Expected_score_is_half_for_equal_ratings()
    {
        Assert.Equal(0.5, EloService.ExpectedScore(1500, 1500), 3);
    }
}
