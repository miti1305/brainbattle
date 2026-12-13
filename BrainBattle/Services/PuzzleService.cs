// F6/F7 (Farin): puzzle attempts (create, move, hint, check) shared by Puzzles and Daily Challenge.
using System.Text.Json;
using System.Text.RegularExpressions;
using BrainBattle.Core;
using BrainBattle.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BrainBattle.Services;

public class PuzzleService
{
    private readonly Db _db;
    private readonly EventBus _bus;

    public PuzzleService(Db db, EventBus bus)
    {
        _db = db;
        _bus = bus;
    }

    private IMongoCollection<Puzzle> Puzzles => _db.Collection<Puzzle>("puzzles");
    private IMongoCollection<PuzzleAttempt> Attempts => _db.Collection<PuzzleAttempt>("puzzleattempts");

    // ---------- dates ----------
    // Local calendar date "YYYY-MM-DD".
    public static string LocalDate(DateTime? d = null) => (d ?? DateTime.Now).ToString("yyyy-MM-dd");

    public static string AddDays(string date, int days) =>
        DateTime.ParseExact(date, "yyyy-MM-dd", null).AddDays(days).ToString("yyyy-MM-dd");

    // ---------- BSON <-> grids ----------
    public static int[][] IntGrid(BsonValue v) =>
        v.AsBsonArray.Select(row => row.AsBsonArray.Select(x => x.IsNumeric ? x.ToInt32() : 0).ToArray()).ToArray();

    public static string[][] TextGrid(BsonValue v) =>
        v.AsBsonArray.Select(row => row.AsBsonArray.Select(x => x.IsBsonNull ? null : x.ToString()).ToArray()).ToArray();

    public static List<string> Strings(BsonValue v) => v.AsBsonArray.Select(x => x.ToString()).ToList();

    public static List<Placement> Placements(BsonDocument solution) =>
        solution["placements"].AsBsonArray.Select(p => new Placement
        {
            Word = p["word"].AsString,
            Cells = p["cells"].AsBsonArray.Select(c => new[] { c[0].ToInt32(), c[1].ToInt32() }).ToList(),
        }).ToList();

    private static BsonArray ToBson(int[][] grid) => new(grid.Select(row => new BsonArray(row)));

    private static BsonArray ToBson(string[][] grid) =>
        new(grid.Select(row => new BsonArray(row.Select(v => v == null ? (BsonValue)BsonNull.Value : new BsonString(v)))));

    // ---------- create / load ----------
    public async Task<Puzzle> CreatePuzzleAsync(string type, string difficulty, bool isDaily = false)
    {
        var g = PuzzleGenerator.GeneratePuzzle(type, difficulty);
        var puzzle = new Puzzle
        {
            Type = type,
            Difficulty = difficulty,
            Data = g.Data,
            Solution = g.Solution,
            InitialState = g.InitialState,
            MaxHints = PuzzleGenerator.Difficulty[difficulty].MaxHints,
            IsDaily = isDaily,
        };
        puzzle.Stamp();
        await Puzzles.InsertOneAsync(puzzle);
        return puzzle;
    }

    public async Task<PuzzleAttempt> CreateAttemptAsync(string userId, Puzzle puzzle, bool isDaily = false, string dailyDate = null)
    {
        var attempt = new PuzzleAttempt
        {
            User = userId,
            Puzzle = puzzle.Id,
            Type = puzzle.Type,
            Difficulty = puzzle.Difficulty,
            State = puzzle.InitialState.DeepClone().AsBsonDocument,
            IsDaily = isDaily,
            DailyDate = dailyDate,
        };
        attempt.Stamp();
        await Attempts.InsertOneAsync(attempt);
        return attempt;
    }

    public async Task<(PuzzleAttempt Attempt, Puzzle Puzzle)> LoadOwnedAsync(string attemptId, string userId)
    {
        if (!Ids.IsValid(attemptId)) throw new HttpError(404, "Puzzle not found");
        var attempt = await Attempts.Find(a => a.Id == attemptId).FirstOrDefaultAsync();
        if (attempt == null || attempt.User != userId) throw new HttpError(404, "Puzzle not found");
        var puzzle = await Puzzles.Find(p => p.Id == attempt.Puzzle).FirstOrDefaultAsync();
        if (puzzle == null) throw new HttpError(404, "Puzzle not found");
        return (attempt, puzzle);
    }

