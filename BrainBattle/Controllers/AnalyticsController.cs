// CONTROLLER (F15 Mim): performance analytics for me or (if allowed) another player.
// Pages:  GET /analytics           -> Views/Analytics/Index.cshtml (my statistics, charts: wwwroot/js/analytics.js)
//         GET /analytics/{userId}  -> the same page for a friend (hidden if the profile is private and you are not friends)
// JSON:   GET /api/analytics/me, GET /api/analytics/users/{userId}
using BrainBattle.Core;
using BrainBattle.Models;
using BrainBattle.Services;
using BrainBattle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace BrainBattle.Controllers;

[Authorize]
public class AnalyticsController : AppController
{
    private readonly AnalyticsService _analytics;

    public AnalyticsController(AnalyticsService analytics)
    {
        _analytics = analytics;
    }

    // Loads the statistics of a user, checking privacy (F14 settings, F12 friends).
    private async Task<(string username, PlayerStats stats)> LoadAsync(string userId)
    {
        if (!Ids.IsValid(userId)) throw new HttpError(404, "User not found");
        var user = await Db.Collection<User>("users").Find(u => u.Id == userId).FirstOrDefaultAsync();
        if (user == null) throw new HttpError(404, "User not found");
        if (userId != MeId)
        {
            var settings = await ProfileSettings.ForUserAsync(Db, userId);
            if (settings.ProfilePrivate)
            {
                var key = Friendship.KeyFor(userId, MeId);
                var friends = await Db.Collection<Friendship>("friendships").Find(f => f.PairKey == key && f.Status == "accepted").AnyAsync();
                if (!friends) throw new HttpError(403, "This profile is private");
            }
        }
        return (user.Username, await _analytics.StatsForAsync(userId));
    }

    // GET /analytics
    [HttpGet("/analytics")]
    public async Task<IActionResult> Index()
    {
        var (username, stats) = await LoadAsync(MeId);
        return Page("Analytics/Index", new AnalyticsViewModel { Username = username, IsMe = true, Stats = stats });
    }

    // GET /analytics/{userId}
    [HttpGet("/analytics/{userId}")]
    public async Task<IActionResult> ForUser(string userId)
    {
        try
        {
            var (username, stats) = await LoadAsync(userId);
            return Page("Analytics/Index", new AnalyticsViewModel { Username = username, IsMe = userId == MeId, Stats = stats });
        }
        catch (HttpError ex) when (ex.Status == 403)
        {
            return Page("Analytics/Index", new AnalyticsViewModel { Error = ex.Message });
        }
    }

    // GET /api/analytics/me
    [HttpGet("/api/analytics/me")]
    public async Task<IActionResult> MyStats()
    {
        var (username, stats) = await LoadAsync(MeId);
        return Ok(new { username, stats });
    }

    // GET /api/analytics/users/{userId}
    [HttpGet("/api/analytics/users/{userId}")]
    public async Task<IActionResult> UserStats(string userId)
    {
        var (username, stats) = await LoadAsync(userId);
        return Ok(new { username, stats });
    }
}
