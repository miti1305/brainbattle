// View models for F13 Clans / Study Groups (Mim).
using BrainBattle.Models;

namespace BrainBattle.ViewModels;

public class ClanListItem
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public int MemberCount { get; set; }
    public int MemberCap { get; set; }
}

public class ClansIndexViewModel
{
    public ClanListItem Mine { get; set; }
    public string Q { get; set; }
    public List<ClanListItem> Clans { get; set; } = new();
}

public class ClanMemberRow
{
    public string UserId { get; set; }
    public string Username { get; set; }
    public string Role { get; set; }
    public DateTime JoinedAt { get; set; }
    public int Points { get; set; }
    public int Wins { get; set; }
    public int Rating { get; set; }
    public string Tier { get; set; }
}

public class ClanDetailsViewModel
{
    public Clan Clan { get; set; }
    public List<ClanMemberRow> Leaderboard { get; set; } = new();
    public int Score { get; set; }
    public string MyRole { get; set; }
    public string MeId { get; set; }

    public bool CanManage => MyRole == "owner" || MyRole == "admin";

    // Owner removes anyone except the owner; admins remove members.
    public bool CanRemove(ClanMemberRow m) =>
        m.UserId != MeId && ((MyRole == "owner" && m.Role != "owner") || (MyRole == "admin" && m.Role == "member"));
}