    private async Task SaveAttemptAsync(PuzzleAttempt attempt)
    {
        attempt.UpdatedAt = DateTime.UtcNow;
        await Attempts.ReplaceOneAsync(a => a.Id == attempt.Id, attempt);
    }

    // What the page script receives for an attempt (never the solution, except `extraSolution` after giving up).
    public static Dictionary<string, object> View(PuzzleAttempt attempt, Puzzle puzzle, BsonDocument extraSolution = null)
    {
        object foundCells = null;
        if (puzzle.Type == "wordsearch")
        {
            var found = Strings(attempt.State["found"]);
            foundCells = Placements(puzzle.Solution).Where(p => found.Contains(p.Word)).Select(p => new { word = p.Word, cells = p.Cells }).ToList();
        }
        var view = new Dictionary<string, object>
        {
            ["foundCells"] = foundCells,
            ["attemptId"] = attempt.Id,
            ["type"] = puzzle.Type,
            ["difficulty"] = puzzle.Difficulty,
            ["data"] = puzzle.Data,
            ["state"] = attempt.State,
            ["hintsUsed"] = attempt.HintsUsed,
            ["maxHints"] = puzzle.MaxHints,
            ["solved"] = attempt.Solved,
            ["gaveUp"] = attempt.GaveUp,
            ["score"] = attempt.Score,
            ["isDaily"] = attempt.IsDaily,
            ["dailyDate"] = attempt.DailyDate,
            ["startedAt"] = attempt.StartedAt,
        };
        if (extraSolution != null) view["solution"] = extraSolution;
        return view;
    }

    private static void AssertOpen(PuzzleAttempt attempt)
    {
        if (attempt.Solved || attempt.GaveUp) throw new HttpError(400, "This puzzle is finished");
    }

    // ---------- moves ----------
    /// Sudoku/crossword: { row, col, value }. Word search: { cells: [[r,c],...] }.
    public async Task<Dictionary<string, object>> ApplyMoveAsync(string attemptId, string userId, JsonElement move)
    {
        var (attempt, puzzle) = await LoadOwnedAsync(attemptId, userId);
        AssertOpen(attempt);
        var state = attempt.State;
        var result = new Dictionary<string, object>();

        if (puzzle.Type == "wordsearch")
        {
            var cells = new List<int[]>();
            if (move.ValueKind == JsonValueKind.Object && move.TryGetProperty("cells", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var cell in list.EnumerateArray())
                {
                    if (cell.ValueKind != JsonValueKind.Array || cell.GetArrayLength() < 2) continue;
                    cells.Add(new[] { (int)cell[0].GetDouble(), (int)cell[1].GetDouble() });
                }
            }
            var placements = Placements(puzzle.Solution);
            var word = PuzzleGenerator.WordSearchMatch(placements, cells);
            var found = state["found"].AsBsonArray;
            if (word == null)
            {
                result["valid"] = false;
                result["message"] = "That is not one of the words";
            }
            else if (found.Any(x => x.ToString() == word))
            {
                result["valid"] = false;
                result["message"] = $"{word} is already found";
            }
            else
            {
                found.Add(word);
                result["valid"] = true;
                result["word"] = word;
                result["cells"] = placements.First(p => p.Word == word).Cells;
            }
        }
        else
        {
            var r = Arg.Int(move, "row", -1);
            var c = Arg.Int(move, "col", -1);
            var rows = state["grid"].AsBsonArray;
            if (r < 0 || r >= rows.Count || c < 0 || c >= rows[r].AsBsonArray.Count || rows[r][c].IsBsonNull)
                throw new HttpError(400, "Invalid cell");

            if (puzzle.Type == "sudoku")
            {
                var givens = IntGrid(puzzle.Data["givens"]);
                if (givens[r][c] != 0) return new Dictionary<string, object> { ["valid"] = false, ["message"] = "This number is part of the puzzle", ["state"] = state };
                var v = Arg.Int(move, "value");
                if (v < 0 || v > 9) throw new HttpError(400, "Use numbers 1-9");
                var grid = IntGrid(state["grid"]);
                grid[r][c] = v;
                state["grid"] = ToBson(grid);
                var conflicts = PuzzleGenerator.SudokuConflicts(grid, r, c);
                result["valid"] = conflicts.Count == 0;
                result["conflicts"] = conflicts;
                result["message"] = conflicts.Count > 0 ? "This number breaks a Sudoku rule" : null;
            }
            else
            {
                var text = (Arg.Str(move, "value") ?? "").ToUpperInvariant();
                var letter = text.Length > 0 ? text[..1] : "";
                if (letter != "" && !Regex.IsMatch(letter, "^[A-Z]$"))
                    return new Dictionary<string, object> { ["valid"] = false, ["message"] = "Letters only", ["state"] = state };
                rows[r].AsBsonArray[c] = letter;
                result["valid"] = true;
            }
        }

        await SaveAttemptAsync(attempt); // every move autosaves progress
        result["state"] = attempt.State;
        return result;
    }

