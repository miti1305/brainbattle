// CONTROLLER (F10 Farin, admin only): categories and the official question bank.
// Pages:  GET /admin/content?filter=pending|official|featured|all&q=&review=<quizId>  -> Views/AdminContent/QuestionBank.cshtml
//         GET /admin/content/categories                                              -> Views/AdminContent/Categories.cshtml
// Forms:  POST /admin/content/categories, /admin/content/categories/{id}, /admin/content/categories/{id}/delete
//         POST /admin/content/quizzes/{id}/approve | revoke | feature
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

[Authorize(Roles = "admin")]
public class AdminContentController : AppController
{
    private readonly EventBus _bus;

    public AdminContentController(EventBus bus)
    {
        _bus = bus;
    }

    private IMongoCollection<Category> Categories => Db.Collection<Category>("categories");
    private IMongoCollection<Quiz> Quizzes => Db.Collection<Quiz>("quizzes");

    // ---------- categories ----------

    // GET /admin/content/categories
    [HttpGet("/admin/content/categories")]
    public async Task<IActionResult> CategoriesPage()
    {
        var categories = await Category.AllAsync(Db);
        var counts = (await Db.AggregateAsync("quizzes",
                new BsonDocument("$group", new BsonDocument { { "_id", "$category" }, { "count", new BsonDocument("$sum", 1) } })))
            .Where(d => d["_id"].IsObjectId)
            .ToDictionary(d => d["_id"].AsObjectId.ToString(), d => d["count"].ToInt32());
        return Page("AdminContent/Categories", new AdminCategoriesViewModel
        {
            Rows = categories.Select(c => new CategoryRow { Category = c, QuizCount = counts.GetValueOrDefault(c.Id) }).ToList(),
        });
    }

