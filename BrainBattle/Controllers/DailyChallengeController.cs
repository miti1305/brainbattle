// CONTROLLER (F7 Farin): Daily Challenge - same puzzle for everyone, one attempt per day, daily ranking and streak.
// Page:  GET /daily  -> Views/Daily/Index.cshtml (the board itself is wwwroot/js/puzzle-board.js from F6)
// JSON:  GET /api/daily, POST /api/daily/start (creates or resumes my only attempt), GET /api/daily/leaderboard?date=
// DailyResetJob prepares the new puzzle every midnight.
using BrainBattle.Core;
using BrainBattle.Models;
using BrainBattle.Services;
using BrainBattle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace BrainBattle.Controllers;

[Authorize]
public class DailyChallengeController : AppController
{
    private readonly DailyChallengeService _daily;
    private readonly PuzzleService _puzzles;

    public DailyChallengeController(DailyChallengeService daily, PuzzleService puzzles)
    {
        _daily = daily;
        _puzzles = puzzles;
    }

    private IMongoCollection<PuzzleAttempt> Attempts => Db.Collection<PuzzleAttempt>("puzzleattempts");

    // The streak breaks after a missed day.
    private async Task<(int current, int best)> StreakOfAsync(string userId)
    {
        var s = await Db.Collection<DailyStreak>("dailystreaks").Find(x => x.User == userId).FirstOrDefaultAsync();
        if (s == null) return (0, 0);
        var today = PuzzleService.LocalDate();
        var alive = s.LastDate == today || s.LastDate == PuzzleService.AddDays(today, -1);
        return (alive ? s.Current : 0, s.Best);
    }

    private async Task<List<DailyRankingEntry>> RankingAsync(string date)
    {
        var rows = await Attempts.Find(a => a.IsDaily && a.DailyDate == date && a.Solved)
            .SortByDescending(a => a.Score).ThenBy(a => a.SolvedAt).Limit(50).ToListAsync();
        var ids = rows.Select(a => a.User).Distinct().ToList();
        var names = (await Db.Collection<User>("users").Find(u => ids.Contains(u.Id)).ToListAsync()).ToDictionary(u => u.Id, u => u.Username);
        return rows.Select((a, i) => new DailyRankingEntry
        {
            Rank = i + 1,
            Username = names.GetValueOrDefault(a.User, "Player"),
            Score = a.Score,
            HintsUsed = a.HintsUsed,
            Seconds = (int)Math.Round(((a.SolvedAt ?? a.StartedAt) - a.StartedAt).TotalSeconds),
            IsMe = a.User == MeId,
        }).ToList();
    }

    private async Task<DailyViewModel> BuildAsync()
    {
        var me = MeId;
        var daily = await _daily.GetOrCreateDailyAsync();
        var (current, best) = await StreakOfAsync(me);
        return new DailyViewModel
        {
            Date = daily.Date,
            Type = daily.Type,
            Difficulty = daily.Difficulty,
            Attempt = await Attempts.Find(a => a.User == me && a.IsDaily && a.DailyDate == daily.Date).FirstOrDefaultAsync(),
            SolvedCount = await Attempts.CountDocumentsAsync(a => a.IsDaily && a.DailyDate == daily.Date && a.Solved),
            StreakCurrent = current,
            StreakBest = best,
            Ranking = await RankingAsync(daily.Date),
        };
    }

    // GET /daily
    [HttpGet("/daily")]
    public async Task<IActionResult> Index() => Page("Daily/Index", await BuildAsync());

    // GET /api/daily
    [HttpGet("/api/daily")]
    public async Task<IActionResult> Today()
    {
        var d = await BuildAsync();
        var a = d.Attempt;
        return Ok(new
        {
            date = d.Date,
            type = d.Type,
            difficulty = d.Difficulty,
            attempt = a == null ? null : new { _id = a.Id, a.Solved, a.GaveUp, a.Score, a.HintsUsed, a.StartedAt, a.SolvedAt },
            solvedCount = d.SolvedCount,
            streak = new { current = d.StreakCurrent, best = d.StreakBest },
        });
    }

    // POST /api/daily/start  - creates your only attempt for today, or resumes it
    [HttpPost("/api/daily/start")]
    public async Task<IActionResult> Start()
    {
        var me = MeId;
        var daily = await _daily.GetOrCreateDailyAsync();
        var attempt = await Attempts.Find(a => a.User == me && a.IsDaily && a.DailyDate == daily.Date).FirstOrDefaultAsync();
        if (attempt != null && (attempt.Solved || attempt.GaveUp))
            return BadRequest(new { message = "You already played today's challenge. Come back tomorrow!", attemptId = attempt.Id });

        var puzzle = await Db.Collection<Puzzle>("puzzles").Find(p => p.Id == daily.Puzzle).FirstOrDefaultAsync();
        if (puzzle == null) throw new HttpError(404, "Today's puzzle was not found");
        if (attempt == null)
        {
            try
            {
                attempt = await _puzzles.CreateAttemptAsync(me, puzzle, isDaily: true, dailyDate: daily.Date);
            }
            catch (Exception ex) when (ErrorMiddleware.IsDuplicateKey(ex))
            {
                attempt = await Attempts.Find(a => a.User == me && a.IsDaily && a.DailyDate == daily.Date).FirstAsync();
            }
        }
        return Ok(new { attempt = PuzzleService.View(attempt, puzzle) });
    }

    // GET /api/daily/leaderboard?date=YYYY-MM-DD
    [HttpGet("/api/daily/leaderboard")]
    public async Task<IActionResult> Leaderboard(string date)
    {
        date = string.IsNullOrEmpty(date) ? PuzzleService.LocalDate() : date;
        return Ok(new { date, entries = await RankingAsync(date) });
    }
}
