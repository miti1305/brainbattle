// CONTROLLER (F14 Mim): friends' feed, sharing results, reactions and privacy settings.
// Page:   GET /feed?scope=friends|public&page=1  -> Views/Feed/Index.cshtml
// Forms:  POST /feed/share (matchId), /feed/{id}/react (emoji), /feed/{id}/delete, /feed/settings
// FeedListener adds items automatically (battle won, badge earned, quiz published, puzzle solved, tournament won).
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
public class FeedController : AppController
{
    private const int PageSize = 20;
    private readonly FeedService _feed;

    public FeedController(FeedService feed)
    {
        _feed = feed;
    }

    private IMongoCollection<Activity> Activities => Db.Collection<Activity>("activities");

    // Friend ids come from F12 (same member).
    private async Task<List<string>> FriendIdsAsync(string userId)
    {
        var links = await Db.Collection<Friendship>("friendships")
            .Find(f => f.Status == "accepted" && (f.Requester == userId || f.Recipient == userId)).ToListAsync();
        return links.Select(f => f.Other(userId)).ToList();
    }

    private async Task<bool> CanSeeAsync(Activity activity, string userId)
    {
        if (activity.User == userId || activity.Visibility == "public") return true;
        return (await FriendIdsAsync(userId)).Contains(activity.User);
    }

    private static FeedItem Shape(Activity a, string me) => new()
    {
        Activity = a,
        ReactionCounts = FeedItem.Emojis.ToDictionary(e => e, e => a.Reactions.Count(r => r.Emoji == e)),
        MyReaction = a.Reactions.FirstOrDefault(r => r.User == me)?.Emoji,
        IsMine = a.User == me,
    };

    // GET /feed
    [HttpGet("/feed")]
    public async Task<IActionResult> Index(string scope = "friends", int page = 1)
    {
        var me = MeId;
        scope = scope == "public" ? "public" : "friends";
        page = Math.Max(1, page);
        BsonDocument filter;
        if (scope == "public")
        {
            filter = new BsonDocument("visibility", "public");
        }
        else
        {
            var ids = (await FriendIdsAsync(me)).Append(me).Select(id => (BsonValue)ObjectId.Parse(id));
            filter = new BsonDocument("user", new BsonDocument("$in", new BsonArray(ids)));
        }
        var items = await Activities.Find(filter).SortByDescending(a => a.CreatedAt).Skip((page - 1) * PageSize).Limit(PageSize + 1).ToListAsync();

        // My last 5 finished battles (F1 Abrar) that I can share.
        var recent = await Db.Collection<Match>("matches")
            .Find(m => m.Players.Any(p => p.User == me) && m.Status == "finished")
            .SortByDescending(m => m.FinishedAt).Limit(5).ToListAsync();

        return Page("Feed/Index", new FeedViewModel
        {
            Scope = scope,
            Page = page,
            HasMore = items.Count > PageSize,
            Items = items.Take(PageSize).Select(a => Shape(a, me)).ToList(),
            Recent = recent.Select(m => new RecentResult
            {
                MatchId = m.Id,
                Result = m.PlayerOf(me)?.Result,
                Score = m.PlayerOf(me)?.Score ?? 0,
                Opponents = m.Players.Where(p => p.User != me).Select(p => p.Username).ToList(),
            }).ToList(),
            Settings = await ProfileSettings.ForUserAsync(Db, me),
        });
    }

    // POST /feed/share  (matchId)  - share a finished battle result card
    [HttpPost("/feed/share")]
    public async Task<IActionResult> ShareResult(string matchId)
    {
        if (!Ids.IsValid(matchId)) throw new HttpError(404, "Finished match not found");
        var match = await Db.Collection<Match>("matches").Find(m => m.Id == matchId).FirstOrDefaultAsync();
        if (match == null || match.Status != "finished") throw new HttpError(404, "Finished match not found");
        var me = match.PlayerOf(MeId);
        if (me == null) throw new HttpError(403, "You did not play this match");

        var category = "Mixed";
        if (match.Category != null)
        {
            var names = await Category.NamesAsync(Db, new[] { match.Category });
            category = names.GetValueOrDefault(match.Category, "Mixed");
        }
        var opponents = string.Join(", ", match.Players.Where(p => p != me).Select(p => p.Username));
        var verb = me.Result == "win" ? "won" : me.Result == "draw" ? "drew" : "played";
        var activity = await _feed.AddActivityAsync(MeId, "shared_result",
            $"{verb} a {match.Mode} battle vs {opponents}: {me.Score} points, {me.CorrectCount}/{match.Questions.Count} correct",
            new Dictionary<string, object> { ["matchId"] = match.Id, ["category"] = category, ["score"] = me.Score, ["result"] = me.Result });
        if (activity == null) throw new HttpError(400, "Your feed is set to private. Change it in feed settings to share.");
        return Done("Result shared");
    }

    // POST /feed/{id}/react  (emoji)  - the same emoji again removes the reaction
    [HttpPost("/feed/{id}/react")]
    public async Task<IActionResult> React(string id, string emoji)
    {
        if (!FeedItem.Emojis.Contains(emoji)) throw new HttpError(400, "Unknown reaction");
        if (!Ids.IsValid(id)) throw new HttpError(404, "Post not found");
        var a = await Activities.Find(x => x.Id == id).FirstOrDefaultAsync();
        if (a == null || !await CanSeeAsync(a, MeId)) throw new HttpError(404, "Post not found");
        var existing = a.Reactions.FirstOrDefault(r => r.User == MeId);
        a.Reactions = a.Reactions.Where(r => r.User != MeId).ToList();
        if (existing == null || existing.Emoji != emoji) a.Reactions.Add(new Reaction { User = MeId, Emoji = emoji });
        a.UpdatedAt = DateTime.UtcNow;
        await Activities.ReplaceOneAsync(x => x.Id == a.Id, a);
        return Back();
    }

    // POST /feed/{id}/delete  (own posts)
    [HttpPost("/feed/{id}/delete")]
    public async Task<IActionResult> Remove(string id)
    {
        var me = MeId;
        if (Ids.IsValid(id)) await Activities.DeleteOneAsync(a => a.Id == id && a.User == me);
        return Done("Post deleted");
    }

    // POST /feed/settings  (feedVisibility = public | friends | private, profilePrivate = true | false)
    [HttpPost("/feed/settings")]
    public async Task<IActionResult> UpdateSettings(string feedVisibility, bool profilePrivate)
    {
        var me = MeId;
        var s = await ProfileSettings.ForUserAsync(Db, me);
        s.Id ??= Ids.NewId();
        var visibilityChanged = feedVisibility is "public" or "friends" or "private";
        if (visibilityChanged) s.FeedVisibility = feedVisibility;
        s.ProfilePrivate = profilePrivate;
        await Db.Collection<ProfileSettings>("profilesettings").ReplaceOneAsync(x => x.User == me, s, new ReplaceOptions { IsUpsert = true });

        // Existing posts follow the new setting (private hides nothing old; it stops new posts).
        if (visibilityChanged && feedVisibility != "private")
        {
            await Activities.UpdateManyAsync(new BsonDocument("user", ObjectId.Parse(me)),
                new BsonDocument("$set", new BsonDocument("visibility", feedVisibility)));
        }
        return Done("Privacy settings saved");
    }
}
