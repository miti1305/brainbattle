// CONTROLLER (F11 Mim): create tournaments, register, generate brackets, play and advance.
// Pages:  GET /tournaments       -> Views/Tournaments/Index.cshtml (list + create)
//         GET /tournaments/{id}  -> Views/Tournaments/Details.cshtml (registration, bracket, play; wwwroot/js/tournaments.js)
// Forms:  POST /tournaments, /tournaments/{id}/register | unregister | start | cancel,
//         /tournaments/{id}/matches/{index}/play | walkover
// Battles are created through IBattleLauncher (F1 Abrar); TournamentListener advances the bracket when they end.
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
public class TournamentController : AppController
{
    private readonly TournamentService _tournaments;
    private readonly RealtimeService _realtime;

    public TournamentController(TournamentService tournaments, RealtimeService realtime)
    {
        _tournaments = tournaments;
        _realtime = realtime;
    }

    private IMongoCollection<Tournament> Tournaments => Db.Collection<Tournament>("tournaments");

    private async Task<Tournament> LoadAsync(string id)
    {
        if (!Ids.IsValid(id)) throw new HttpError(404, "Tournament not found");
        var t = await Tournaments.Find(x => x.Id == id).FirstOrDefaultAsync();
        if (t == null) throw new HttpError(404, "Tournament not found");
        return t;
    }

    // usernames for organizers and champions (like Mongoose populate)
    private async Task<Dictionary<string, string>> UserNamesAsync(IEnumerable<string> ids)
    {
        var list = ids.Where(Ids.IsValid).Distinct().ToList();
        return (await Db.Collection<User>("users").Find(u => list.Contains(u.Id)).ToListAsync()).ToDictionary(u => u.Id, u => u.Username);
    }

    // ---------- pages ----------

    // GET /tournaments?status=registration
    [HttpGet("/tournaments")]
    public async Task<IActionResult> Index(string status)
    {
        var filter = string.IsNullOrEmpty(status)
            ? new BsonDocument("status", new BsonDocument("$ne", "cancelled"))
            : new BsonDocument("status", status);
        var list = await Tournaments.Find(filter).SortByDescending(t => t.CreatedAt).Limit(50).ToListAsync();
        var cats = await Category.NamesAsync(Db, list.Select(t => t.Category));
        var users = await UserNamesAsync(list.SelectMany(t => new[] { t.Organizer, t.Champion }));
        return Page("Tournaments/Index", new TournamentsIndexViewModel
        {
            Categories = await Category.AllAsync(Db),
            Items = list.Select(t => new TournamentListItem
            {
                Tournament = t,
                CategoryName = cats.GetValueOrDefault(t.Category ?? ""),
                OrganizerName = users.GetValueOrDefault(t.Organizer ?? ""),
                ChampionName = users.GetValueOrDefault(t.Champion ?? ""),
            }).ToList(),
        });
    }

    // GET /tournaments/{id}
    [HttpGet("/tournaments/{id}")]
    public async Task<IActionResult> Details(string id)
    {
        var t = await LoadAsync(id);
        var cats = await Category.NamesAsync(Db, new[] { t.Category });
        var users = await UserNamesAsync(new[] { t.Organizer, t.Champion });
        var names = t.Participants.GroupBy(p => p.User).ToDictionary(g => g.Key, g => g.First().Username);
        string Name(string uid) => uid == null ? null : names.GetValueOrDefault(uid, "Player");

        var model = new TournamentDetailsViewModel
        {
            Tournament = t,
            CategoryName = cats.GetValueOrDefault(t.Category ?? ""),
            OrganizerName = users.GetValueOrDefault(t.Organizer ?? ""),
            ChampionName = users.GetValueOrDefault(t.Champion ?? ""),
            MeId = MeId,
            Matches = t.Matches.Select((m, index) => new BracketRow
            {
                Index = index,
                Match = m,
                PlayerAName = Name(m.PlayerA),
                PlayerBName = Name(m.PlayerB),
                Deadline = m.ReadyAt?.AddHours(t.MatchDeadlineHours),
            }).ToList(),
        };
        if (t.Format == "roundrobin" && t.Matches.Count > 0)
        {
            model.Standings = BracketService.RoundRobinStandings(t.Matches, t.Participants.Select(p => p.User))
                .Select(s => new StandingRow { Standing = s, Username = Name(s.UserId) }).ToList();
        }
        return Page("Tournaments/Details", model);
    }

