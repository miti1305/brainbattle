// CONTROLLER (F3 Abrar): Ranked Rating & Leaderboards.
// Page:  GET /leaderboards?type=global|weekly|category|friends&category=<id>  -> Views/Leaderboards/Index.cshtml
// JSON:  GET /api/leaderboards?type=...&category=...&limit=50,  GET /api/leaderboards/me (my rating card)
// Ratings are updated by RatingService/EloService when a battle ends; WeeklyResetJob clears weekly points.
using BrainBattle.Core;
using BrainBattle.Models;
using BrainBattle.Services;
using BrainBattle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BrainBattle.Controllers;

[Authorize]
public class LeaderboardController : AppController
{
    private readonly RatingService _ratings;

    public LeaderboardController(RatingService ratings)
    {
        _ratings = ratings;
    }

    // Friend ids come from F12 (Mim), read straight from the collection.
    // Before F12 is merged the collection is empty, so the board only shows you.
    private async Task<List<string>> FriendIdsAsync(string userId)
    {
        var me = ObjectId.Parse(userId);
        var filter = new BsonDocument
        {
            { "status", "accepted" },
            { "$or", new BsonArray { new BsonDocument("requester", me), new BsonDocument("recipient", me) } },
        };
        var links = await Db.Raw("friendships").Find(filter).ToListAsync();
        var ids = new List<string> { userId };
        foreach (var f in links)
        {
            var requester = f["requester"].ToString();
            ids.Add(requester == userId ? f["recipient"].ToString() : requester);
        }
        return ids;
    }

    // Builds one leaderboard. All entries are ranked; the page shows the first `limit`.
    private async Task<(List<LeaderboardEntry> entries, LeaderboardEntry me)> BuildAsync(string type, string category, int limit)
    {
        var me = MeId;
        List<LeaderboardEntry> entries;

        if (type == "category")
        {
            if (!Ids.IsValid(category)) throw new HttpError(400, "Choose a category");
            var rows = await Db.AggregateAsync("matches",
                new BsonDocument("$match", new BsonDocument
                {
                    { "status", "finished" },
                    { "category", ObjectId.Parse(category) },
                    { "mode", new BsonDocument("$ne", "casual") },
                }),
                new BsonDocument("$unwind", "$players"),
                new BsonDocument("$group", new BsonDocument
                {
                    { "_id", "$players.user" },
                    { "username", new BsonDocument("$last", "$players.username") },
                    { "points", new BsonDocument("$sum", "$players.score") },
                    { "wins", new BsonDocument("$sum", new BsonDocument("$cond", new BsonArray
                        { new BsonDocument("$eq", new BsonArray { "$players.result", "win" }), 1, 0 })) },
                    { "lastAt", new BsonDocument("$max", "$finishedAt") },
                }),
                new BsonDocument("$sort", new BsonDocument { { "points", -1 }, { "lastAt", 1 } }));

            entries = rows.Select((r, i) => new LeaderboardEntry
            {
                Rank = i + 1,
                UserId = r["_id"].ToString(),
                Username = r.GetValue("username", "").ToString(),
                Wins = r["wins"].ToInt32(),
                Value = r["points"].ToInt32(),
            }).ToList();
        }
        else
        {
            var ratings = Db.Collection<PlayerRating>("playerratings");
            List<PlayerRating> all;
            Func<PlayerRating, int> valueOf = r => r.Rating;
            if (type == "global")
            {
                all = await ratings.Find(r => r.GamesPlayed > 0).SortByDescending(r => r.Rating).ThenBy(r => r.RatedAt).ToListAsync();
            }
            else if (type == "weekly")
            {
                all = await ratings.Find(r => r.WeeklyPoints > 0).SortByDescending(r => r.WeeklyPoints).ThenBy(r => r.WeeklyUpdatedAt).ToListAsync();
                valueOf = r => r.WeeklyPoints;
            }
            else if (type == "friends")
            {
                var ids = await FriendIdsAsync(me);
                all = await ratings.Find(r => ids.Contains(r.User)).SortByDescending(r => r.Rating).ThenBy(r => r.RatedAt).ToListAsync();
            }
            else
            {
                throw new HttpError(400, "Unknown leaderboard type");
            }

            // Look up usernames (like Mongoose populate('user', 'username')).
            var userIds = all.Select(r => r.User).Distinct().ToList();
            var names = (await Db.Collection<User>("users").Find(u => userIds.Contains(u.Id)).ToListAsync())
                .ToDictionary(u => u.Id, u => u.Username);

            entries = all.Where(r => names.ContainsKey(r.User)).Select((r, i) => new LeaderboardEntry
            {
                Rank = i + 1,
                UserId = r.User,
                Username = names[r.User],
                Rating = r.Rating,
                Tier = r.Tier,
                Wins = r.Wins,
                GamesPlayed = r.GamesPlayed,
                Value = valueOf(r),
            }).ToList();
        }

        return (entries.Take(limit).ToList(), entries.FirstOrDefault(e => e.UserId == me));
    }

    // GET /leaderboards
    [HttpGet("/leaderboards")]
    public async Task<IActionResult> Index(string type = "global", string category = null)
    {
        type = LeaderboardViewModel.Tabs.Any(t => t.Key == type) ? type : "global";
        var model = new LeaderboardViewModel { Type = type, Categories = await Category.AllAsync(Db) };
        if (type == "category" && !Ids.IsValid(category)) category = model.Categories.FirstOrDefault()?.Id;
        model.Category = category;
        if (type != "category" || category != null)
        {
            var (entries, me) = await BuildAsync(type, category, 50);
            model.Entries = entries;
            model.Me = me;
        }
        return Page("Leaderboards/Index", model);
    }

    // GET /api/leaderboards?type=global|weekly|category|friends&category=<id>&limit=50
    [HttpGet("/api/leaderboards")]
    public async Task<IActionResult> GetLeaderboard(string type = "global", string category = null, int limit = 50)
    {
        type = string.IsNullOrEmpty(type) ? "global" : type;
        limit = Math.Min(100, limit <= 0 ? 50 : limit);
        var (entries, me) = await BuildAsync(type, category, limit);
        return Ok(new { type, entries, me });
    }

    // GET /api/leaderboards/me  - my rating card
    [HttpGet("/api/leaderboards/me")]
    public async Task<IActionResult> GetMyRating() => Ok(new { rating = await _ratings.GetOrCreateRatingAsync(MeId) });
}
