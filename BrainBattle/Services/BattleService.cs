// F1 (Abrar): the real-time battle engine.
// Flow: CreateMatch -> players join (hub "battle:join") -> StartMatch -> AskQuestion -> answers
//       -> RevealQuestion -> ... -> FinishMatch
// Timers live in memory, so restarting the server in the middle of a match leaves that match unfinished.
// Every state change is an atomic MongoDB update, so two timers/answers can never both win a race.
using System.Collections.Concurrent;
using BrainBattle.Core;
using BrainBattle.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BrainBattle.Services;

// Implements IBattleLauncher (Core/Battles.cs) so rooms, matchmaking and tournaments can start battles.
public class BattleService : IConnectionHook, IBattleLauncher
{
    private const int StartDelayMs = 3000;  // countdown before the first question
    private const int RevealMs = 3000;      // how long the correct answer is shown
    private const int GraceMs = 10000;      // reconnect time before a disconnected player forfeits
    private const int JoinTimeoutMs = 60000; // a waiting match is cancelled if players don't join

    private readonly Db _db;
    private readonly QuestionPickerService _picker;
    private readonly RatingService _ratings;
    private readonly RealtimeService _realtime;
    private readonly EventBus _bus;

    private readonly ConcurrentDictionary<string, CancellationTokenSource> _timers = new();      // matchId -> timer
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _graceTimers = new(); // "matchId:userId" -> forfeit timer

    public BattleService(Db db, QuestionPickerService picker, RatingService ratings, RealtimeService realtime, EventBus bus)
    {
        _db = db;
        _picker = picker;
        _ratings = ratings;
        _realtime = realtime;
        _bus = bus;
    }

    private IMongoCollection<Match> Matches => _db.Collection<Match>("matches");
    private static string RoomOf(string matchId) => $"match:{matchId}";

    // ---------- timers ----------
    private void SetTimer(string matchId, Func<Task> action, int ms) => Schedule(_timers, matchId, action, ms);

    private void ClearTimer(string matchId)
    {
        if (_timers.TryRemove(matchId, out var cts)) cts.Cancel();
    }

    private static void Schedule(ConcurrentDictionary<string, CancellationTokenSource> map, string key, Func<Task> action, int ms)
    {
        var cts = new CancellationTokenSource();
        if (map.TryRemove(key, out var old)) old.Cancel();
        map[key] = cts;
        _ = Task.Run(async () =>
        {
            try { await Task.Delay(ms, cts.Token); }
            catch (TaskCanceledException) { return; }
            map.TryRemove(new KeyValuePair<string, CancellationTokenSource>(key, cts));
            try { await action(); }
            catch (Exception ex) { Console.Error.WriteLine($"Battle timer failed: {ex.Message}"); }
        });
    }

    // ---------- what players are allowed to see ----------
    // Never includes the correct answer of the current question.
    public static object PublicState(Match m)
    {
        var q = m.Status == "active" && m.CurrentIndex >= 0 && m.CurrentIndex < m.Questions.Count ? m.Questions[m.CurrentIndex] : null;
        return new
        {
            _id = m.Id,
            m.Mode,
            m.Status,
            m.Category,
            m.Room,
            m.Tournament,
            m.QuestionTime,
            totalQuestions = m.Questions.Count,
            m.CurrentIndex,
            m.QuestionStartedAt,
            question = q == null ? null : QuestionPickerService.HideAnswer(q.Text, q.Type, q.ImageUrl, q.Options),
            players = PublicPlayers(m),
            serverTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        };
    }

    private static List<object> PublicPlayers(Match m) => m.Players.Select(p => (object)new
    {
        p.User,
        p.Username,
        p.Score,
        p.CorrectCount,
        p.Connected,
        p.Forfeited,
        p.Result,
        p.RatingBefore,
        p.RatingAfter,
        answeredCurrent = p.Answers.Any(a => a.QIndex == m.CurrentIndex),
    }).ToList();

