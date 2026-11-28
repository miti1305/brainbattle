// CONTROLLER (F2 Abrar): Skill-Based Matchmaking (ranked queue).
// Page:  GET /ranked -> Views/Ranked/Index.cshtml (rating card + queue, script wwwroot/js/ranked.js)
// JSON:  POST /api/matchmaking/join { categoryId? }, POST /api/matchmaking/leave, GET /api/matchmaking/status
// MatchmakingJob pairs players every 5 seconds and the hub sends matchmaking:found { matchId }.
using BrainBattle.Core;
using BrainBattle.Models;
using BrainBattle.Services;
using BrainBattle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace BrainBattle.Controllers;

[Authorize]
public class MatchmakingController : AppController
{
    private readonly RatingService _ratings;
    private readonly MatchmakingService _matchmaking;

    public MatchmakingController(RatingService ratings, MatchmakingService matchmaking)
    {
        _ratings = ratings;
        _matchmaking = matchmaking;
    }

    public class JoinBody
    {
        public string CategoryId { get; set; }
    }

    private IMongoCollection<MatchQueueEntry> Queue => Db.Collection<MatchQueueEntry>("matchqueueentries");

    // GET /ranked
    [HttpGet("/ranked")]
    public async Task<IActionResult> Index()
    {
        var me = MeId;
        var entry = await Queue.Find(e => e.User == me).FirstOrDefaultAsync();
        return Page("Ranked/Index", new RankedViewModel
        {
            Rating = await _ratings.GetOrCreateRatingAsync(me),
            Categories = await Category.AllAsync(Db),
            InQueue = entry != null,
            WaitedSeconds = entry == null ? 0 : (int)Math.Floor((DateTime.UtcNow - entry.JoinedAt).TotalSeconds),
            RangeStep = await _matchmaking.CurrentStepAsync(),
        });
    }

    // POST /api/matchmaking/join  { categoryId? }
    [HttpPost("/api/matchmaking/join")]
    public async Task<IActionResult> Join([FromBody] JoinBody body)
    {
        var me = MeId;
        var running = await Db.Collection<Match>("matches")
            .Find(m => m.Players.Any(p => p.User == me) && m.Mode == "ranked" && (m.Status == "waiting" || m.Status == "active"))
            .FirstOrDefaultAsync();
        if (running != null) return Ok(new { status = "in_match", matchId = running.Id });

        var rating = await _ratings.GetOrCreateRatingAsync(me);
        var categoryId = Ids.IsValid(body?.CategoryId) ? body.CategoryId : null;
        var existing = await Queue.Find(e => e.User == me).FirstOrDefaultAsync();
        var entry = new MatchQueueEntry
        {
            Id = existing?.Id ?? Ids.NewId(),
            User = me,
            Rating = rating.Rating,
            Category = categoryId,
            JoinedAt = DateTime.UtcNow,
        };
        await Queue.ReplaceOneAsync(e => e.User == me, entry, new ReplaceOptions { IsUpsert = true });

        _ = Task.Run(async () =>
        {
            try { await _matchmaking.RunMatchmakingAsync(); } catch { /* the job tries again in 5 seconds */ }
        }); // try to pair straight away
        return Ok(new { status = "queued", rating = rating.Rating, tier = rating.Tier });
    }

    // POST /api/matchmaking/leave
    [HttpPost("/api/matchmaking/leave")]
    public async Task<IActionResult> Leave()
    {
        var me = MeId;
        await Queue.DeleteOneAsync(e => e.User == me);
        return Ok(new { status = "left" });
    }

    // GET /api/matchmaking/status
    [HttpGet("/api/matchmaking/status")]
    public async Task<IActionResult> Status()
    {
        var me = MeId;
        var entry = await Queue.Find(e => e.User == me).FirstOrDefaultAsync();
        if (entry == null) return Ok(new { inQueue = false });
        var now = DateTime.UtcNow;
        return Ok(new
        {
            inQueue = true,
            joinedAt = entry.JoinedAt,
            waitedSeconds = (int)Math.Floor((now - entry.JoinedAt).TotalSeconds),
            allowedRange = MatchmakingService.AllowedRange(entry.JoinedAt, now, await _matchmaking.CurrentStepAsync()),
        });
    }
}
