// CONTROLLER (F5 Abrar): Match History & Review.
// Pages:  GET /history?mode=ranked&from=2026-01-01&to=2026-12-31&page=1  -> Views/History/Index.cshtml
//         GET /history/{matchId}  -> Views/History/Review.cshtml (question-by-question review)
// JSON:   GET /api/matches (same filters), GET /api/matches/{id}
using BrainBattle.Core;
using BrainBattle.Models;
using BrainBattle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BrainBattle.Controllers;

[Authorize]
public class MatchHistoryController : AppController
{
    private const int PageSize = 20;

    private IMongoCollection<Match> Matches => Db.Collection<Match>("matches");

    private async Task<HistoryListViewModel> BuildListAsync(string mode, string from, string to, int page)
    {
        var filter = new BsonDocument { { "players.user", Ids.Oid(MeId) }, { "status", "finished" } };
        if (!string.IsNullOrEmpty(mode)) filter["mode"] = mode;
        if (!string.IsNullOrEmpty(from) || !string.IsNullOrEmpty(to))
        {
            var range = new BsonDocument();
            if (!string.IsNullOrEmpty(from) && DateTime.TryParse(from, out var f)) range["$gte"] = f.ToUniversalTime();
            if (!string.IsNullOrEmpty(to) && DateTime.TryParse($"{to}T23:59:59", out var t)) range["$lte"] = t.ToUniversalTime();
            if (range.ElementCount > 0) filter["finishedAt"] = range;
        }
        page = Math.Max(1, page);

        var total = await Matches.CountDocumentsAsync(filter);
        var matches = await Matches.Find(filter).SortByDescending(m => m.FinishedAt).Skip((page - 1) * PageSize).Limit(PageSize).ToListAsync();
        var names = await Category.NamesAsync(Db, matches.Select(m => m.Category));

        return new HistoryListViewModel
        {
            Mode = mode,
            From = from,
            To = to,
            Page = page,
            Pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize)),
            Total = total,
            Items = matches.Select(m =>
            {
                var me = m.PlayerOf(MeId);
                return new HistoryItem
                {
                    Id = m.Id,
                    Mode = m.Mode,
                    Category = m.Category != null && names.TryGetValue(m.Category, out var n) ? n : "Mixed",
                    FinishedAt = m.FinishedAt,
                    Result = me.Result,
                    Score = me.Score,
                    CorrectCount = me.CorrectCount,
                    TotalQuestions = m.Questions.Count,
                    RatingChange = me.RatingAfter.HasValue && me.RatingBefore.HasValue ? me.RatingAfter - me.RatingBefore : null,
                    Opponents = m.Players.Where(p => p.User != MeId).Select(p => p.Username).ToList(),
                };
            }).ToList(),
        };
    }

    private async Task<MatchReviewViewModel> BuildReviewAsync(string id)
    {
        if (!Ids.IsValid(id)) throw new HttpError(404, "Match not found");
        var match = await Matches.Find(m => m.Id == id).FirstOrDefaultAsync();
        if (match == null) throw new HttpError(404, "Match not found");
        var me = match.PlayerOf(MeId);
        if (me == null) throw new HttpError(403, "You did not play in this match");
        if (match.Status != "finished") throw new HttpError(400, "This match is not finished yet");
        var names = await Category.NamesAsync(Db, new[] { match.Category });

        return new MatchReviewViewModel
        {
            Id = match.Id,
            Mode = match.Mode,
            Category = match.Category != null && names.TryGetValue(match.Category, out var n) ? n : "Mixed",
            FinishedAt = match.FinishedAt,
            Players = match.Players.Select(p => new ReviewPlayer { Username = p.Username, Score = p.Score, CorrectCount = p.CorrectCount, Result = p.Result }).ToList(),
            Questions = match.Questions.Select((q, i) =>
            {
                var a = me.Answers.FirstOrDefault(x => x.QIndex == i);
                return new ReviewQuestion
                {
                    Text = q.Text,
                    Options = q.Options,
                    CorrectIndex = q.CorrectIndex,
                    Explanation = q.Explanation,
                    MyChoice = a?.Choice,
                    IsCorrect = a != null && a.IsCorrect,
                    Points = a?.Points ?? 0,
                    TimeMs = a?.TimeMs,
                };
            }).ToList(),
        };
    }

    // GET /history
    [HttpGet("/history")]
    public async Task<IActionResult> Index(string mode, string from, string to, int page = 1) =>
        Page("History/Index", await BuildListAsync(mode, from, to, page));

    // GET /history/{matchId}
    [HttpGet("/history/{matchId}")]
    public async Task<IActionResult> Review(string matchId) => Page("History/Review", await BuildReviewAsync(matchId));

    // GET /api/matches?mode=&from=&to=&page=
    [HttpGet("/api/matches")]
    public async Task<IActionResult> ListMatches(string mode, string from, string to, int page = 1)
    {
        var list = await BuildListAsync(mode, from, to, page);
        return Ok(new { items = list.Items, page = list.Page, pages = list.Pages, total = list.Total });
    }

    // GET /api/matches/{id}
    [HttpGet("/api/matches/{id}")]
    public async Task<IActionResult> GetMatchReview(string id) => Ok(new { match = await BuildReviewAsync(id) });
}
