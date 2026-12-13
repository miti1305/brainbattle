// View models for F11 Tournament Management (Mim).
using BrainBattle.Models;
using BrainBattle.Services;

namespace BrainBattle.ViewModels;

public static class TournamentText
{
    public static string StatusColor(string status) => status switch
    {
        "registration" => "info",
        "ongoing" => "primary",
        "finished" => "success",
        _ => "secondary",
    };

    public static string FormatName(string format) => format == "single" ? "Single elimination" : "Round robin";
}

public class TournamentListItem
{
    public Tournament Tournament { get; set; }
    public string CategoryName { get; set; } // null = mixed
    public string OrganizerName { get; set; }
    public string ChampionName { get; set; }
}

public class TournamentsIndexViewModel
{
    public List<TournamentListItem> Items { get; set; } = new();
    public List<Category> Categories { get; set; } = new();
}

public class BracketRow
{
    public int Index { get; set; }
    public BracketMatch Match { get; set; }
    public string PlayerAName { get; set; }
    public string PlayerBName { get; set; }
    public DateTime? Deadline { get; set; }
}

public class StandingRow
{
    public Standing Standing { get; set; }
    public string Username { get; set; }
}

public class TournamentDetailsViewModel
{
    public Tournament Tournament { get; set; }
    public string CategoryName { get; set; }
    public string OrganizerName { get; set; }
    public string ChampionName { get; set; }
    public List<BracketRow> Matches { get; set; } = new();
    public List<StandingRow> Standings { get; set; } // round robin only
    public string MeId { get; set; }

    public bool IsOrganizer => Tournament.Organizer == MeId;
    public bool Registered => Tournament.Participants.Any(p => p.User == MeId);
    public List<int> Rounds => Matches.Select(m => m.Match.Round).Distinct().OrderBy(r => r).ToList();

    public string RoundName(int round)
    {
        if (Tournament.Format == "roundrobin") return $"Round {round}";
        var last = Rounds.LastOrDefault();
        if (round == last) return "Final";
        if (round == last - 1) return "Semi-finals";
        return $"Round {round}";
    }

    public bool IsMine(BracketMatch m) => m.PlayerA == MeId || m.PlayerB == MeId;
}
