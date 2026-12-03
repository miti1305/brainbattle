// CONTROLLER (F13 Mim): clans with owner/admin/member roles, clan leaderboard and group challenges.
// Pages:  GET /clans?q=   -> Views/Clans/Index.cshtml (my clan, create, browse)
//         GET /clans/{id} -> Views/Clans/Details.cshtml (members leaderboard, roles, challenges)
// Forms:  POST /clans (create), /clans/{id}/join, /clans/{id}/leave, /clans/{id}/members/{userId}/role,
//         /clans/{id}/members/{userId}/remove, /clans/{id}/transfer, /clans/{id}/challenges,
//         /clans/{id}/challenges/{challengeId}/delete
using System.Text.RegularExpressions;
using BrainBattle.Core;
using BrainBattle.Models;
using BrainBattle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BrainBattle.Controllers;

[Authorize]
public class ClanController : AppController
{
    private IMongoCollection<Clan> Clans => Db.Collection<Clan>("clans");

    private async Task<Clan> LoadAsync(string id)
    {
        if (!Ids.IsValid(id)) throw new HttpError(404, "Clan not found");
        var clan = await Clans.Find(c => c.Id == id).FirstOrDefaultAsync();
        if (clan == null) throw new HttpError(404, "Clan not found");
        return clan;
    }

    private Task SaveAsync(Clan clan)
    {
        clan.UpdatedAt = DateTime.UtcNow;
        return Clans.ReplaceOneAsync(c => c.Id == clan.Id, clan);
    }

    private Task<bool> InAnyClanAsync(string userId) => Clans.Find(c => c.Members.Any(m => m.User == userId)).AnyAsync();

    private static ClanListItem Item(Clan c) =>
        new() { Id = c.Id, Name = c.Name, Description = c.Description, MemberCount = c.Members.Count, MemberCap = c.MemberCap };

    // Members ranked by points from finished matches (F1 Abrar); clan score = sum of member points.
    private async Task<(List<ClanMemberRow> rows, int score)> LeaderboardAsync(Clan clan)
    {
        var ids = new BsonArray(clan.Members.Select(m => ObjectId.Parse(m.User)));
        var points = (await Db.AggregateAsync("matches",
                new BsonDocument("$match", new BsonDocument { { "status", "finished" }, { "players.user", new BsonDocument("$in", ids) } }),
                new BsonDocument("$unwind", "$players"),
                new BsonDocument("$match", new BsonDocument("players.user", new BsonDocument("$in", ids))),
                new BsonDocument("$group", new BsonDocument
                {
                    { "_id", "$players.user" },
                    { "points", new BsonDocument("$sum", "$players.score") },
                    { "wins", new BsonDocument("$sum", new BsonDocument("$cond", new BsonArray
                        { new BsonDocument("$eq", new BsonArray { "$players.result", "win" }), 1, 0 })) },
                })))
            .ToDictionary(d => d["_id"].ToString(), d => (points: d["points"].ToInt32(), wins: d["wins"].ToInt32()));

        var memberIds = clan.Members.Select(m => m.User).ToList();
        var ratings = (await Db.Collection<PlayerRating>("playerratings").Find(r => memberIds.Contains(r.User)).ToListAsync())
            .ToDictionary(r => r.User);

        var rows = clan.Members.Select(m =>
        {
            var p = points.GetValueOrDefault(m.User);
            var r = ratings.GetValueOrDefault(m.User);
            return new ClanMemberRow
            {
                UserId = m.User,
                Username = m.Username,
                Role = m.Role,
                JoinedAt = m.JoinedAt,
                Points = p.points,
                Wins = p.wins,
                Rating = r?.Rating ?? PlayerRating.DefaultRating,
                Tier = r?.Tier ?? "Silver",
            };
        }).OrderByDescending(x => x.Points).ToList();
        return (rows, rows.Sum(x => x.Points));
    }

    // ---------- pages ----------

    // GET /clans
    [HttpGet("/clans")]
    public async Task<IActionResult> Index(string q)
    {
        var me = MeId;
        var filter = new BsonDocument();
        if (!string.IsNullOrEmpty(q)) filter["name"] = new BsonRegularExpression(Regex.Escape(q), "i");
        var clans = await Clans.Find(filter).SortByDescending(c => c.CreatedAt).Limit(50).ToListAsync();
        var mine = await Clans.Find(c => c.Members.Any(m => m.User == me)).FirstOrDefaultAsync();
        return Page("Clans/Index", new ClansIndexViewModel
        {
            Mine = mine == null ? null : Item(mine),
            Q = q,
            Clans = clans.Select(Item).ToList(),
        });
    }

    // GET /clans/{id}
    [HttpGet("/clans/{id}")]
    public async Task<IActionResult> Details(string id)
    {
        var clan = await LoadAsync(id);
        var (rows, score) = await LeaderboardAsync(clan);
        return Page("Clans/Details", new ClanDetailsViewModel { Clan = clan, Leaderboard = rows, Score = score, MyRole = clan.RoleOf(MeId), MeId = MeId });
    }

    // ---------- actions ----------

    // POST /clans  (name, description, memberCap)
    [HttpPost("/clans")]
    public async Task<IActionResult> Create(string name, string description, int memberCap)
    {
        if (await InAnyClanAsync(MeId)) throw new HttpError(400, "Leave your current clan first");
        name = (name ?? "").Trim();
        if (name.Length < 3 || name.Length > 40) throw new HttpError(400, "Clan name must be 3-40 characters");
        description ??= "";
        if (description.Length > 300) throw new HttpError(400, "Description can be at most 300 characters");
        if (await Clans.Find(c => c.Name == name).AnyAsync()) throw new HttpError(409, "name already exists");
        var clan = new Clan
        {
            Name = name,
            Description = description,
            MemberCap = Math.Clamp(memberCap <= 0 ? 20 : memberCap, 2, 50),
            Owner = MeId,
            Members = new List<ClanMember> { new() { User = MeId, Username = CurrentUser.Username, Role = "owner" } },
        };
        clan.Stamp();
        await Clans.InsertOneAsync(clan);
        return Done("Clan created", $"/clans/{clan.Id}");
    }