    // ---------- actions ----------

    // POST /tournaments  (name, description, format, category, maxPlayers, regDeadline, matchDeadlineHours)
    [HttpPost("/tournaments")]
    public async Task<IActionResult> Create(string name, string description, string format, string category,
        int maxPlayers, string regDeadline, int matchDeadlineHours)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name)) throw new HttpError(400, "Name is required");
        if (name.Length > 60) throw new HttpError(400, "Name can be at most 60 characters");
        // The form sends the local date/time (same computer as the server); it is stored in UTC.
        if (!DateTime.TryParse(regDeadline, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeLocal, out var deadline)
            || deadline <= DateTime.UtcNow)
            throw new HttpError(400, "Registration deadline must be in the future");

        var t = new Tournament
        {
            Name = name,
            Description = description ?? "",
            Format = format == "roundrobin" ? "roundrobin" : "single",
            Category = Ids.IsValid(category) ? category : null,
            MaxPlayers = Math.Clamp(maxPlayers <= 0 ? 8 : maxPlayers, 2, 32),
            RegDeadline = deadline,
            MatchDeadlineHours = Math.Clamp(matchDeadlineHours <= 0 ? 24 : matchDeadlineHours, 1, 168),
            Organizer = MeId,
        };
        t.Stamp();
        await Tournaments.InsertOneAsync(t);
        return Done("Tournament created", $"/tournaments/{t.Id}");
    }

    // POST /tournaments/{id}/register
    [HttpPost("/tournaments/{id}/register")]
    public async Task<IActionResult> Register(string id)
    {
        var t = await LoadAsync(id);
        if (t.Status != "registration") throw new HttpError(400, "Registration is closed");
        if (DateTime.UtcNow > t.RegDeadline) throw new HttpError(400, "The registration deadline has passed");
        if (t.Participants.Any(p => p.User == MeId)) throw new HttpError(409, "You are already registered");
        if (t.Participants.Count >= t.MaxPlayers) throw new HttpError(400, "Tournament is full");
        t.Participants.Add(new TournamentParticipant { User = MeId, Username = CurrentUser.Username });
        await _tournaments.SaveAsync(t);
        return Done("You are registered");
    }

    // POST /tournaments/{id}/unregister
    [HttpPost("/tournaments/{id}/unregister")]
    public async Task<IActionResult> Unregister(string id)
    {
        var t = await LoadAsync(id);
        if (t.Status != "registration") throw new HttpError(400, "You can only leave before the tournament starts");
        t.Participants = t.Participants.Where(p => p.User != MeId).ToList();
        await _tournaments.SaveAsync(t);
        return Done("You left the tournament");
    }

    // POST /tournaments/{id}/start  (organizer) - closes registration and generates the bracket
    [HttpPost("/tournaments/{id}/start")]
    public async Task<IActionResult> Start(string id)
    {
        var t = await LoadAsync(id);
        if (t.Organizer != MeId) throw new HttpError(403, "Only the organizer can start the tournament");
        if (t.Status != "registration") throw new HttpError(400, "Tournament already started");
        if (t.Participants.Count < 2) throw new HttpError(400, "At least 2 players must register");
        var ids = t.Participants.Select(p => p.User).ToList();
        t.Matches = t.Format == "roundrobin" ? BracketService.GenerateRoundRobin(ids) : BracketService.GenerateSingleElimination(ids);
        t.Status = "ongoing";
        _tournaments.AnnounceReady(t, t.Matches.Select((m, i) => m.Status == "ready" ? i : -1).Where(i => i >= 0).ToList());
        await _tournaments.SaveAsync(t);
        return Done("The bracket is ready. Good luck!");
    }

    private static bool IsRunning(Match m) => m != null && (m.Status == "waiting" || m.Status == "active");

    // POST /tournaments/{id}/matches/{index}/play  - creates (or reopens) the F1 battle for this bracket match
    [HttpPost("/tournaments/{id}/matches/{index:int}/play")]
    public async Task<IActionResult> Play(string id, int index)
    {
        var t = await LoadAsync(id);
        var bm = index >= 0 && index < t.Matches.Count ? t.Matches[index] : null;
        if (bm == null || t.Status != "ongoing") throw new HttpError(404, "Match not available");
        if (bm.PlayerA != MeId && bm.PlayerB != MeId) throw new HttpError(403, "This is not your match");
        if (bm.Status == "done") throw new HttpError(400, "This match is finished");
        if (bm.Status == "pending") throw new HttpError(400, "Wait until your opponent is known");

        var matches = Db.Collection<Match>("matches");
        if (bm.Match != null)
        {
            var existing = await matches.Find(m => m.Id == bm.Match).FirstOrDefaultAsync();
            if (IsRunning(existing)) return Redirect($"/battle/{bm.Match}");
        }

        // F1 Battle (Abrar) starts the match. Before F1 is merged there is no launcher yet.
        var launcher = HttpContext.RequestServices.GetService<IBattleLauncher>();
        if (launcher == null) throw new HttpError(503, "Battles are not available yet (F1 is not merged)");
        var matchId = await launcher.CreateMatchAsync(new CreateMatchOptions
        {
            UserIds = new List<string> { bm.PlayerA, bm.PlayerB },
            Mode = "tournament",
            CategoryId = t.Category,
            QuestionCount = 10,
            QuestionTime = 15,
            TournamentId = t.Id,
            BracketIndex = index,
        });
        bm.Match = matchId;
        bm.Status = "live";
        await _tournaments.SaveAsync(t);

        var opponent = bm.PlayerA == MeId ? bm.PlayerB : bm.PlayerA;
        await _realtime.ToUser(opponent, "tournament:matchStarted", new { tournamentId = t.Id, matchId, from = CurrentUser.Username });
        return Redirect($"/battle/{matchId}");
    }

    // POST /tournaments/{id}/matches/{index}/walkover  (winnerId)
    // Organizer can decide any time. A player can claim the win after the match deadline (no-show).
    [HttpPost("/tournaments/{id}/matches/{index:int}/walkover")]
    public async Task<IActionResult> Walkover(string id, int index, string winnerId)
    {
        var t = await LoadAsync(id);
        var bm = index >= 0 && index < t.Matches.Count ? t.Matches[index] : null;
        if (bm == null || t.Status != "ongoing" || bm.Status == "done" || bm.Status == "pending") throw new HttpError(400, "Match not available");
        var isOrganizer = t.Organizer == MeId;
        var isPlayer = bm.PlayerA == MeId || bm.PlayerB == MeId;
        if (!isOrganizer)
        {
            if (!isPlayer) throw new HttpError(403, "Not allowed");
            var deadline = (bm.ReadyAt ?? t.UpdatedAt).AddHours(t.MatchDeadlineHours);
            if (DateTime.UtcNow < deadline) throw new HttpError(400, $"You can claim a no-show win after {deadline.ToLocalTime():g}");
            if (bm.Match != null)
            {
                var m = await Db.Collection<Match>("matches").Find(x => x.Id == bm.Match).FirstOrDefaultAsync();
                if (IsRunning(m)) throw new HttpError(400, "The match is being played");
            }
            winnerId = MeId;
        }
        await _tournaments.ApplyResultAsync(t, index, new BracketService.ResultInput { WinnerId = winnerId });
        return Done("Result saved");
    }

    // POST /tournaments/{id}/cancel  (organizer)
    [HttpPost("/tournaments/{id}/cancel")]
    public async Task<IActionResult> Cancel(string id)
    {
        var t = await LoadAsync(id);
        if (t.Organizer != MeId) throw new HttpError(403, "Only the organizer can cancel");
        if (t.Status == "finished") throw new HttpError(400, "Tournament already finished");
        t.Status = "cancelled";
        await _tournaments.SaveAsync(t);
        return Done("Tournament cancelled", "/tournaments");
    }
}
