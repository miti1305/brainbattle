// Unit tests for F12 (Mim): one friendship document per pair of users.
// Run from the repo root: dotnet test BrainBattle.Tests
using BrainBattle.Models;
using Xunit;

namespace BrainBattle.Tests.Mim;

public class FriendshipTests
{
    [Fact]
    public void Pair_key_is_the_same_in_both_directions()
    {
        Assert.Equal(Friendship.KeyFor("aaa", "bbb"), Friendship.KeyFor("bbb", "aaa"));
    }

    [Fact]
    public void Other_returns_the_other_person()
    {
        var f = new Friendship { Requester = "a", Recipient = "b" };
        Assert.Equal("b", f.Other("a"));
        Assert.Equal("a", f.Other("b"));
    }
}