    // ---------- create ----------
    public async Task<Match> CreateMatchAsync(CreateMatchOptions o)
    {
        if (o.UserIds == null || o.UserIds.Count < 2) throw new HttpError(400, "A battle needs at least 2 players");
        var picked = await _picker.PickQuestionsAsync(o.CategoryId, string.IsNullOrEmpty(o.Difficulty) ? null : o.Difficulty, o.QuestionCount);
        if (picked.Count == 0) throw new HttpError(400, "No published questions found for these settings");

        var users = await _db.Collection<User>("users").Find(u => o.UserIds.Contains(u.Id)).ToListAsync();
        var players = new List<MatchPlayer>();
        foreach (var id in o.UserIds)
        {
            var u = users.FirstOrDefault(x => x.Id == id);
            var r = await _ratings.GetOrCreateRatingAsync(id);
            players.Add(new MatchPlayer { User = id, Username = u?.Username ?? "Player", RatingBefore = r.Rating });
        }

        var match = new Match
        {
            Mode = o.Mode,
            Category = Ids.IsValid(o.CategoryId) ? o.CategoryId : null,
            Questions = picked.Select(q => new MatchQuestion
            {
                Quiz = q.Quiz, Text = q.Text, Type = q.Type, ImageUrl = q.ImageUrl,
                Options = q.Options, CorrectIndex = q.CorrectIndex, Explanation = q.Explanation,
            }).ToList(),
            QuestionTime = o.QuestionTime,
            Players = players,
            Room = o.RoomId,
            Tournament = o.TournamentId,
            BracketIndex = o.BracketIndex,
        };
        match.Stamp();
        await Matches.InsertOneAsync(match);

        // Cancel if not everyone joins in time.
        var matchId = match.Id;
        SetTimer(matchId, () => CancelIfWaitingAsync(matchId), JoinTimeoutMs);
        return match;
    }

    // IBattleLauncher: other features only need the new match id.
    async Task<string> IBattleLauncher.CreateMatchAsync(CreateMatchOptions options) => (await CreateMatchAsync(options)).Id;

    private async Task CancelIfWaitingAsync(string matchId)
    {
        var match = await Matches.FindAndUpdateAsync(
            new BsonDocument { { "_id", Ids.Oid(matchId) }, { "status", "waiting" } },
            new BsonDocument("$set", new BsonDocument("status", "cancelled")));
        ClearTimer(matchId);
        if (match == null) return;
        await _realtime.ToGroup(RoomOf(matchId), "battle:cancelled", new { reason = "Not all players joined in time" });
        if (match.Room != null)
        {
            await _db.Collection<GameRoom>("gamerooms").UpdateOneAsync(
                new BsonDocument("_id", Ids.Oid(match.Room)),
                new BsonDocument { { "$set", new BsonDocument("status", "open") }, { "$unset", new BsonDocument("match", 1) } });
        }
    }

    // ---------- join ----------
    public async Task JoinMatchAsync(string matchId, string userId, string connectionId)
    {
        var match = await Matches.Find(m => m.Id == matchId).FirstOrDefaultAsync();
        if (match == null) throw new HttpError(404, "Match not found");
        if (!match.Players.Any(p => p.User == userId)) throw new HttpError(403, "You are not a player in this match");

        await _realtime.JoinGroup(connectionId, RoomOf(matchId));
        if (match.Status == "finished" || match.Status == "cancelled")
        {
            await _realtime.ToConnection(connectionId, "battle:state", PublicState(match));
            return;
        }

        // Reconnected in time: cancel the forfeit timer.
        if (_graceTimers.TryRemove($"{matchId}:{userId}", out var grace)) grace.Cancel();

        var updated = await Matches.FindAndUpdateAsync(
            new BsonDocument { { "_id", Ids.Oid(matchId) }, { "players.user", Ids.Oid(userId) } },
            new BsonDocument("$set", new BsonDocument("players.$.connected", true)));
        if (updated == null) return;
        await _realtime.ToGroup(RoomOf(matchId), "battle:state", PublicState(updated));

        if (updated.Status == "waiting" && updated.Players.All(p => p.Connected))
        {
            await _realtime.ToGroup(RoomOf(matchId), "battle:starting", new { inMs = StartDelayMs });
            SetTimer(matchId, () => StartMatchAsync(matchId), StartDelayMs);
        }
    }

    private async Task StartMatchAsync(string matchId)
    {
        var match = await Matches.FindAndUpdateAsync(
            new BsonDocument { { "_id", Ids.Oid(matchId) }, { "status", "waiting" } },
            new BsonDocument("$set", new BsonDocument { { "status", "active" }, { "startedAt", DateTime.UtcNow } }));
        if (match != null) await AskQuestionAsync(matchId, 0);
    }

