// Unit tests for F2 (Abrar): the allowed rating gap grows while waiting; closest ratings are paired.
// Run from the repo root: dotnet test BrainBattle.Tests
using BrainBattle.Models;
using BrainBattle.Services;
using Xunit;

namespace BrainBattle.Tests.Abrar;

public class MatchmakingTests
{
    [Fact]
    public void Range_widens_while_waiting()
    {
        var now = DateTime.UtcNow;
        Assert.Equal(100, MatchmakingService.AllowedRange(now, now));
        Assert.Equal(250, MatchmakingService.AllowedRange(now.AddSeconds(-30), now));
    }

    [Fact]
    public void Range_never_goes_above_the_maximum()
    {
        var now = DateTime.UtcNow;
        Assert.Equal(MatchmakingService.MaxRange, MatchmakingService.AllowedRange(now.AddMinutes(-30), now));
    }

    [Fact]
    public void Close_ratings_are_paired_far_ratings_wait()
    {
        var now = DateTime.UtcNow;
        var pairs = MatchmakingService.FindPairs(new[]
        {
            new MatchQueueEntry { User = "u1", Rating = 1200, JoinedAt = now },
            new MatchQueueEntry { User = "u2", Rating = 1250, JoinedAt = now },
            new MatchQueueEntry { User = "u3", Rating = 1800, JoinedAt = now },
        }, now);
        Assert.Single(pairs);
        Assert.Equal(new[] { "u1", "u2" }, new[] { pairs[0].A.User, pairs[0].B.User }.OrderBy(x => x));
    }

    [Fact]
    public void Far_ratings_are_paired_after_a_long_wait()
    {
        var now = DateTime.UtcNow;
        var old = now.AddSeconds(-60); // 60 s -> range 400
        var pairs = MatchmakingService.FindPairs(new[]
        {
            new MatchQueueEntry { User = "a", Rating = 1200, JoinedAt = old },
            new MatchQueueEntry { User = "b", Rating = 1550, JoinedAt = old },
        }, now);
        Assert.Single(pairs);
    }

    [Fact]
    public void Different_categories_are_not_paired()
    {
        var now = DateTime.UtcNow;
        var pairs = MatchmakingService.FindPairs(new[]
        {
            new MatchQueueEntry { User = "a", Rating = 1200, JoinedAt = now, Category = "sci" },
            new MatchQueueEntry { User = "b", Rating = 1200, JoinedAt = now, Category = "math" },
        }, now);
        Assert.Empty(pairs);
    }
}
