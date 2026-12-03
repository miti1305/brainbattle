// CONTROLLER (F12 Mim): friend requests, friends list with online status, blocking, suggestions, challenges.
// Page:   GET /friends?tab=friends|requests|add|blocked&q=<search>  -> Views/Friends/Index.cshtml (+ wwwroot/js/friends.js)
// Forms:  POST /friends/requests (username), /friends/requests/{id}/accept|decline, /friends/{userId}/remove,
//         /friends/block (userId), /friends/unblock (userId), /friends/challenge (userId)
// JSON:   GET /api/friends (online status refresh)
using System.Text.RegularExpressions;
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
public class FriendController : AppController
{
    private readonly PresenceService _presence;
    private readonly EventBus _bus;
    private readonly RealtimeService _realtime;

    public FriendController(PresenceService presence, EventBus bus, RealtimeService realtime)
    {
        _presence = presence;
        _bus = bus;
        _realtime = realtime;
    }

    private IMongoCollection<Friendship> Links => Db.Collection<Friendship>("friendships");
    private IMongoCollection<User> Users => Db.Collection<User>("users");

    private Task<List<Friendship>> AcceptedLinksAsync(string userId) =>
        Links.Find(f => f.Status == "accepted" && (f.Requester == userId || f.Recipient == userId)).ToListAsync();

    private async Task<Dictionary<string, User>> UsersByIdAsync(IEnumerable<string> ids)
    {
        var list = ids.Where(Ids.IsValid).Distinct().ToList();
        return (await Users.Find(u => list.Contains(u.Id)).ToListAsync()).ToDictionary(u => u.Id);
    }

    // ---------- reading ----------