    private async Task AskQuestionAsync(string matchId, int index)
    {
        var match = await Matches.FindAndUpdateAsync(
            new BsonDocument { { "_id", Ids.Oid(matchId) }, { "status", "active" } },
            new BsonDocument("$set", new BsonDocument { { "currentIndex", index }, { "questionStartedAt", DateTime.UtcNow } }));
        if (match == null) return;
        var q = match.Questions[index];
        await _realtime.ToGroup(RoomOf(matchId), "battle:question", new
        {
            index,
            total = match.Questions.Count,
            question = QuestionPickerService.HideAnswer(q.Text, q.Type, q.ImageUrl, q.Options),
            timeLimit = match.QuestionTime,
            startedAt = match.QuestionStartedAt,
            serverTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        });
        SetTimer(matchId, () => RevealQuestionAsync(matchId, index), match.QuestionTime * 1000 + 500);
    }

    private async Task RevealQuestionAsync(string matchId, int index)
    {
        // Only the first call for this question continues (timer and "everyone answered" can race).
        var match = await Matches.FindAndUpdateAsync(
            new BsonDocument
            {
                { "_id", Ids.Oid(matchId) }, { "status", "active" }, { "currentIndex", index },
                { "revealedIndex", new BsonDocument("$ne", index) },
            },
            new BsonDocument("$set", new BsonDocument("revealedIndex", index)));
        if (match == null) return;
        ClearTimer(matchId);

        var q = match.Questions[index];
        await _realtime.ToGroup(RoomOf(matchId), "battle:reveal", new
        {
            index,
            correctIndex = q.CorrectIndex,
            explanation = q.Explanation,
            players = PublicPlayers(match),
        });

        var isLast = index + 1 >= match.Questions.Count;
        SetTimer(matchId, () => isLast ? FinishMatchAsync(matchId) : AskQuestionAsync(matchId, index + 1), RevealMs);
    }

    // ---------- answer ----------
    public async Task<object> SubmitAnswerAsync(string matchId, string userId, int qIndex, int choice)
    {
        var match = await Matches.Find(m => m.Id == matchId).FirstOrDefaultAsync();
        if (match == null || match.Status != "active") throw new HttpError(400, "Match is not running");
        if (match.CurrentIndex != qIndex || match.RevealedIndex == qIndex) throw new HttpError(400, "This question is closed");

        var player = match.Players.FirstOrDefault(p => p.User == userId);
        if (player == null || player.Forfeited) throw new HttpError(403, "You are not playing in this match");

        var limitMs = match.QuestionTime * 1000;
        var elapsed = (long)(DateTime.UtcNow - match.QuestionStartedAt.GetValueOrDefault(DateTime.UtcNow)).TotalMilliseconds;
        if (elapsed > limitMs + 300) throw new HttpError(400, "Too late, time is up");

        var q = match.Questions[qIndex];
        var isCorrect = choice == q.CorrectIndex;
        // 100 points for a correct answer + up to 50 bonus points for speed.
        var points = isCorrect ? 100 + (int)Math.Round(50 * Math.Max(0, 1 - (double)elapsed / limitMs)) : 0;

        // Atomic update that only works if this player has not answered this question yet.
        var updated = await Matches.FindAndUpdateAsync(
            new BsonDocument
            {
                { "_id", Ids.Oid(matchId) }, { "status", "active" }, { "currentIndex", qIndex },
                { "players", new BsonDocument("$elemMatch", new BsonDocument
                    { { "user", Ids.Oid(userId) }, { "answers.qIndex", new BsonDocument("$ne", qIndex) } }) },
            },
            new BsonDocument
            {
                { "$push", new BsonDocument("players.$.answers", new BsonDocument
                    { { "qIndex", qIndex }, { "choice", choice }, { "isCorrect", isCorrect }, { "timeMs", elapsed }, { "points", points } }) },
                { "$inc", new BsonDocument { { "players.$.score", points }, { "players.$.correctCount", isCorrect ? 1 : 0 } } },
            });
        if (updated == null) throw new HttpError(400, "You already answered this question");

        await _realtime.ToGroup(RoomOf(matchId), "battle:answered", new { userId, index = qIndex });

        var stillPlaying = updated.Players.Where(p => !p.Forfeited);
        if (stillPlaying.All(p => p.Answers.Any(a => a.QIndex == qIndex))) await RevealQuestionAsync(matchId, qIndex);
        return new { ok = true };
    }

    // ---------- finish ----------
    public static void DecideResults(List<MatchPlayer> players)
    {
        var active = players.Where(p => !p.Forfeited).ToList();
        var top = active.Count > 0 ? active.Max(p => p.Score) : 0;
        var topCount = active.Count(p => p.Score == top);
        foreach (var p in players)
        {
            if (p.Forfeited) p.Result = "forfeit";
            else if (p.Score == top) p.Result = topCount > 1 ? "draw" : "win";
            else p.Result = "loss";
        }
    }

