// F15 (Mim): builds performance statistics from finished matches (F1, Abrar).
using BrainBattle.Core;
using BrainBattle.Models;
using MongoDB.Driver;

namespace BrainBattle.Services;

public class StatsTotals
{
    public int Played { get; set; }
    public int Wins { get; set; }
    public int Losses { get; set; }
    public int Draws { get; set; }
    public int Forfeits { get; set; }
    public int Answered { get; set; }
    public int Correct { get; set; }
    public int WinRate { get; set; }
    public int Accuracy { get; set; }
}

public class CategoryStat
{
    public string Category { get; set; }
    public int Answered { get; set; }
    public int Correct { get; set; }
    public int Matches { get; set; }
    public int Accuracy { get; set; }
}

public class PlayerStats
{
    public StatsTotals Totals { get; set; }
    public List<CategoryStat> Categories { get; set; }
    public CategoryStat Strongest { get; set; }
    public CategoryStat Weakest { get; set; }
    public List<object> RatingHistory { get; set; }
    public List<object> Recent { get; set; }
    public object Rating { get; set; }
}

public class AnalyticsService
{
    private readonly Db _db;

    public AnalyticsService(Db db)
    {
        _db = db;
    }

    private static int Percent(int part, int whole) => whole == 0 ? 0 : (int)Math.Floor(part * 100.0 / whole + 0.5);

    /// Pure part (unit tested): turns match documents into statistics for one user.
    /// categoryNames maps category id -> name (matches without a known category count as "Mixed").
    public static PlayerStats BuildStats(IEnumerable<Match> matches, string userId, IDictionary<string, string> categoryNames)
    {
        MatchPlayer Me(Match m) => m.Players.FirstOrDefault(p => p.User == userId);
        var totals = new StatsTotals();
        var byCategory = new Dictionary<string, CategoryStat>();
        var order = new List<CategoryStat>();
        var ratingHistory = new List<object>();
        var ordered = matches.OrderBy(m => m.FinishedAt ?? DateTime.MinValue).ToList();

        foreach (var m in ordered)
        {
            var p = Me(m);
            if (p == null) continue;
            totals.Played++;
            if (p.Result == "win") totals.Wins++;
            else if (p.Result == "draw") totals.Draws++;
            else if (p.Result == "forfeit") totals.Forfeits++;
            else totals.Losses++;

            var answered = p.Answers.Count;
            var correct = p.Answers.Count(a => a.IsCorrect);
            totals.Answered += answered;
            totals.Correct += correct;

            var catName = m.Category != null && categoryNames.TryGetValue(m.Category, out var n) ? n : "Mixed";
            if (!byCategory.TryGetValue(catName, out var c))
            {
                c = new CategoryStat { Category = catName };
                byCategory[catName] = c;
                order.Add(c);
            }
            c.Answered += answered;
            c.Correct += correct;
            c.Matches++;

            if (m.Mode == "ranked" && p.RatingAfter.HasValue) ratingHistory.Add(new { date = m.FinishedAt, rating = p.RatingAfter });
        }

        foreach (var c in order) c.Accuracy = Percent(c.Correct, c.Answered);
        var categories = order.OrderByDescending(c => c.Accuracy).ToList();
        var withData = categories.Where(c => c.Answered >= 3).ToList();
        totals.WinRate = Percent(totals.Wins, totals.Played);
        totals.Accuracy = Percent(totals.Correct, totals.Answered);

        return new PlayerStats
        {
            Totals = totals,
            Categories = categories,
            Strongest = withData.FirstOrDefault(),
            Weakest = withData.Count > 1 ? withData[^1] : null,
            RatingHistory = ratingHistory,
            Recent = ordered.Where(m => Me(m) != null).TakeLast(10)
                .Select(m => (object)new { date = m.FinishedAt, score = Me(m).Score, result = Me(m).Result, mode = m.Mode }).ToList(),
        };
    }

    public async Task<PlayerStats> StatsForAsync(string userId)
    {
        var matches = await _db.Collection<Match>("matches")
            .Find(m => m.Players.Any(p => p.User == userId) && m.Status == "finished").ToListAsync();
        var catIds = matches.Select(m => m.Category).Where(Ids.IsValid).Distinct().ToList();
        var names = (await _db.Collection<Category>("categories").Find(c => catIds.Contains(c.Id)).ToListAsync())
            .ToDictionary(c => c.Id, c => c.Name);
        var stats = BuildStats(matches, userId, names);
        var rating = await _db.Collection<PlayerRating>("playerratings").Find(r => r.User == userId).FirstOrDefaultAsync();
        stats.Rating = rating == null ? null : new { rating = rating.Rating, tier = rating.Tier, peak = rating.PeakRating };
        return stats;
    }
}