    // POST /clans/{id}/join
    [HttpPost("/clans/{id}/join")]
    public async Task<IActionResult> Join(string id)
    {
        var clan = await LoadAsync(id);
        if (await InAnyClanAsync(MeId)) throw new HttpError(400, "You are already in a clan");
        if (clan.Members.Count >= clan.MemberCap) throw new HttpError(400, "This clan is full");
        clan.Members.Add(new ClanMember { User = MeId, Username = CurrentUser.Username, Role = "member" });
        await SaveAsync(clan);
        return Done($"Welcome to {clan.Name}!");
    }

    // POST /clans/{id}/leave  - if the owner leaves, ownership moves to the oldest admin, else the oldest member
    [HttpPost("/clans/{id}/leave")]
    public async Task<IActionResult> Leave(string id)
    {
        var clan = await LoadAsync(id);
        var role = clan.RoleOf(MeId);
        if (role == null) throw new HttpError(400, "You are not in this clan");
        clan.Members = clan.Members.Where(m => m.User != MeId).ToList();
        if (clan.Members.Count == 0)
        {
            await Clans.DeleteOneAsync(c => c.Id == clan.Id);
            return Done("You left the clan. It had no other members, so it was deleted.", "/clans");
        }
        if (role == "owner")
        {
            var byAge = clan.Members.OrderBy(m => m.JoinedAt).ToList();
            var next = byAge.FirstOrDefault(m => m.Role == "admin") ?? byAge[0];
            next.Role = "owner";
            clan.Owner = next.User;
        }
        await SaveAsync(clan);
        return Done("You left the clan", "/clans");
    }

    // POST /clans/{id}/members/{userId}/role  (role = admin | member, owner only)
    [HttpPost("/clans/{id}/members/{userId}/role")]
    public async Task<IActionResult> SetRole(string id, string userId, string role)
    {
        var clan = await LoadAsync(id);
        if (clan.RoleOf(MeId) != "owner") throw new HttpError(403, "Only the owner can change roles");
        if (role != "admin" && role != "member") throw new HttpError(400, "Role must be admin or member");
        var member = clan.Members.FirstOrDefault(m => m.User == userId);
        if (member == null || member.Role == "owner") throw new HttpError(400, "Cannot change this member");
        member.Role = role;
        await SaveAsync(clan);
        return Done($"{member.Username} is now {role}");
    }

    // POST /clans/{id}/members/{userId}/remove  - owner removes anyone, admin removes members
    [HttpPost("/clans/{id}/members/{userId}/remove")]
    public async Task<IActionResult> RemoveMember(string id, string userId)
    {
        var clan = await LoadAsync(id);
        var myRole = clan.RoleOf(MeId);
        var target = clan.Members.FirstOrDefault(m => m.User == userId);
        if (target == null) throw new HttpError(404, "Member not found");
        var allowed = (myRole == "owner" && target.Role != "owner") || (myRole == "admin" && target.Role == "member");
        if (!allowed) throw new HttpError(403, "You cannot remove this member");
        clan.Members = clan.Members.Where(m => m.User != userId).ToList();
        await SaveAsync(clan);
        return Done($"{target.Username} was removed");
    }

    // POST /clans/{id}/transfer  (userId, owner only)
    [HttpPost("/clans/{id}/transfer")]
    public async Task<IActionResult> Transfer(string id, string userId)
    {
        var clan = await LoadAsync(id);
        if (clan.RoleOf(MeId) != "owner") throw new HttpError(403, "Only the owner can transfer ownership");
        var target = clan.Members.FirstOrDefault(m => m.User == userId);
        if (target == null || target.User == MeId) throw new HttpError(400, "Choose another member");
        clan.Members.First(m => m.User == MeId).Role = "admin";
        target.Role = "owner";
        clan.Owner = target.User;
        await SaveAsync(clan);
        return Done($"{target.Username} is now the owner");
    }

    private static bool CanManage(Clan clan, string userId) => clan.RoleOf(userId) is "owner" or "admin";

    // POST /clans/{id}/challenges  (title, description, endsAt)  - owner/admin
    [HttpPost("/clans/{id}/challenges")]
    public async Task<IActionResult> AddChallenge(string id, string title, string description, string endsAt)
    {
        var clan = await LoadAsync(id);
        if (!CanManage(clan, MeId)) throw new HttpError(403, "Only owners and admins can post challenges");
        if (string.IsNullOrWhiteSpace(title)) throw new HttpError(400, "Title is required");
        DateTime? ends = DateTime.TryParse(endsAt, out var e) ? e.ToUniversalTime() : null;
        clan.Challenges.Insert(0, new ClanChallenge { Title = title, Description = description, EndsAt = ends, CreatedBy = MeId });
        await SaveAsync(clan);
        return Done("Challenge posted");
    }

    // POST /clans/{id}/challenges/{challengeId}/delete  - owner/admin
    [HttpPost("/clans/{id}/challenges/{challengeId}/delete")]
    public async Task<IActionResult> RemoveChallenge(string id, string challengeId)
    {
        var clan = await LoadAsync(id);
        if (!CanManage(clan, MeId)) throw new HttpError(403, "Not allowed");
        clan.Challenges = clan.Challenges.Where(c => c.Id != challengeId).ToList();
        await SaveAsync(clan);
        return Done("Challenge deleted");
    }
}
