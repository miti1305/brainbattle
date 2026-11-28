// F1/F3 (Abrar): reading and updating PlayerRating documents (called when a battle finishes).
using BrainBattle.Core;
using BrainBattle.Models;
using MongoDB.Driver;

namespace BrainBattle.Services;

public class RatingService
{
    private readonly Db _db;

    public RatingService(Db db)
    {
        _db = db;
    }

    private IMongoCollection<PlayerRating> Ratings => _db.Collection<PlayerRating>("playerratings");

    public async Task<PlayerRating> GetOrCreateRatingAsync(string userId)
    {
        var rating = await Ratings.Find(r => r.User == userId).FirstOrDefaultAsync();
        if (rating != null) return rating;
        try
        {
            rating = new PlayerRating { User = userId };
            rating.Stamp();
            await Ratings.InsertOneAsync(rating);
            return rating;
        }
        catch (Exception ex) when (ErrorMiddleware.IsDuplicateKey(ex))
        {
            // created at the same moment by another request
            return await Ratings.Find(r => r.User == userId).FirstAsync();
        }
    }

    /// Applies the results of a finished match (players already have Result).
    /// Also writes RatingBefore / RatingAfter on each player of a ranked match.
    /// Returns userId -> rating change (only for ranked matches).
    public async Task<Dictionary<string, int>> ApplyMatchResultsAsync(Match match)
    {
        var ranked = match.Mode == "ranked";
        var ratings = new List<PlayerRating>();
        foreach (var p in match.Players) ratings.Add(await GetOrCreateRatingAsync(p.User));

        var changes = ranked
            ? EloService.CalculateRatingChanges(match.Players.Select((p, i) =>
                new EloService.EloPlayer(p.User, ratings[i].Rating, p.Forfeited ? -1 : p.Score)).ToList())
            : new Dictionary<string, int>();

        var now = DateTime.UtcNow;
        for (var i = 0; i < match.Players.Count; i++)
        {
            var p = match.Players[i];
            var r = ratings[i];
            r.GamesPlayed += 1;
            if (p.Result == "win") r.Wins += 1;
            else if (p.Result == "draw") r.Draws += 1;
            else r.Losses += 1;

            if (ranked)
            {
                var delta = changes.TryGetValue(p.User, out var d) ? d : 0;
                p.RatingBefore = r.Rating;
                r.Rating = Math.Max(100, r.Rating + delta);
                p.RatingAfter = r.Rating;
                r.Tier = EloService.TierFor(r.Rating);
                r.PeakRating = Math.Max(r.PeakRating, r.Rating);
                r.RatedAt = now;
                r.WeeklyPoints += Math.Max(0, p.Score);
                r.WeeklyUpdatedAt = now;
            }
            r.UpdatedAt = now;
            await Ratings.ReplaceOneAsync(x => x.Id == r.Id, r);
        }
        return changes;
    }
}
