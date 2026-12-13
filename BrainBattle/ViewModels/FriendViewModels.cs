// View models for F12 Friends & Social Connections (Mim).
namespace BrainBattle.ViewModels;

public class FriendRow
{
    public string UserId { get; set; }
    public string Username { get; set; }
    public bool Online { get; set; }
    public DateTime Since { get; set; }
}

public class FriendRequestRow
{
    public string Id { get; set; }        // friendship id
    public string UserId { get; set; }
    public string Username { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class UserSuggestion
{
    public string UserId { get; set; }
    public string Username { get; set; }
    public int MutualFriends { get; set; }
}

public class FriendsViewModel
{
    public static readonly string[] Tabs = { "friends", "requests", "add", "blocked" };

    public string Tab { get; set; } = "friends";
    public List<FriendRow> Friends { get; set; } = new();
    public List<FriendRequestRow> Incoming { get; set; } = new();
    public List<FriendRequestRow> Outgoing { get; set; } = new();
    public List<UserSuggestion> Blocked { get; set; } = new();
    public List<UserSuggestion> Suggestions { get; set; } = new();
    public string Query { get; set; }
    public List<UserSuggestion> Results { get; set; } = new();
}
