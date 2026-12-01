// CONTROLLER (F6 Farin): Interactive Puzzle Engine (sudoku, crossword, word search).
// Pages:  GET /puzzles?difficulty=easy|medium|hard  -> Views/Puzzles/Index.cshtml (start a puzzle, my recent puzzles)
//         GET /puzzles/{attemptId}                  -> Views/Puzzles/Play.cshtml  (board: wwwroot/js/puzzle-board.js)
// Forms:  POST /puzzles/new  (type, difficulty)
// JSON (used by the board script, also for the F7 Daily Challenge):
//         GET /api/puzzles, POST /api/puzzles, GET /api/puzzles/attempts/{id}, PUT .../state,
//         POST .../move, POST .../hint, POST .../check, POST .../give-up
using System.Text.Json;
using BrainBattle.Core;
using BrainBattle.Models;
using BrainBattle.Services;
using BrainBattle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace BrainBattle.Controllers;

[Authorize]
public class PuzzleController : AppController
{
    private readonly PuzzleService _puzzles;

    public PuzzleController(PuzzleService puzzles)
    {
        _puzzles = puzzles;
    }

    private Task<List<PuzzleAttempt>> MyAttemptsAsync()
    {
        var me = MeId;
        return Db.Collection<PuzzleAttempt>("puzzleattempts")
            .Find(a => a.User == me && !a.IsDaily).SortByDescending(a => a.UpdatedAt).Limit(20).ToListAsync();
    }

    private async Task<PuzzleAttempt> StartAsync(string type, string difficulty)
    {
        difficulty = string.IsNullOrEmpty(difficulty) ? "medium" : difficulty;
        if (!Puzzle.Types.Contains(type)) throw new HttpError(400, $"Type must be one of {string.Join(", ", Puzzle.Types)}");
        if (!Quiz.Difficulties.Contains(difficulty)) throw new HttpError(400, "Difficulty must be easy, medium or hard");
        var puzzle = await _puzzles.CreatePuzzleAsync(type, difficulty);
        return await _puzzles.CreateAttemptAsync(MeId, puzzle);
    }

    // ---------- pages ----------

    // GET /puzzles
    [HttpGet("/puzzles")]
    public async Task<IActionResult> Index(string difficulty = "medium") =>
        Page("Puzzles/Index", new PuzzleIndexViewModel
        {
            Difficulty = Quiz.Difficulties.Contains(difficulty) ? difficulty : "medium",
            Attempts = await MyAttemptsAsync(),
        });

    // POST /puzzles/new  - generate a new puzzle and open it
    [HttpPost("/puzzles/new")]
    public async Task<IActionResult> New(string type, string difficulty)
    {
        var attempt = await StartAsync(type, difficulty);
        return Redirect($"/puzzles/{attempt.Id}");
    }

    // GET /puzzles/{attemptId}
    [HttpGet("/puzzles/{attemptId}")]
    public async Task<IActionResult> Play(string attemptId)
    {
        var (attempt, puzzle) = await _puzzles.LoadOwnedAsync(attemptId, MeId);
        return Page("Puzzles/Play", new PuzzlePlayViewModel
        {
            Attempt = PuzzleService.View(attempt, puzzle, attempt.GaveUp ? puzzle.Solution : null),
            IsDaily = attempt.IsDaily,
        });
    }

    // ---------- JSON for the board script ----------

    // GET /api/puzzles  - my recent (non-daily) attempts
    [HttpGet("/api/puzzles")]
    public async Task<IActionResult> ListMine()
    {
        var attempts = await MyAttemptsAsync();
        return Ok(new
        {
            attempts = attempts.Select(a => new
            {
                _id = a.Id, a.Type, a.Difficulty, a.Solved, a.GaveUp, a.Score, a.HintsUsed, a.StartedAt, a.SolvedAt, a.UpdatedAt,
            }),
        });
    }

    public class StartBody
    {
        public string Type { get; set; }
        public string Difficulty { get; set; }
    }

    // POST /api/puzzles  { type, difficulty }  - generate a new puzzle and start it
    [HttpPost("/api/puzzles")]
    public async Task<IActionResult> StartNew([FromBody] StartBody body)
    {
        var attempt = await StartAsync(body?.Type, body?.Difficulty);
        var (_, puzzle) = await _puzzles.LoadOwnedAsync(attempt.Id, MeId);
        return StatusCode(201, new { attempt = PuzzleService.View(attempt, puzzle) });
    }

    // GET /api/puzzles/attempts/{id}
    [HttpGet("/api/puzzles/attempts/{id}")]
    public async Task<IActionResult> GetAttempt(string id)
    {
        var (attempt, puzzle) = await _puzzles.LoadOwnedAsync(id, MeId);
        return Ok(new { attempt = PuzzleService.View(attempt, puzzle, attempt.GaveUp ? puzzle.Solution : null) });
    }

    public class StateBody
    {
        public JsonElement State { get; set; }
    }

    // PUT /api/puzzles/attempts/{id}/state  { state }  - autosave
    [HttpPut("/api/puzzles/attempts/{id}/state")]
    public async Task<IActionResult> SaveState(string id, [FromBody] StateBody body) =>
        Ok(new { attempt = await _puzzles.SaveStateAsync(id, MeId, body?.State ?? default) });

    // POST /api/puzzles/attempts/{id}/move  - sudoku/crossword { row, col, value }, word search { cells: [[r,c],...] }
    [HttpPost("/api/puzzles/attempts/{id}/move")]
    public async Task<IActionResult> Move(string id, [FromBody] JsonElement body) =>
        Ok(await _puzzles.ApplyMoveAsync(id, MeId, body));

    // POST /api/puzzles/attempts/{id}/hint
    [HttpPost("/api/puzzles/attempts/{id}/hint")]
    public async Task<IActionResult> Hint(string id) => Ok(await _puzzles.UseHintAsync(id, MeId));

    // POST /api/puzzles/attempts/{id}/check
    [HttpPost("/api/puzzles/attempts/{id}/check")]
    public async Task<IActionResult> Check(string id) => Ok(await _puzzles.CheckSolutionAsync(id, MeId));

    // POST /api/puzzles/attempts/{id}/give-up
    [HttpPost("/api/puzzles/attempts/{id}/give-up")]
    public async Task<IActionResult> GiveUp(string id) => Ok(await _puzzles.GiveUpAsync(id, MeId));
}