    // POST /admin/content/categories  (name, icon, order)
    [HttpPost("/admin/content/categories")]
    public async Task<IActionResult> CreateCategory(string name, string icon, int order)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name)) throw new HttpError(400, "Name is required");
        if (await Categories.Find(c => c.Name == name).AnyAsync()) throw new HttpError(409, "name already exists");
        var category = new Category { Name = name, Icon = icon ?? "", Order = order };
        category.Stamp();
        await Categories.InsertOneAsync(category);
        return Done($"Category \"{name}\" added");
    }

    // POST /admin/content/categories/{id}  (name, icon, order)
    [HttpPost("/admin/content/categories/{id}")]
    public async Task<IActionResult> UpdateCategory(string id, string name, string icon, int order)
    {
        Ids.Oid(id);
        var category = await Categories.Find(c => c.Id == id).FirstOrDefaultAsync();
        if (category == null) throw new HttpError(404, "Category not found");
        name = (name ?? "").Trim();
        if (name == "") throw new HttpError(400, "Name is required");
        if (await Categories.Find(c => c.Name == name && c.Id != id).AnyAsync()) throw new HttpError(409, "name already exists");
        category.Name = name;
        category.Icon = icon ?? "";
        category.Order = order;
        category.UpdatedAt = DateTime.UtcNow;
        await Categories.ReplaceOneAsync(c => c.Id == id, category);
        return Done("Category saved");
    }

    // POST /admin/content/categories/{id}/delete  - only if no quiz uses it
    [HttpPost("/admin/content/categories/{id}/delete")]
    public async Task<IActionResult> DeleteCategory(string id)
    {
        Ids.Oid(id);
        var used = await Quizzes.CountDocumentsAsync(q => q.Category == id);
        if (used > 0) throw new HttpError(400, $"{used} quiz(zes) use this category. Move them first.");
        await Categories.DeleteOneAsync(c => c.Id == id);
        return Done("Category deleted");
    }

    // ---------- official question bank ----------

    private async Task<List<QuizSummary>> SummariesAsync(List<Quiz> quizzes)
    {
        var cats = await Category.NamesAsync(Db, quizzes.Select(x => x.Category));
        var authorIds = quizzes.Select(x => x.Author).Where(Ids.IsValid).Distinct().ToList();
        var authors = (await Db.Collection<User>("users").Find(u => authorIds.Contains(u.Id)).ToListAsync()).ToDictionary(u => u.Id, u => u.Username);
        return quizzes.Select(q => new QuizSummary
        {
            Id = q.Id, Title = q.Title, Description = q.Description, CategoryName = cats.GetValueOrDefault(q.Category ?? ""),
            Difficulty = q.Difficulty, Status = q.Status, IsOfficial = q.IsOfficial, IsFeatured = q.IsFeatured,
            PlayCount = q.PlayCount, AuthorName = authors.GetValueOrDefault(q.Author ?? ""), QuestionCount = q.Questions.Count,
            UpdatedAt = q.UpdatedAt,
        }).ToList();
    }

    // GET /admin/content
    [HttpGet("/admin/content")]
    public async Task<IActionResult> QuestionBank(string filter = "pending", string q = null, string review = null)
    {
        filter = QuestionBankViewModel.Filters.Any(f => f.Key == filter) ? filter : "pending";
        var f = new BsonDocument("status", "published");
        if (filter == "pending") f["isOfficial"] = false;
        if (filter == "official") f["isOfficial"] = true;
        if (filter == "featured") f["isFeatured"] = true;
        if (!string.IsNullOrEmpty(q)) f["title"] = new BsonRegularExpression(Regex.Escape(q), "i");

        var quizzes = await Quizzes.Find(f).SortByDescending(x => x.UpdatedAt).Limit(100).ToListAsync();
        var model = new QuestionBankViewModel { Filter = filter, Q = q, Quizzes = await SummariesAsync(quizzes) };

        if (Ids.IsValid(review))
        {
            var quiz = await Quizzes.Find(x => x.Id == review).FirstOrDefaultAsync();
            if (quiz == null) throw new HttpError(404, "Quiz not found");
            model.Review = quiz;
            model.ReviewInfo = (await SummariesAsync(new List<Quiz> { quiz }))[0];
            model.Problems = QuizValidation.ValidateQuiz(quiz);
        }
        return Page("AdminContent/QuestionBank", model);
    }

    // POST /admin/content/quizzes/{id}/approve  - add to the official question bank
    [HttpPost("/admin/content/quizzes/{id}/approve")]
    public async Task<IActionResult> Approve(string id)
    {
        Ids.Oid(id);
        var quiz = await Quizzes.Find(x => x.Id == id).FirstOrDefaultAsync();
        if (quiz == null) throw new HttpError(404, "Quiz not found");
        if (quiz.Status != "published") throw new HttpError(400, "Only published quizzes can be approved");
        var problems = QuizValidation.ValidateQuiz(quiz);
        if (problems.Count > 0) throw new HttpError(400, $"This quiz has problems: {string.Join("; ", problems)}");
        quiz.IsOfficial = true;
        quiz.UpdatedAt = DateTime.UtcNow;
        await Quizzes.ReplaceOneAsync(x => x.Id == id, quiz);
        _bus.Emit(Events.QuizApproved, new EventData { ["quizId"] = quiz.Id, ["authorId"] = quiz.Author, ["title"] = quiz.Title });
        return Done($"\"{quiz.Title}\" is now in the official question bank");
    }

    // POST /admin/content/quizzes/{id}/revoke  - remove from the official bank
    [HttpPost("/admin/content/quizzes/{id}/revoke")]
    public async Task<IActionResult> Revoke(string id)
    {
        var quiz = await Quizzes.FindAndUpdateAsync(
            new BsonDocument("_id", Ids.Oid(id)),
            new BsonDocument("$set", new BsonDocument { { "isOfficial", false }, { "updatedAt", DateTime.UtcNow } }));
        if (quiz == null) throw new HttpError(404, "Quiz not found");
        return Done($"\"{quiz.Title}\" was removed from the official bank");
    }

    // POST /admin/content/quizzes/{id}/feature  (featured = true | false)
    [HttpPost("/admin/content/quizzes/{id}/feature")]
    public async Task<IActionResult> Feature(string id, bool featured)
    {
        var quiz = await Quizzes.FindAndUpdateAsync(
            new BsonDocument { { "_id", Ids.Oid(id) }, { "status", "published" } },
            new BsonDocument("$set", new BsonDocument { { "isFeatured", featured }, { "updatedAt", DateTime.UtcNow } }));
        if (quiz == null) throw new HttpError(404, "Published quiz not found");
        return Done(featured ? $"\"{quiz.Title}\" is featured" : $"\"{quiz.Title}\" is no longer featured");
    }
}