    // Saves the whole board at once (used on page leave / periodic autosave).
    public async Task<Dictionary<string, object>> SaveStateAsync(string attemptId, string userId, JsonElement state)
    {
        var (attempt, puzzle) = await LoadOwnedAsync(attemptId, userId);
        AssertOpen(attempt);
        if (puzzle.Type == "wordsearch") return View(attempt, puzzle); // found words are managed by the server

        var init = TextGrid(puzzle.InitialState["grid"]);
        if (state.ValueKind != JsonValueKind.Object || !state.TryGetProperty("grid", out var grid) || grid.ValueKind != JsonValueKind.Array ||
            grid.GetArrayLength() != init.Length ||
            grid.EnumerateArray().Select((row, r) => row.ValueKind == JsonValueKind.Array && row.GetArrayLength() == init[r].Length).Any(ok => !ok))
        {
            throw new HttpError(400, "Board shape does not match");
        }

        var rows = grid.EnumerateArray().ToList();
        var clean = new BsonArray();
        if (puzzle.Type == "sudoku")
        {
            var givens = IntGrid(puzzle.Data["givens"]);
            for (var r = 0; r < init.Length; r++)
            {
                var cells = rows[r].EnumerateArray().ToList();
                var row = new BsonArray();
                for (var c = 0; c < init[r].Length; c++)
                {
                    var v = cells[c].ValueKind == JsonValueKind.Number ? (int)cells[c].GetDouble()
                        : int.TryParse(cells[c].ValueKind == JsonValueKind.String ? cells[c].GetString() : "", out var p) ? p : 0;
                    row.Add(givens[r][c] != 0 ? givens[r][c] : (v >= 1 && v <= 9 ? v : 0));
                }
                clean.Add(row);
            }
        }
        else
        {
            for (var r = 0; r < init.Length; r++)
            {
                var cells = rows[r].EnumerateArray().ToList();
                var row = new BsonArray();
                for (var c = 0; c < init[r].Length; c++)
                {
                    if (init[r][c] == null)
                    {
                        row.Add(BsonNull.Value); // crossword block
                        continue;
                    }
                    var text = cells[c].ValueKind == JsonValueKind.String ? cells[c].GetString().ToUpperInvariant() : "";
                    var letter = text.Length > 0 ? text[..1] : "";
                    row.Add(Regex.IsMatch(letter, "^[A-Z]$") ? letter : "");
                }
                clean.Add(row);
            }
        }
        attempt.State = new BsonDocument("grid", clean);
        await SaveAttemptAsync(attempt);
        return View(attempt, puzzle);
    }

