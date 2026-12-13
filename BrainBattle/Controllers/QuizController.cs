// CONTROLLER (F8 Farin): Quiz Authoring & Publishing Workflow - one feature: create, edit, delete,
// validate, draft/publish, CSV import - plus browsing published quizzes.
// Pages:  GET /my-quizzes?tab=mine|browse&q=&category=&difficulty=  -> Views/Quizzes/Index.cshtml
//         GET /my-quizzes/new, GET /my-quizzes/{id}/edit             -> Views/Quizzes/Edit.cshtml (+ wwwroot/js/quiz-editor.js)
//         GET /my-quizzes/view/{id}                                  -> Views/Quizzes/Details.cshtml
// Forms:  POST /my-quizzes/{id}/delete
// JSON (used by the editor script): POST /api/quizzes, PUT /api/quizzes/{id}, POST /api/quizzes/{id}/publish,
//         POST /api/quizzes/{id}/unpublish, POST /api/quizzes/{id}/import-csv, GET /api/quizzes[...]
using System.Text.Json;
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

[Authorize]
public class QuizController : AppController
{
    private readonly EventBus _bus;

    public QuizController(EventBus bus)
    {
        _bus = bus;
    }

    private IMongoCollection<Quiz> Quizzes => Db.Collection<Quiz>("quizzes");

    private bool CanEdit(Quiz quiz) => quiz.Author == MeId || CurrentUser.Role == "admin";

    private async Task<Quiz> LoadQuizAsync(string id)
    {
        if (!Ids.IsValid(id)) throw new HttpError(404, "Quiz not found");
        var quiz = await Quizzes.Find(q => q.Id == id).FirstOrDefaultAsync();
        if (quiz == null) throw new HttpError(404, "Quiz not found");
        return quiz;
    }

    private async Task SaveAsync(Quiz quiz)
    {
        CheckSchema(quiz);
        quiz.UpdatedAt = DateTime.UtcNow;
        await Quizzes.ReplaceOneAsync(q => q.Id == quiz.Id, quiz);
    }

    // Basic rules every saved quiz must follow, even drafts (like the old Mongoose schema).
    private static void CheckSchema(Quiz quiz)
    {
        if (string.IsNullOrWhiteSpace(quiz.Title)) throw new HttpError(400, "Title is required");
        if (!Ids.IsValid(quiz.Category)) throw new HttpError(400, "Choose a category");
        if (!Quiz.Difficulties.Contains(quiz.Difficulty)) throw new HttpError(400, "Difficulty must be easy, medium or hard");
        for (var i = 0; i < quiz.Questions.Count; i++)
        {
            var q = quiz.Questions[i];
            if (string.IsNullOrWhiteSpace(q.Text)) throw new HttpError(400, $"Question {i + 1}: question text is required");
            if (q.Options.Count < 2) throw new HttpError(400, $"Question {i + 1}: needs at least 2 options");
            if (q.CorrectIndex < 0) throw new HttpError(400, $"Question {i + 1}: choose the correct answer");
        }
    }

