// View models for F1 Battle (Abrar).
using BrainBattle.Models;

namespace BrainBattle.ViewModels;

public class BattleIndexViewModel
{
    public List<Match> Matches { get; set; } = new();
}

// Sent to wwwroot/js/battle.js as JSON (the live state then comes from the hub).
public class BattlePlayViewModel
{
    public string MatchId { get; set; }
    public string Mode { get; set; }
    public string MeId { get; set; }
}