    // ---------- hints ----------
    public async Task<object> UseHintAsync(string attemptId, string userId)
    {
        var (attempt, puzzle) = await LoadOwnedAsync(attemptId, userId);
        AssertOpen(attempt);
        if (attempt.HintsUsed >= puzzle.MaxHints) throw new HttpError(400, "No hints left");

        object hint;
        if (puzzle.Type == "wordsearch")
        {
            var found = Strings(attempt.State["found"]);
            var missing = Placements(puzzle.Solution).FirstOrDefault(p => !found.Contains(p.Word));
            if (missing == null) throw new HttpError(400, "Nothing left to hint");
            hint = new { word = missing.Word, cell = missing.Cells[0] }; // show where the word starts
        }
        else
        {
            var solution = puzzle.Solution["grid"].AsBsonArray;
            var grid = attempt.State["grid"].AsBsonArray;
            var wrong = new List<(int R, int C)>();
            for (var r = 0; r < solution.Count; r++)
            {
                var row = solution[r].AsBsonArray;
                for (var c = 0; c < row.Count; c++)
                {
                    var v = row[c];
                    if (v.IsBsonNull) continue;
                    var current = grid[r][c].IsBsonNull ? "" : grid[r][c].ToString().ToUpperInvariant();
                    if (current != v.ToString()) wrong.Add((r, c));
                }
            }
            if (wrong.Count == 0) throw new HttpError(400, "Nothing left to hint");
            var (hr, hc) = wrong[Random.Shared.Next(wrong.Count)];
            var value = solution[hr][hc];
            grid[hr].AsBsonArray[hc] = value;
            hint = new { row = hr, col = hc, value = Json.ToNode(value) };
        }
        attempt.HintsUsed += 1;
        await SaveAttemptAsync(attempt);
        return new { hint, hintsUsed = attempt.HintsUsed, maxHints = puzzle.MaxHints, state = attempt.State };
    }

    // ---------- finishing ----------
    public async Task<DailyStreak> UpdateDailyStreakAsync(string userId, string date)
    {
        var streaks = _db.Collection<DailyStreak>("dailystreaks");
        var s = await streaks.Find(x => x.User == userId).FirstOrDefaultAsync() ?? new DailyStreak { Id = Ids.NewId(), User = userId };
        if (s.LastDate == date) return s;
        s.Current = s.LastDate == AddDays(date, -1) ? s.Current + 1 : 1;
        s.Best = Math.Max(s.Best, s.Current);
        s.LastDate = date;
        await streaks.ReplaceOneAsync(x => x.User == userId, s, new ReplaceOptions { IsUpsert = true });
        return s;
    }

    public static bool IsSolved(Puzzle puzzle, BsonDocument state) => puzzle.Type switch
    {
        "sudoku" => PuzzleGenerator.SudokuIsSolved(IntGrid(state["grid"]), IntGrid(puzzle.Data["givens"])),
        "wordsearch" => Strings(puzzle.Data["words"]).All(w => Strings(state["found"]).Contains(w)),
        "crossword" => PuzzleGenerator.CrosswordIsSolved(TextGrid(puzzle.Solution["grid"]), TextGrid(state["grid"])),
        _ => false,
    };

    public async Task<object> CheckSolutionAsync(string attemptId, string userId)
    {
        var (attempt, puzzle) = await LoadOwnedAsync(attemptId, userId);
        if (attempt.Solved) return new { solved = true, score = attempt.Score };
        AssertOpen(attempt);
        if (!IsSolved(puzzle, attempt.State)) return new { solved = false, message = "Not solved yet. Keep going!" };

        var seconds = (DateTime.UtcNow - attempt.StartedAt).TotalSeconds;
        attempt.Solved = true;
        attempt.SolvedAt = DateTime.UtcNow;
        attempt.Score = PuzzleGenerator.ScoreFor(puzzle.Difficulty, attempt.HintsUsed, seconds);
        await SaveAttemptAsync(attempt);

        DailyStreak streak = null;
        if (attempt.IsDaily) streak = await UpdateDailyStreakAsync(userId, attempt.DailyDate);

        _bus.Emit(Events.PuzzleSolved, new EventData
        {
            ["userId"] = userId,
            ["attemptId"] = attempt.Id,
            ["puzzleType"] = puzzle.Type,
            ["difficulty"] = puzzle.Difficulty,
            ["isDaily"] = attempt.IsDaily,
            ["score"] = attempt.Score,
        });
        return new { solved = true, score = attempt.Score, streak = streak == null ? null : new { current = streak.Current, best = streak.Best } };
    }

    public async Task<object> GiveUpAsync(string attemptId, string userId)
    {
        var (attempt, puzzle) = await LoadOwnedAsync(attemptId, userId);
        AssertOpen(attempt);
        attempt.GaveUp = true;
        await SaveAttemptAsync(attempt);
        return new { solution = puzzle.Solution };
    }
}