    // Turns the questions sent by the editor into clean Question objects (null if "questions" was not sent).
    private static List<Question> CleanQuestions(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("questions", out var list) || list.ValueKind != JsonValueKind.Array)
            return null;
        var result = new List<Question>();
        foreach (var q in list.EnumerateArray())
        {
            var type = Arg.Str(q, "type");
            if (!QuizValidation.Types.Contains(type)) type = "mcq";
            var options = new List<string>();
            if (type == "truefalse") options = new List<string> { "True", "False" };
            else if (q.ValueKind == JsonValueKind.Object && q.TryGetProperty("options", out var opts) && opts.ValueKind == JsonValueKind.Array)
                options = opts.EnumerateArray().Select(o => o.ValueKind == JsonValueKind.String ? o.GetString() : o.ToString()).ToList();
            result.Add(new Question
            {
                Text = Arg.Str(q, "text", ""),
                Type = type,
                ImageUrl = Arg.Str(q, "imageUrl", ""),
                Options = options,
                CorrectIndex = Arg.Int(q, "correctIndex", -1),
                Explanation = Arg.Str(q, "explanation", ""),
            });
        }
        return result;
    }

    // Turns quizzes into list rows with category and author names (like Mongoose populate).
    private async Task<List<QuizSummary>> SummariesAsync(List<Quiz> quizzes)
    {
        var cats = await Category.NamesAsync(Db, quizzes.Select(x => x.Category));
        var authorIds = quizzes.Select(x => x.Author).Where(Ids.IsValid).Distinct().ToList();
        var authors = (await Db.Collection<User>("users").Find(u => authorIds.Contains(u.Id)).ToListAsync()).ToDictionary(u => u.Id, u => u.Username);
        return quizzes.Select(q => new QuizSummary
        {
            Id = q.Id,
            Title = q.Title,
            Description = q.Description,
            CategoryName = cats.GetValueOrDefault(q.Category ?? ""),
            Difficulty = q.Difficulty,
            Status = q.Status,
            IsOfficial = q.IsOfficial,
            IsFeatured = q.IsFeatured,
            PlayCount = q.PlayCount,
            AuthorName = authors.GetValueOrDefault(q.Author ?? ""),
            QuestionCount = q.Questions.Count,
            UpdatedAt = q.UpdatedAt,
        }).ToList();
    }

    private Task<List<Quiz>> MyQuizzesAsync()
    {
        var me = MeId;
        return Quizzes.Find(x => x.Author == me).SortByDescending(x => x.UpdatedAt).ToListAsync();
    }

    private Task<List<Quiz>> BrowseAsync(string q, string category, string difficulty, int page)
    {
        var filter = new BsonDocument("status", "published");
        if (!string.IsNullOrEmpty(q)) filter["title"] = new BsonRegularExpression(Regex.Escape(q), "i");
        if (Ids.IsValid(category)) filter["category"] = ObjectId.Parse(category);
        if (Quiz.Difficulties.Contains(difficulty)) filter["difficulty"] = difficulty;
        page = Math.Max(1, page);
        return Quizzes.Find(filter)
            .Sort(Builders<Quiz>.Sort.Descending(x => x.IsFeatured).Descending(x => x.IsOfficial).Descending(x => x.PlayCount))
            .Skip((page - 1) * 20).Limit(20).ToListAsync();
    }

    // ---------- pages ----------

    // GET /my-quizzes
    [HttpGet("/my-quizzes")]
    public async Task<IActionResult> Index(string tab = "mine", string q = null, string category = null, string difficulty = null)
    {
        var model = new QuizListViewModel
        {
            Tab = tab == "browse" ? "browse" : "mine",
            Categories = await Category.AllAsync(Db),
            Q = q,
            Category = category,
            Difficulty = difficulty,
        };
        if (model.Tab == "mine") model.Mine = await SummariesAsync(await MyQuizzesAsync());
        else model.Browse = await SummariesAsync(await BrowseAsync(q, category, difficulty, 1));
        return Page("Quizzes/Index", model);
    }

    // GET /my-quizzes/new
    [HttpGet("/my-quizzes/new")]
    public async Task<IActionResult> New() =>
        Page("Quizzes/Edit", new QuizEditViewModel { Categories = await Category.AllAsync(Db) });

    // GET /my-quizzes/{id}/edit
    [HttpGet("/my-quizzes/{id}/edit")]
    public async Task<IActionResult> Edit(string id)
    {
        var quiz = await LoadQuizAsync(id);
        if (!CanEdit(quiz)) throw new HttpError(403, "Only the author can edit this quiz");
        return Page("Quizzes/Edit", new QuizEditViewModel { Quiz = quiz, Categories = await Category.AllAsync(Db) });
    }

    // GET /my-quizzes/view/{id}  - authors/admins may also see drafts; answers are never shown here
    [HttpGet("/my-quizzes/view/{id}")]
    public async Task<IActionResult> Details(string id)
    {
        var quiz = await LoadQuizAsync(id);
        var editor = CanEdit(quiz);
        if (!editor && quiz.Status != "published") throw new HttpError(404, "Quiz not found");
        var row = (await SummariesAsync(new List<Quiz> { quiz }))[0];
        return Page("Quizzes/Details", new QuizDetailsViewModel
        {
            Quiz = quiz,
            CategoryName = row.CategoryName,
            AuthorName = row.AuthorName,
            CanEdit = editor,
        });
    }

    // POST /my-quizzes/{id}/delete
    [HttpPost("/my-quizzes/{id}/delete")]
    public async Task<IActionResult> Delete(string id)
    {
        var quiz = await LoadQuizAsync(id);
        if (!CanEdit(quiz)) throw new HttpError(403, "Only the author can delete this quiz");
        await Quizzes.DeleteOneAsync(q => q.Id == quiz.Id);
        return Done("Quiz deleted", "/my-quizzes");
    }

    // ---------- JSON for the editor script ----------

    // GET /api/quizzes?q=&category=&difficulty=&page=  - browse published quizzes
    [HttpGet("/api/quizzes")]
    public async Task<IActionResult> Browse(string q, string category, string difficulty, int page = 1) =>
        Ok(new { quizzes = await SummariesAsync(await BrowseAsync(q, category, difficulty, page)), page = Math.Max(1, page) });

    // GET /api/quizzes/mine
    [HttpGet("/api/quizzes/mine")]
    public async Task<IActionResult> Mine() => Ok(new { quizzes = await SummariesAsync(await MyQuizzesAsync()) });

    // GET /api/quizzes/{id}  - authors/admins get answers; others only see published quizzes without answers
    [HttpGet("/api/quizzes/{id}")]
    public async Task<IActionResult> Get(string id)
    {
        var quiz = await LoadQuizAsync(id);
        var editor = CanEdit(quiz);
        if (!editor && quiz.Status != "published") throw new HttpError(404, "Quiz not found");
        object questions = editor
            ? (object)quiz.Questions
            : quiz.Questions.Select(x => QuestionPickerService.HideAnswer(x.Text, x.Type, x.ImageUrl, x.Options)).ToList();
        return Ok(new
        {
            quiz = new
            {
                _id = quiz.Id, quiz.Title, quiz.Description, quiz.Category, quiz.Difficulty, quiz.Status,
                quiz.IsOfficial, quiz.IsFeatured, quiz.Author, questions, quiz.PlayCount, quiz.CreatedAt, quiz.UpdatedAt,
            },
            canEdit = editor,
        });
    }

    // POST /api/quizzes  - new quiz starts as a draft
    [HttpPost("/api/quizzes")]
    public async Task<IActionResult> Create([FromBody] JsonElement body)
    {
        var title = Arg.Str(body, "title");
        var category = Arg.Str(body, "category");
        if (string.IsNullOrWhiteSpace(title)) throw new HttpError(400, "Title is required");
        if (!Ids.IsValid(category)) throw new HttpError(400, "Choose a category");
        var quiz = new Quiz
        {
            Title = title.Trim(),
            Description = Arg.Str(body, "description", ""),
            Category = category,
            Difficulty = Arg.Str(body, "difficulty", "medium"),
            Author = MeId,
            Status = "draft",
            Questions = CleanQuestions(body) ?? new List<Question>(),
        };
        CheckSchema(quiz);
        quiz.Stamp();
        await Quizzes.InsertOneAsync(quiz);
        return StatusCode(201, new { quiz });
    }

    // PUT /api/quizzes/{id}
    [HttpPut("/api/quizzes/{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] JsonElement body)
    {
        var quiz = await LoadQuizAsync(id);
        if (!CanEdit(quiz)) throw new HttpError(403, "Only the author can edit this quiz");
        bool Has(string name) => body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out _);
        if (Has("title")) quiz.Title = Arg.Str(body, "title", "").Trim();
        if (Has("description")) quiz.Description = Arg.Str(body, "description", "");
        if (Has("difficulty")) quiz.Difficulty = Arg.Str(body, "difficulty", "medium");
        if (Has("category")) quiz.Category = Arg.Str(body, "category");
        var questions = CleanQuestions(body);
        if (questions != null) quiz.Questions = questions;

        if (quiz.Status == "published")
        {
            var errors = QuizValidation.ValidateQuiz(quiz);
            if (errors.Count > 0)
                return BadRequest(new { message = "A published quiz must stay valid. Fix these problems or unpublish first.", errors });
        }
        await SaveAsync(quiz);
        return Ok(new { quiz });
    }

    // DELETE /api/quizzes/{id}
    [HttpDelete("/api/quizzes/{id}")]
    public async Task<IActionResult> Remove(string id)
    {
        var quiz = await LoadQuizAsync(id);
        if (!CanEdit(quiz)) throw new HttpError(403, "Only the author can delete this quiz");
        await Quizzes.DeleteOneAsync(q => q.Id == quiz.Id);
        return Ok(new { ok = true });
    }

    // POST /api/quizzes/{id}/publish  - incomplete quizzes cannot be published
    [HttpPost("/api/quizzes/{id}/publish")]
    public async Task<IActionResult> Publish(string id)
    {
        var quiz = await LoadQuizAsync(id);
        if (!CanEdit(quiz)) throw new HttpError(403, "Only the author can publish this quiz");
        var errors = QuizValidation.ValidateQuiz(quiz);
        if (errors.Count > 0) return BadRequest(new { message = "This quiz cannot be published yet", errors });
        var wasDraft = quiz.Status != "published";
        quiz.Status = "published";
        await SaveAsync(quiz);
        if (wasDraft)
            _bus.Emit(Events.QuizPublished, new EventData { ["quizId"] = quiz.Id, ["authorId"] = quiz.Author, ["title"] = quiz.Title });
        return Ok(new { quiz });
    }

    // POST /api/quizzes/{id}/unpublish
    [HttpPost("/api/quizzes/{id}/unpublish")]
    public async Task<IActionResult> Unpublish(string id)
    {
        var quiz = await LoadQuizAsync(id);
        if (!CanEdit(quiz)) throw new HttpError(403, "Only the author can unpublish this quiz");
        quiz.Status = "draft";
        quiz.IsOfficial = false;
        quiz.IsFeatured = false;
        await SaveAsync(quiz);
        return Ok(new { quiz });
    }

    public class CsvBody
    {
        public string Csv { get; set; }
        public string Mode { get; set; } // append | replace
    }

    // POST /api/quizzes/{id}/import-csv  { csv, mode }  - all rows valid or nothing is imported
    [HttpPost("/api/quizzes/{id}/import-csv")]
    public async Task<IActionResult> ImportCsv(string id, [FromBody] CsvBody body)
    {
        var quiz = await LoadQuizAsync(id);
        if (!CanEdit(quiz)) throw new HttpError(403, "Only the author can import questions");
        if (string.IsNullOrEmpty(body?.Csv)) throw new HttpError(400, "CSV text is missing");
        var (questions, errors) = QuizValidation.QuestionsFromCsv(body.Csv);
        if (errors.Count > 0)
            return BadRequest(new { message = $"{errors.Count} row(s) have problems. Nothing was imported.", errors });
        quiz.Questions = body.Mode == "replace" ? questions : quiz.Questions.Concat(questions).ToList();
        await SaveAsync(quiz);
        return Ok(new { quiz, imported = questions.Count });
    }
}
