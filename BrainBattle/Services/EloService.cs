// F1/F3 (Abrar): Elo rating maths used when a ranked battle ends. Pure functions (no database), unit tested.
using BrainBattle.Models;

namespace BrainBattle.Services;

public static class EloService
{
    public const int K = 32;
    public const int DefaultRating = PlayerRating.DefaultRating;

    // Tier names live on the PlayerRating model (shared with other features).
    public static string TierFor(int rating) => PlayerRating.TierFor(rating);

    // Probability that a player rated `a` beats a player rated `b`.
    public static double ExpectedScore(double a, double b) => 1 / (1 + Math.Pow(10, (b - a) / 400));

    public record EloPlayer(string Id, int Rating, int MatchScore);

    /// Rating change for every player. Works for 2-4 players by comparing each pair
    /// (higher match score = win of that pair) and averaging. Returns id -> rounded change.
    public static Dictionary<string, int> CalculateRatingChanges(IList<EloPlayer> players)
    {
        var changes = new Dictionary<string, int>();
        var n = players.Count;
        foreach (var p in players)
        {
            if (n < 2)
            {
                changes[p.Id] = 0;
                continue;
            }
            double sum = 0;
            foreach (var q in players)
            {
                if (ReferenceEquals(q, p)) continue;
                var actual = 0.5;
                if (p.MatchScore > q.MatchScore) actual = 1;
                else if (p.MatchScore < q.MatchScore) actual = 0;
                sum += K * (actual - ExpectedScore(p.Rating, q.Rating));
            }
            changes[p.Id] = (int)Math.Floor(sum / (n - 1) + 0.5); // same rounding as JavaScript Math.round
        }
        return changes;
    }
}
