// F11 (Mim): saves bracket results and sends notifications.
using BrainBattle.Core;
using BrainBattle.Models;
using MongoDB.Driver;

namespace BrainBattle.Services;

public class TournamentService
{
    private readonly Db _db;
    private readonly EventBus _bus;

    public TournamentService(Db db, EventBus bus)
    {
        _db = db;
        _bus = bus;
    }

    private IMongoCollection<Tournament> Tournaments => _db.Collection<Tournament>("tournaments");

    public Task SaveAsync(Tournament t)
    {
        t.UpdatedAt = DateTime.UtcNow;
        return Tournaments.ReplaceOneAsync(x => x.Id == t.Id, t);
    }

    public void AnnounceReady(Tournament t, IEnumerable<int> indexes)
    {
        var now = DateTime.UtcNow;
        foreach (var i in indexes)
        {
            var m = t.Matches[i];
            m.ReadyAt = now;
            _bus.Emit(Events.TournamentMatchReady, new EventData
            {
                ["tournamentId"] = t.Id,
                ["tournamentName"] = t.Name,
                ["bracketIndex"] = i,
                ["userIds"] = new List<string> { m.PlayerA, m.PlayerB },
            });
        }
    }

    /// Applies a result to a tournament and saves it.
    public async Task<Tournament> ApplyResultAsync(Tournament t, int index, BracketService.ResultInput result)
    {
        (List<int> newlyReady, string championId) outcome;
        try
        {
            outcome = BracketService.RecordResult(t.Format, t.Matches, index, result, t.Participants.Select(p => p.User));
        }
        catch (ArgumentException ex)
        {
            throw new HttpError(400, ex.Message);
        }
        AnnounceReady(t, outcome.newlyReady);
        if (outcome.championId != null)
        {
            t.Champion = outcome.championId;
            t.Status = "finished";
        }
        await SaveAsync(t);
        if (outcome.championId != null)
            _bus.Emit(Events.TournamentFinished, new EventData { ["tournamentId"] = t.Id, ["name"] = t.Name, ["championId"] = outcome.championId });
        return t;
    }

    /// Called by the listener when an F1 battle that belongs to a tournament finishes.
    public async Task HandleMatchFinishedAsync(EventData data)
    {
        var tournamentId = data.Str("tournamentId");
        var bracketIndex = data.IntOrNull("bracketIndex");
        if (tournamentId == null || bracketIndex == null) return;
        var t = await Tournaments.Find(x => x.Id == tournamentId).FirstOrDefaultAsync();
        if (t == null || t.Status != "ongoing") return;
        var index = bracketIndex.Value;
        var bm = index >= 0 && index < t.Matches.Count ? t.Matches[index] : null;
        if (bm == null || bm.Match != data.Str("matchId") || bm.Status == "done") return;

        var players = data.List("players");
        var a = players.FirstOrDefault(p => p.Str("userId") == bm.PlayerA);
        var b = players.FirstOrDefault(p => p.Str("userId") == bm.PlayerB);
        var winner = players.FirstOrDefault(p => p.Str("result") == "win");
        var draw = winner == null;

        if (draw && t.Format == "single")
        {
            // Knockout matches need a winner: open the match for a replay.
            bm.Status = "ready";
            bm.Match = null;
            AnnounceReady(t, new[] { index });
            await SaveAsync(t);
            return;
        }

        await ApplyResultAsync(t, index, new BracketService.ResultInput
        {
            WinnerId = winner?.Str("userId"),
            IsDraw = draw,
            ScoreA = a?.Int("score"),
            ScoreB = b?.Int("score"),
        });
    }
}
