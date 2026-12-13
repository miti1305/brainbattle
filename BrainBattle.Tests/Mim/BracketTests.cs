// Unit tests for F11 (Mim): single elimination with byes, round robin and champions.
// Run from the repo root: dotnet test BrainBattle.Tests
using BrainBattle.Services;
using Xunit;

namespace BrainBattle.Tests.Mim;

public class BracketTests
{
    private static double Fixed() => 0.5; // deterministic shuffle

    [Fact]
    public void Six_players_get_an_8_slot_bracket_with_2_byes()
    {
        var b = BracketService.GenerateSingleElimination(new[] { "a", "b", "c", "d", "e", "f" }, Fixed);
        var r1 = b.Where(m => m.Round == 1).ToList();
        Assert.Equal(4, r1.Count);
        Assert.Equal(2, r1.Count(m => m.IsBye));
        Assert.Equal(2, b.Count(m => m.Round == 2));
        Assert.Single(b.Where(m => m.Round == 3));
    }

    [Fact]
    public void Winners_advance_until_a_champion_is_declared()
    {
        var b = BracketService.GenerateSingleElimination(new[] { "a", "b", "c", "d" }, Fixed);
        string champion = null;
        for (var guard = 0; guard < 10 && champion == null; guard++)
        {
            var i = b.FindIndex(m => m.Status == "ready");
            champion = BracketService.RecordResult("single", b, i, new BracketService.ResultInput { WinnerId = b[i].PlayerA }).ChampionId;
        }
        Assert.NotNull(champion);
        Assert.All(b, m => Assert.Equal("done", m.Status));
    }

    [Fact]
    public void Draw_is_rejected_in_knockout()
    {
        var b = BracketService.GenerateSingleElimination(new[] { "a", "b" }, Fixed);
        Assert.Throws<ArgumentException>(() => BracketService.RecordResult("single", b, 0, new BracketService.ResultInput { IsDraw = true }));
    }

    [Fact]
    public void Four_players_play_6_matches_with_3_1_0_points()
    {
        var ids = new[] { "a", "b", "c", "d" };
        var b = BracketService.GenerateRoundRobin(ids, Fixed);
        Assert.Equal(6, b.Count);
        string champion = null;
        for (var i = 0; i < b.Count; i++)
        {
            var m = b[i];
            var winner = m.PlayerA == "a" || m.PlayerB == "a" ? "a" : m.PlayerA;
            champion = BracketService.RecordResult("roundrobin", b, i, new BracketService.ResultInput { WinnerId = winner }, ids).ChampionId ?? champion;
        }
        Assert.Equal("a", champion);
        Assert.Equal(9, BracketService.RoundRobinStandings(b, ids)[0].Points);
    }
}