    private async Task<List<FriendRow>> FriendsAsync()
    {
        var me = MeId;
        var links = await AcceptedLinksAsync(me);
        var users = await UsersByIdAsync(links.Select(f => f.Other(me)));
        return links
            .Where(f => users.ContainsKey(f.Other(me)))
            .Select(f =>
            {
                var u = users[f.Other(me)];
                return new FriendRow { UserId = u.Id, Username = u.Username, Online = _presence.IsOnline(u.Id), Since = f.UpdatedAt };
            })
            .OrderByDescending(f => f.Online).ThenBy(f => f.Username, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task LoadRequestsAsync(FriendsViewModel model)
    {
        var me = MeId;
        var incoming = await Links.Find(f => f.Recipient == me && f.Status == "pending").ToListAsync();
        var outgoing = await Links.Find(f => f.Requester == me && f.Status == "pending").ToListAsync();
        var users = await UsersByIdAsync(incoming.Select(f => f.Requester).Concat(outgoing.Select(f => f.Recipient)));
        string Name(string id) => users.TryGetValue(id, out var u) ? u.Username : "Player";
        model.Incoming = incoming.Select(f => new FriendRequestRow { Id = f.Id, UserId = f.Requester, Username = Name(f.Requester), CreatedAt = f.CreatedAt }).ToList();
        model.Outgoing = outgoing.Select(f => new FriendRequestRow { Id = f.Id, UserId = f.Recipient, Username = Name(f.Recipient), CreatedAt = f.CreatedAt }).ToList();
    }

    private async Task<List<UserSuggestion>> BlockedAsync()
    {
        var me = MeId;
        var links = await Links.Find(f => f.Status == "blocked" && f.BlockedBy == me).ToListAsync();
        var users = await UsersByIdAsync(links.Select(f => f.Recipient));
        return links.Where(f => users.ContainsKey(f.Recipient))
            .Select(f => new UserSuggestion { UserId = f.Recipient, Username = users[f.Recipient].Username }).ToList();
    }

    private async Task<List<UserSuggestion>> SearchAsync(string q)
    {
        q = (q ?? "").Trim();
        if (q.Length < 2) return new List<UserSuggestion>();
        var filter = new BsonDocument
        {
            { "username", new BsonRegularExpression(Regex.Escape(q), "i") },
            { "_id", new BsonDocument("$ne", ObjectId.Parse(MeId)) },
        };
        var users = await Users.Find(filter).Limit(10).ToListAsync();
        return users.Select(u => new UserSuggestion { UserId = u.Id, Username = u.Username }).ToList();
    }

    // Friends of friends first, then other recent players.
    private async Task<List<UserSuggestion>> SuggestionsAsync()
    {
        var me = MeId;
        var myLinks = await Links.Find(f => f.Requester == me || f.Recipient == me).ToListAsync();
        var exclude = new HashSet<string> { me };
        foreach (var f in myLinks) exclude.Add(f.Other(me));
        var friends = myLinks.Where(f => f.Status == "accepted").Select(f => f.Other(me)).ToList();

        var counts = new Dictionary<string, int>();
        if (friends.Count > 0)
        {
            var theirLinks = await Links.Find(f => f.Status == "accepted" && (friends.Contains(f.Requester) || friends.Contains(f.Recipient))).ToListAsync();
            foreach (var f in theirLinks)
                foreach (var id in new[] { f.Requester, f.Recipient })
                    if (!exclude.Contains(id)) counts[id] = counts.GetValueOrDefault(id) + 1;
        }

        var ids = counts.OrderByDescending(kv => kv.Value).Select(kv => kv.Key).Take(10).ToList();
        if (ids.Count < 10)
        {
            var skip = exclude.Concat(ids).ToList();
            var recent = await Users.Find(u => !skip.Contains(u.Id)).SortByDescending(u => u.CreatedAt).Limit(10 - ids.Count).ToListAsync();
            ids.AddRange(recent.Select(u => u.Id));
        }
        var users = await UsersByIdAsync(ids);
        return ids.Where(users.ContainsKey)
            .Select(id => new UserSuggestion { UserId = id, Username = users[id].Username, MutualFriends = counts.GetValueOrDefault(id) }).ToList();
    }

    // GET /friends
    [HttpGet("/friends")]
    public async Task<IActionResult> Index(string tab = "friends", string q = null)
    {
        var model = new FriendsViewModel { Tab = FriendsViewModel.Tabs.Contains(tab) ? tab : "friends", Query = q };
        await LoadRequestsAsync(model); // the incoming count is shown on the tab
        if (model.Tab == "friends") model.Friends = await FriendsAsync();
        if (model.Tab == "blocked") model.Blocked = await BlockedAsync();
        if (model.Tab == "add")
        {
            model.Results = await SearchAsync(q);
            model.Suggestions = await SuggestionsAsync();
        }
        return Page("Friends/Index", model);
    }

    // GET /api/friends  - used by the page to refresh online status
    [HttpGet("/api/friends")]
    public async Task<IActionResult> ListFriends() => Ok(new { friends = await FriendsAsync() });

    // ---------- actions ----------

    // POST /friends/requests  (username)
    [HttpPost("/friends/requests")]
    public async Task<IActionResult> SendRequest(string username)
    {
        var me = MeId;
        username = (username ?? "").Trim();
        var target = await Users.Find(u => u.Username == username).FirstOrDefaultAsync();
        if (target == null) throw new HttpError(404, "No user with that username");
        if (target.Id == me) throw new HttpError(400, "You cannot add yourself");
        var pairKey = Friendship.KeyFor(me, target.Id);
        var existing = await Links.Find(f => f.PairKey == pairKey).FirstOrDefaultAsync();
        if (existing != null)
        {
            if (existing.Status == "blocked") throw new HttpError(403, "You cannot send a request to this user");
            if (existing.Status == "accepted") throw new HttpError(409, "You are already friends");
            throw new HttpError(409, "A friend request already exists between you");
        }
        var request = new Friendship { Requester = me, Recipient = target.Id, PairKey = pairKey };
        request.Stamp();
        await Links.InsertOneAsync(request);
        _bus.Emit(Events.FriendRequestSent, new EventData { ["fromId"] = me, ["fromUsername"] = CurrentUser.Username, ["toId"] = target.Id });
        return Done("Request sent");
    }

    private async Task<Friendship> MyRequestAsync(string id, bool recipientOnly)
    {
        Ids.Oid(id);
        var f = await Links.Find(x => x.Id == id).FirstOrDefaultAsync();
        if (f == null || f.Status != "pending") throw new HttpError(404, "Request not found");
        if (recipientOnly && f.Recipient != MeId) throw new HttpError(403, "Not your request");
        if (!recipientOnly && f.Recipient != MeId && f.Requester != MeId) throw new HttpError(403, "Not your request");
        return f;
    }

    // POST /friends/requests/{id}/accept
    [HttpPost("/friends/requests/{id}/accept")]
    public async Task<IActionResult> AcceptRequest(string id)
    {
        var f = await MyRequestAsync(id, recipientOnly: true);
        f.Status = "accepted";
        f.UpdatedAt = DateTime.UtcNow;
        await Links.ReplaceOneAsync(x => x.Id == f.Id, f);
        _bus.Emit(Events.FriendRequestAccepted, new EventData { ["fromId"] = MeId, ["fromUsername"] = CurrentUser.Username, ["toId"] = f.Requester });
        var other = await Users.Find(u => u.Id == f.Requester).FirstOrDefaultAsync();
        return Done($"You and {other?.Username ?? "this player"} are now friends");
    }

    // POST /friends/requests/{id}/decline  (recipient declines or requester cancels)
    [HttpPost("/friends/requests/{id}/decline")]
    public async Task<IActionResult> DeclineRequest(string id)
    {
        var f = await MyRequestAsync(id, recipientOnly: false);
        await Links.DeleteOneAsync(x => x.Id == f.Id);
        return Back();
    }

    // POST /friends/{userId}/remove  (unfriend)
    [HttpPost("/friends/{userId}/remove")]
    public async Task<IActionResult> RemoveFriend(string userId)
    {
        var key = Friendship.KeyFor(MeId, userId);
        await Links.DeleteOneAsync(f => f.PairKey == key && f.Status == "accepted");
        return Done("Friend removed");
    }

    // POST /friends/block  (userId)
    [HttpPost("/friends/block")]
    public async Task<IActionResult> Block(string userId)
    {
        var me = MeId;
        if (!Ids.IsValid(userId) || userId == me) throw new HttpError(400, "Invalid user");
        var pairKey = Friendship.KeyFor(me, userId);
        var existing = await Links.Find(f => f.PairKey == pairKey).FirstOrDefaultAsync();
        var link = existing ?? new Friendship();
        link.Requester = me;
        link.Recipient = userId;
        link.Status = "blocked";
        link.BlockedBy = me;
        link.PairKey = pairKey;
        link.Stamp();
        await Links.ReplaceOneAsync(f => f.PairKey == pairKey, link, new ReplaceOptions { IsUpsert = true });
        return Done("User blocked");
    }

    // POST /friends/unblock  (userId)
    [HttpPost("/friends/unblock")]
    public async Task<IActionResult> Unblock(string userId)
    {
        var me = MeId;
        var key = Friendship.KeyFor(me, userId ?? "");
        await Links.DeleteOneAsync(f => f.PairKey == key && f.Status == "blocked" && f.BlockedBy == me);
        return Done("Unblocked");
    }

    // POST /friends/challenge  (userId)  - opens a 2-player private room (F4 Abrar) and invites the friend
    [HttpPost("/friends/challenge")]
    public async Task<IActionResult> Challenge(string userId)
    {
        var me = MeId;
        var friendIds = (await AcceptedLinksAsync(me)).Select(f => f.Other(me)).ToList();
        if (userId == null || !friendIds.Contains(userId)) throw new HttpError(403, "You can only challenge friends");

        var room = new GameRoom
        {
            Code = await GameRoom.UniqueCodeAsync(Db),
            Host = me,
            MaxPlayers = 2,
            Players = new List<RoomPlayer> { new() { User = me, Username = CurrentUser.Username } },
        };
        room.Stamp();
        await Db.Collection<GameRoom>("gamerooms").InsertOneAsync(room);

        _bus.Emit(Events.FriendChallenge, new EventData { ["fromId"] = me, ["fromUsername"] = CurrentUser.Username, ["toId"] = userId, ["roomCode"] = room.Code });
        await _realtime.ToUser(userId, "friend:challenge", new { from = CurrentUser.Username, roomCode = room.Code });
        return Redirect($"/rooms/{room.Code}");
    }
}
