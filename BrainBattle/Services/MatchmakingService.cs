// F2 (Abrar): skill-based matchmaking. The allowed rating gap grows the longer a player waits.
using BrainBattle.Core;
using BrainBattle.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BrainBattle.Services;

public class MatchmakingService
{
    public const int BaseRange = 100;      // rating difference allowed immediately
    public const int DefaultStep = 50;     // extra difference allowed every StepSeconds
    public const int StepSeconds = 10;
    public const int MaxRange = 600;
    public const int TimeoutSeconds = 120; // leave the queue automatically after 2 minutes

    private readonly Db _db;
    private readonly BattleService _battles;
    private readonly RealtimeService _realtime;
    private readonly SemaphoreSlim _running = new(1, 1);

    public MatchmakingService(Db db, BattleService battles, RealtimeService realtime)
    {
        _db = db;
        _battles = battles;
        _realtime = realtime;
    }

    private IMongoCollection<MatchQueueEntry> Queue => _db.Collection<MatchQueueEntry>("matchqueueentries");

    public static int AllowedRange(DateTime joinedAt, DateTime now, int step = DefaultStep)
    {
        var waited = Math.Max(0, (now - joinedAt).TotalSeconds);
        return Math.Min(MaxRange, BaseRange + step * (int)Math.Floor(waited / StepSeconds));
    }

    private static bool SameCategory(MatchQueueEntry a, MatchQueueEntry b) =>
        string.IsNullOrEmpty(a.Category) || string.IsNullOrEmpty(b.Category) || a.Category == b.Category;

    /// Pure pairing logic (unit tested). Oldest players are matched first.
    public static List<(MatchQueueEntry A, MatchQueueEntry B)> FindPairs(IEnumerable<MatchQueueEntry> entries, DateTime now, int step = DefaultStep)
    {
        var sorted = entries.OrderBy(e => e.JoinedAt).ToList();
        var used = new HashSet<int>();
        var pairs = new List<(MatchQueueEntry, MatchQueueEntry)>();
        for (var i = 0; i < sorted.Count; i++)
        {
            if (used.Contains(i)) continue;
            var a = sorted[i];
            var best = -1;
            var bestDiff = int.MaxValue;
            for (var j = i + 1; j < sorted.Count; j++)
            {
                var b = sorted[j];
                if (used.Contains(j) || !SameCategory(a, b)) continue;
                var diff = Math.Abs(a.Rating - b.Rating);
                if (diff <= AllowedRange(a.JoinedAt, now, step) && diff <= AllowedRange(b.JoinedAt, now, step) && diff < bestDiff)
                {
                    best = j;
                    bestDiff = diff;
                }
            }
            if (best >= 0)
            {
                used.Add(i);
                used.Add(best);
                pairs.Add((a, sorted[best]));
            }
        }
        return pairs;
    }

    // Admins can change the step in F16 settings (Moontaha). Read straight from the collection,
    // so it falls back to the default before F16 is merged.
    public async Task<int> CurrentStepAsync()
    {
        var s = await _db.Raw("systemsettings").Find(new BsonDocument()).FirstOrDefaultAsync();
        if (s != null && s.TryGetValue("matchmakingRangeStep", out var v) && v.IsNumeric && v.ToInt32() > 0) return v.ToInt32();
        return DefaultStep;
    }

    public async Task RunMatchmakingAsync()
    {
        if (!await _running.WaitAsync(0)) return; // already running
        try
        {
            var now = DateTime.UtcNow;

            var expired = await Queue.Find(e => e.JoinedAt < now.AddSeconds(-TimeoutSeconds)).ToListAsync();
            foreach (var e in expired)
            {
                await Queue.DeleteOneAsync(x => x.Id == e.Id);
                await _realtime.ToUser(e.User, "matchmaking:timeout", new { message = "No opponent found. Try again." });
            }

            var entries = await Queue.Find(_ => true).ToListAsync();
            var pairs = FindPairs(entries, now, await CurrentStepAsync());
            foreach (var (a, b) in pairs)
            {
                var ids = new List<string> { a.Id, b.Id };
                var removed = await Queue.DeleteManyAsync(x => ids.Contains(x.Id));
                if (removed.DeletedCount != 2) continue; // someone left the queue meanwhile
                try
                {
                    var match = await _battles.CreateMatchAsync(new CreateMatchOptions
                    {
                        UserIds = new List<string> { a.User, b.User },
                        Mode = "ranked",
                        CategoryId = a.Category ?? b.Category,
                        QuestionCount = 10,
                        QuestionTime = 15,
                    });
                    foreach (var e in new[] { a, b })
                        await _realtime.ToUser(e.User, "matchmaking:found", new { matchId = match.Id });
                }
                catch (Exception ex)
                {
                    foreach (var e in new[] { a, b })
                        await _realtime.ToUser(e.User, "matchmaking:error", new { message = ex.Message });
                }
            }
        }
        finally
        {
            _running.Release();
        }
    }
}
