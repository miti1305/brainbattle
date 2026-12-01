// CONTROLLER (F9 Farin): rule-based quiz recommendations (no machine learning).
// Rules: 1) quizzes in my weakest categories (from my battle answers), 2) trending (most played
// recently), 3) featured by admins, 4) newest. Quizzes I wrote or already played are skipped when possible.
// Page:  GET /recommended -> Views/Recommendations/Index.cshtml      JSON: GET /api/recommendations
using BrainBattle.Core;
using BrainBattle.Models;
using BrainBattle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BrainBattle.Controllers;

[Authorize]
public class RecommendationController : AppController
{
    private IMongoCollection<Quiz> Quizzes => Db.Collection<Quiz>("quizzes");

    /// Pure helper (unit tested): accuracy per category from my match answers, weakest first.
    public static List<CategoryAccuracy> CategoryAccuracyOf(IEnumerable<Match> matches, string userId)
    {
        var map = new Dictionary<string, (int Answered, int Correct)>();
        foreach (var m in matches)
        {
            if (string.IsNullOrEmpty(m.Category)) continue;
            var me = m.Players.FirstOrDefault(p => p.User == userId);
            if (me == null) continue;
            var c = map.GetValueOrDefault(m.Category);
            map[m.Category] = (c.Answered + me.Answers.Count, c.Correct + me.Answers.Count(a => a.IsCorrect));
        }
        return map.Where(kv => kv.Value.Answered > 0)
            .Select(kv => new CategoryAccuracy(kv.Key, kv.Value.Answered, kv.Value.Correct,
                (int)Math.Floor(kv.Value.Correct * 100.0 / kv.Value.Answered + 0.5)))
            .OrderBy(c => c.Accuracy)
            .ToList();
    }

    private async Task<List<QuizSummary>> CardsAsync(List<Quiz> quizzes)
    {
        var cats = await Category.NamesAsync(Db, quizzes.Select(q => q.Category));
        return quizzes.Select(q => new QuizSummary
        {
            Id = q.Id, Title = q.Title, Description = q.Description, CategoryName = cats.GetValueOrDefault(q.Category ?? ""),
            Difficulty = q.Difficulty, Status = q.Status, IsOfficial = q.IsOfficial, IsFeatured = q.IsFeatured,
            PlayCount = q.PlayCount, QuestionCount = q.Questions.Count, UpdatedAt = q.UpdatedAt,
        }).ToList();
    }

    private Task<List<Quiz>> FindAsync(BsonDocument filter, SortDefinition<Quiz> sort, int limit = 6) =>
        Quizzes.Find(filter).Sort(sort).Limit(limit).ToListAsync();

    private async Task<RecommendationViewModel> BuildAsync()
    {
        var me = MeId;
        var matches = await Db.Collection<Match>("matches")
            .Find(m => m.Players.Any(p => p.User == me) && m.Status == "finished")
            .SortByDescending(m => m.FinishedAt).Limit(100).ToListAsync();

        var played = matches.SelectMany(m => m.Questions.Select(q => q.Quiz)).Where(Ids.IsValid).Distinct()
            .Select(id => (BsonValue)ObjectId.Parse(id)).ToList();
        var weak = CategoryAccuracyOf(matches, me).Where(c => c.Accuracy < 80).Take(2).ToList();

        BsonDocument Base() => new() { { "status", "published" }, { "author", new BsonDocument("$ne", ObjectId.Parse(me)) } };
        BsonDocument NotPlayed(BsonDocument f)
        {
            f["_id"] = new BsonDocument("$nin", new BsonArray(played));
            return f;
        }

        var names = await Category.NamesAsync(Db, weak.Select(w => w.CategoryId));
        string NameOf(string id) => names.GetValueOrDefault(id, "Unknown");

        var byPopularity = Builders<Quiz>.Sort.Descending(q => q.IsOfficial).Descending(q => q.PlayCount);
        var sections = new List<RecommendationSection>();
        foreach (var w in weak)
        {
            var inCategory = Base();
            inCategory["category"] = ObjectId.Parse(w.CategoryId);
            var quizzes = await FindAsync(NotPlayed(inCategory.DeepClone().AsBsonDocument), byPopularity);
            if (quizzes.Count == 0) quizzes = await FindAsync(inCategory, byPopularity);
            if (quizzes.Count > 0)
            {
                sections.Add(new RecommendationSection
                {
                    Key = $"weak-{w.CategoryId}",
                    Title = $"Improve your {NameOf(w.CategoryId)}",
                    Reason = $"Your accuracy here is {w.Accuracy}%",
                    Quizzes = await CardsAsync(quizzes),
                });
            }
        }

        var trendingFilter = Base();
        trendingFilter["updatedAt"] = new BsonDocument("$gte", DateTime.UtcNow.AddDays(-14));
        trendingFilter["playCount"] = new BsonDocument("$gt", 0);
        var trending = await FindAsync(trendingFilter, Builders<Quiz>.Sort.Descending(q => q.PlayCount));

        var featuredFilter = Base();
        featuredFilter["isFeatured"] = true;
        var featured = await FindAsync(featuredFilter, Builders<Quiz>.Sort.Descending(q => q.UpdatedAt));

        var newest = await FindAsync(NotPlayed(Base()), Builders<Quiz>.Sort.Descending(q => q.CreatedAt));

        if (trending.Count > 0) sections.Add(new RecommendationSection { Key = "trending", Title = "Trending now", Reason = "Most played in the last 2 weeks", Quizzes = await CardsAsync(trending) });
        if (featured.Count > 0) sections.Add(new RecommendationSection { Key = "featured", Title = "Featured", Reason = "Picked by admins", Quizzes = await CardsAsync(featured) });
        if (newest.Count > 0) sections.Add(new RecommendationSection { Key = "new", Title = "New for you", Reason = "Recently published quizzes you haven't played", Quizzes = await CardsAsync(newest) });

        return new RecommendationViewModel
        {
            HasHistory = matches.Count > 0,
            WeakCategories = weak.Select(w => new WeakCategory { CategoryId = w.CategoryId, Name = NameOf(w.CategoryId), Accuracy = w.Accuracy }).ToList(),
            Sections = sections,
        };
    }

    // GET /recommended
    [HttpGet("/recommended")]
    public async Task<IActionResult> Index() => Page("Recommendations/Index", await BuildAsync());

    // GET /api/recommendations
    [HttpGet("/api/recommendations")]
    public async Task<IActionResult> GetRecommendations() => Ok(await BuildAsync());
}