    private async Task FinishMatchAsync(string matchId)
    {
        ClearTimer(matchId);
        var match = await Matches.FindAndUpdateAsync(
            new BsonDocument { { "_id", Ids.Oid(matchId) }, { "status", new BsonDocument("$in", new BsonArray { "active", "waiting" }) } },
            new BsonDocument("$set", new BsonDocument { { "status", "finished" }, { "finishedAt", DateTime.UtcNow } }));
        if (match == null) return;

        DecideResults(match.Players);
        await _ratings.ApplyMatchResultsAsync(match); // also writes RatingBefore / RatingAfter for ranked matches
        match.UpdatedAt = DateTime.UtcNow;
        await Matches.ReplaceOneAsync(m => m.Id == matchId, match);

        await _realtime.ToGroup(RoomOf(matchId), "battle:finished", PublicState(match));

        if (match.Room != null)
        {
            var room = await _db.Collection<GameRoom>("gamerooms").FindAndUpdateAsync(
                new BsonDocument("_id", Ids.Oid(match.Room)),
                new BsonDocument
                {
                    { "$set", new BsonDocument { { "status", "open" }, { "expiresAt", DateTime.UtcNow.AddHours(2) } } },
                    { "$unset", new BsonDocument("match", 1) },
                });
            if (room != null) await _realtime.ToGroup($"room:{room.Code}", "lobby:update", await RoomView.BuildAsync(_db, room));
        }

        _bus.Emit(Events.MatchFinished, new EventData
        {
            ["matchId"] = match.Id,
            ["mode"] = match.Mode,
            ["categoryId"] = match.Category,
            ["tournamentId"] = match.Tournament,
            ["bracketIndex"] = match.BracketIndex,
            ["players"] = match.Players.Select(p => new EventData
            {
                ["userId"] = p.User,
                ["username"] = p.Username,
                ["score"] = p.Score,
                ["result"] = p.Result,
                ["correctCount"] = p.CorrectCount,
                ["total"] = match.Questions.Count,
            }).ToList(),
        });
    }

    // ---------- leaving ----------
    public async Task ForfeitAsync(string matchId, string userId)
    {
        var match = await Matches.FindAndUpdateAsync(
            new BsonDocument
            {
                { "_id", Ids.Oid(matchId) },
                { "status", new BsonDocument("$in", new BsonArray { "waiting", "active" }) },
                { "players.user", Ids.Oid(userId) },
            },
            new BsonDocument("$set", new BsonDocument { { "players.$.forfeited", true }, { "players.$.connected", false } }));
        if (match == null) return;
        await _realtime.ToGroup(RoomOf(matchId), "battle:playerLeft", new { userId });

        var remaining = match.Players.Where(p => !p.Forfeited).ToList();
        if (remaining.Count <= 1)
        {
            if (match.Status == "waiting")
                await Matches.UpdateOneAsync(new BsonDocument("_id", Ids.Oid(matchId)), new BsonDocument("$set", new BsonDocument("status", "active")));
            await FinishMatchAsync(matchId);
        }
        else if (match.Status == "active" && match.CurrentIndex >= 0 &&
                 remaining.All(p => p.Answers.Any(a => a.QIndex == match.CurrentIndex)))
        {
            await RevealQuestionAsync(matchId, match.CurrentIndex);
        }
    }

    // Called by GameHub when a connection closes: give the player GraceMs to come back.
    public async Task OnDisconnectedAsync(string userId, string connectionId)
    {
        var uid = Ids.Oid(userId);
        var matches = await Matches.FindAllAsync(new BsonDocument
        {
            { "status", new BsonDocument("$in", new BsonArray { "waiting", "active" }) },
            { "players.user", uid },
        });
        foreach (var match in matches)
        {
            await Matches.UpdateOneAsync(
                new BsonDocument { { "_id", Ids.Oid(match.Id) }, { "players.user", uid } },
                new BsonDocument("$set", new BsonDocument("players.$.connected", false)));
            if (match.Status != "active") continue;

            var matchId = match.Id;
            Schedule(_graceTimers, $"{matchId}:{userId}", async () =>
            {
                var fresh = await Matches.Find(m => m.Id == matchId).FirstOrDefaultAsync();
                var p = fresh?.Players.FirstOrDefault(x => x.User == userId);
                if (p != null && !p.Connected) await ForfeitAsync(matchId, userId);
            }, GraceMs);
        }
    }
}
