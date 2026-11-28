// CONTROLLER (F1 Abrar): Real-Time Multiplayer Quiz Battle.
// Pages:  GET /battle            -> Views/Battle/Index.cshtml (my waiting / running matches)
//         GET /battle/{matchId}  -> Views/Battle/Play.cshtml  (live screen, wwwroot/js/battle.js)
// The live part (join, answer, leave) goes through the SignalR hub: Hubs/GameHub.Battle.cs.
// JSON for page scripts: GET /api/battles/active, GET /api/battles/{id}, POST /api/battles/{id}/leave
using BrainBattle.Core;
using BrainBattle.Models;
using BrainBattle.Services;
using BrainBattle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace BrainBattle.Controllers;

[Authorize]
public class BattleController : AppController
{
    private readonly BattleService _battles;

    public BattleController(BattleService battles)
    {
        _battles = battles;
    }

    private IMongoCollection<Match> Matches => Db.Collection<Match>("matches");

    private Task<List<Match>> ActiveMatchesAsync()
    {
        var me = MeId;
        return Matches.Find(m => m.Players.Any(p => p.User == me) && (m.Status == "waiting" || m.Status == "active"))
            .SortByDescending(m => m.CreatedAt).ToListAsync();
    }

    private async Task<Match> LoadMyMatchAsync(string id)
    {
        if (!Ids.IsValid(id)) throw new HttpError(404, "Match not found");
        var match = await Matches.Find(m => m.Id == id).FirstOrDefaultAsync();
        if (match == null) throw new HttpError(404, "Match not found");
        if (match.PlayerOf(MeId) == null) throw new HttpError(403, "Not your match");
        return match;
    }

    // GET /battle
    [HttpGet("/battle")]
    public async Task<IActionResult> Index() =>
        Page("Battle/Index", new BattleIndexViewModel { Matches = await ActiveMatchesAsync() });

    // GET /battle/{matchId}
    [HttpGet("/battle/{matchId}")]
    public async Task<IActionResult> Play(string matchId)
    {
        var match = await LoadMyMatchAsync(matchId);
        return Page("Battle/Play", new BattlePlayViewModel { MatchId = match.Id, Mode = match.Mode, MeId = MeId });
    }

    // GET /api/battles/active  - my waiting or running matches
    [HttpGet("/api/battles/active")]
    public async Task<IActionResult> ListActive()
    {
        var matches = await ActiveMatchesAsync();
        return Ok(new
        {
            matches = matches.Select(m => new
            {
                _id = m.Id,
                m.Mode,
                m.Status,
                players = m.Players.Select(p => new { p.User, p.Username }),
                m.CreatedAt,
            }),
        });
    }

    // GET /api/battles/{id}  - current state (players only, never the correct answer)
    [HttpGet("/api/battles/{id}")]
    public async Task<IActionResult> GetMatch(string id) =>
        Ok(new { match = BattleService.PublicState(await LoadMyMatchAsync(id)) });

    // POST /api/battles/{id}/leave  - forfeit
    [HttpPost("/api/battles/{id}/leave")]
    public async Task<IActionResult> LeaveMatch(string id)
    {
        Ids.Oid(id);
        await _battles.ForfeitAsync(id, MeId);
        return Ok(new { ok = true });
    }
}
