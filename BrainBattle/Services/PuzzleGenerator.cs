// F6 (Farin): puzzle generation, move validation, hints and solution checks.
// Pure functions (no database), unit tested. Three puzzle types: sudoku, wordsearch, crossword.
using System.Text.Json;
using BrainBattle.Core;
using MongoDB.Bson;

namespace BrainBattle.Services;

public record DifficultySettings(int Givens, int WsSize, int WsWords, int MaxHints, int Base);

public class Placement
{
    public string Word { get; set; }
    public List<int[]> Cells { get; set; } = new(); // [row, col] of each letter
}

public class CrosswordEntry
{
    public string Word { get; set; }
    public string Clue { get; set; }
    public int Row { get; set; }
    public int Col { get; set; }
    public string Dir { get; set; } // across | down
    public int Number { get; set; }
}

// A generated puzzle, ready to be stored in MongoDB.
public record GeneratedPuzzle(BsonDocument Data, BsonDocument Solution, BsonDocument InitialState);

public static class PuzzleGenerator
{
    public static readonly Dictionary<string, DifficultySettings> Difficulty = new()
    {
        ["easy"] = new DifficultySettings(40, 8, 6, 5, 100),
        ["medium"] = new DifficultySettings(32, 10, 8, 3, 200),
        ["hard"] = new DifficultySettings(26, 12, 10, 2, 300),
    };

    public const int HintPenalty = 25;

    public static readonly (string Word, string Clue)[] Words =
    {
        ("DOTNET", "Platform that runs the BrainBattle server"),
        ("RAZOR", "View engine used for the BrainBattle pages"),
        ("MODEL", "The M in MVC"),
        ("VIEW", "The V in MVC"),
        ("ROUTE", "A URL path handled by a controller"),
        ("ARRAY", "Ordered list of values"),
        ("CLASS", "Blueprint for objects in OOP"),
        ("LOOP", "for or while"),
        ("QUIZ", "A short test of knowledge"),
        ("PUZZLE", "Sudoku is one"),
        ("BRAIN", "What BrainBattle trains"),
        ("SCORE", "Points earned in a game"),
        ("TIMER", "Counts down the seconds"),
        ("MATCH", "One battle between players"),
        ("LOGIC", "Reasoning, as in a ___ puzzle"),
        ("DHAKA", "Capital of Bangladesh"),
        ("TIGER", "Royal Bengal ___"),
        ("RIVER", "The Padma is one"),
        ("TAKA", "Currency of Bangladesh"),
        ("SHAPLA", "National flower of Bangladesh"),
        ("ORBIT", "Path of a planet around the sun"),
        ("ATOM", "Smallest unit of an element"),
        ("PRIME", "7 is a ___ number"),
        ("EARTH", "Our planet"),
        ("OCEAN", "The Pacific is the largest one"),
        ("NILE", "Longest river in Africa"),
        ("MARS", "The Red Planet"),
        ("GRID", "Rows and columns"),
        ("SOLVE", "Find the answer"),
        ("CODE", "What programmers write"),
    };

    public static List<T> Shuffle<T>(IEnumerable<T> list, Random rand)
    {
        var a = list.ToList();
        for (var i = a.Count - 1; i > 0; i--)
        {
            var j = rand.Next(i + 1);
            (a[i], a[j]) = (a[j], a[i]);
        }
        return a;
    }

    private static T[][] Clone<T>(T[][] grid) => grid.Select(row => row.ToArray()).ToArray();

    // Converts any C# value (lists, arrays, anonymous objects) into a MongoDB document.
    public static BsonDocument ToBsonDoc(object value) =>
        Json.ToBson(JsonSerializer.SerializeToElement(value, Json.Options)).AsBsonDocument;

    /* ----------------------------- Sudoku ----------------------------- */

    private static bool SudokuCanPlace(int[][] grid, int r, int c, int n)
    {
        for (var i = 0; i < 9; i++) if (grid[r][i] == n || grid[i][c] == n) return false;
        int br = r - r % 3, bc = c - c % 3;
        for (var i = 0; i < 3; i++) for (var j = 0; j < 3; j++) if (grid[br + i][bc + j] == n) return false;
        return true;
    }

    private static bool SudokuFill(int[][] grid, Random rand)
    {
        for (var r = 0; r < 9; r++)
        {
            for (var c = 0; c < 9; c++)
            {
                if (grid[r][c] != 0) continue;
                foreach (var n in Shuffle(Enumerable.Range(1, 9), rand))
                {
                    if (!SudokuCanPlace(grid, r, c, n)) continue;
                    grid[r][c] = n;
                    if (SudokuFill(grid, rand)) return true;
                    grid[r][c] = 0;
                }
                return false;
            }
        }
        return true;
    }

    /// Returns (givens, solution). Givens has 0 for empty cells.
    public static (int[][] Givens, int[][] Solution) GenerateSudoku(string difficulty = "medium", Random rand = null)
    {
        rand ??= Random.Shared;
        var solution = Enumerable.Range(0, 9).Select(_ => new int[9]).ToArray();
        SudokuFill(solution, rand);
        var givens = Clone(solution);
        var cells = Shuffle(Enumerable.Range(0, 81), rand);
        var toRemove = 81 - Difficulty[difficulty].Givens;
        for (var k = 0; k < toRemove; k++) givens[cells[k] / 9][cells[k] % 9] = 0;
        return (givens, solution);
    }

    /// Cells that break a sudoku rule with the value at (r, c).
    public static List<int[]> SudokuConflicts(int[][] grid, int r, int c)
    {
        var v = grid[r][c];
        var result = new List<int[]>();
        if (v == 0) return result;
        for (var i = 0; i < 9; i++)
        {
            if (i != c && grid[r][i] == v) result.Add(new[] { r, i });
            if (i != r && grid[i][c] == v) result.Add(new[] { i, c });
        }
        int br = r - r % 3, bc = c - c % 3;
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                int rr = br + i, cc = bc + j;
                if (rr != r && cc != c && grid[rr][cc] == v) result.Add(new[] { rr, cc });
            }
        }
        return result;
    }

    public static bool SudokuIsSolved(int[][] grid, int[][] givens)
    {
        for (var r = 0; r < 9; r++)
        {
            for (var c = 0; c < 9; c++)
            {
                if (grid[r][c] == 0) return false;
                if (givens[r][c] != 0 && givens[r][c] != grid[r][c]) return false;
                if (SudokuConflicts(grid, r, c).Count > 0) return false;
            }
        }
        return true;
    }

    /* ---------------------------- Word search ---------------------------- */

    private static readonly Dictionary<string, int[][]> Dirs = new()
    {
        ["easy"] = new[] { new[] { 0, 1 }, new[] { 1, 0 } },
        ["medium"] = new[] { new[] { 0, 1 }, new[] { 1, 0 }, new[] { 1, 1 }, new[] { -1, 1 } },
        ["hard"] = new[]
        {
            new[] { 0, 1 }, new[] { 1, 0 }, new[] { 1, 1 }, new[] { -1, 1 },
            new[] { 0, -1 }, new[] { -1, 0 }, new[] { -1, -1 }, new[] { 1, -1 },
        },
    };

    public static (string[][] Grid, List<string> Words, List<Placement> Placements) GenerateWordSearch(string difficulty = "medium", Random rand = null)
    {
        rand ??= Random.Shared;
        var settings = Difficulty[difficulty];
        var size = settings.WsSize;
        var grid = Enumerable.Range(0, size).Select(_ => Enumerable.Repeat("", size).ToArray()).ToArray();
        var placements = new List<Placement>();
        var candidates = Shuffle(Words.Select(w => w.Word).Where(w => w.Length <= size), rand);

        foreach (var word in candidates)
        {
            if (placements.Count >= settings.WsWords) break;
            var placed = false;
            for (var attempt = 0; attempt < 150 && !placed; attempt++)
            {
                var dir = Dirs[difficulty][rand.Next(Dirs[difficulty].Length)];
                int r0 = rand.Next(size), c0 = rand.Next(size);
                var cells = new List<int[]>();
                var ok = true;
                for (var i = 0; i < word.Length; i++)
                {
                    int r = r0 + dir[0] * i, c = c0 + dir[1] * i;
                    if (r < 0 || c < 0 || r >= size || c >= size || (grid[r][c] != "" && grid[r][c] != word[i].ToString()))
                    {
                        ok = false;
                        break;
                    }
                    cells.Add(new[] { r, c });
                }
                if (!ok) continue;
                for (var i = 0; i < cells.Count; i++) grid[cells[i][0]][cells[i][1]] = word[i].ToString();
                placements.Add(new Placement { Word = word, Cells = cells });
                placed = true;
            }
        }

        const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        for (var r = 0; r < size; r++)
            for (var c = 0; c < size; c++)
                if (grid[r][c] == "") grid[r][c] = letters[rand.Next(26)].ToString();

        return (grid, placements.Select(p => p.Word).OrderBy(w => w, StringComparer.Ordinal).ToList(), placements);
    }

    /// The player selected `cells` (start..end). Returns the matching word or null.
    public static string WordSearchMatch(List<Placement> placements, List<int[]> cells)
    {
        static string Key(IEnumerable<int[]> list) => string.Join("|", list.Select(x => $"{x[0]},{x[1]}"));
        var picked = Key(cells);
        var reversed = Key(Enumerable.Reverse(cells));
        return placements.FirstOrDefault(p => Key(p.Cells) == picked || Key(p.Cells) == reversed)?.Word;
    }

    /* ----------------------------- Crossword ----------------------------- */

    public class CrosswordResult
    {
        public int Rows { get; set; }
        public int Cols { get; set; }
        public List<List<object>> Layout { get; set; } // null = block, { number } = letter cell
        public List<object> Across { get; set; }
        public List<object> Down { get; set; }
        public string[][] SolutionGrid { get; set; }    // null = block
    }

    public static CrosswordResult GenerateCrossword(string difficulty = "medium", Random rand = null)
    {
        rand ??= Random.Shared;
        var target = difficulty switch { "easy" => 5, "hard" => 9, _ => 7 };
        const int size = 15;
        string[][] bestGrid = null;
        List<CrosswordEntry> bestPlaced = null;

        for (var tries = 0; tries < 25; tries++)
        {
            var grid = Enumerable.Range(0, size).Select(_ => new string[size]).ToArray();
            var placed = new List<CrosswordEntry>();
            var words = Shuffle(Words, rand);

            bool Inside(int rr, int cc) => rr >= 0 && cc >= 0 && rr < size && cc < size;

            int Fits(string word, int r, int c, string dir)
            {
                int dr = dir == "across" ? 0 : 1, dc = dir == "across" ? 1 : 0;
                int endR = r + dr * (word.Length - 1), endC = c + dc * (word.Length - 1);
                if (r < 0 || c < 0 || endR >= size || endC >= size) return -1;
                if (Inside(r - dr, c - dc) && grid[r - dr][c - dc] != null) return -1;
                if (Inside(endR + dr, endC + dc) && grid[endR + dr][endC + dc] != null) return -1;
                var crossings = 0;
                for (var i = 0; i < word.Length; i++)
                {
                    int rr = r + dr * i, cc = c + dc * i;
                    var cell = grid[rr][cc];
                    if (cell != null)
                    {
                        if (cell != word[i].ToString()) return -1;
                        crossings++;
                    }
                    else
                    {
                        // new letters must not touch other words side by side
                        var sides = dir == "across" ? new[] { (rr - 1, cc), (rr + 1, cc) } : new[] { (rr, cc - 1), (rr, cc + 1) };
                        foreach (var (sr, sc) in sides) if (Inside(sr, sc) && grid[sr][sc] != null) return -1;
                    }
                }
                return crossings;
            }

            void Put((string Word, string Clue) entry, int r, int c, string dir)
            {
                int dr = dir == "across" ? 0 : 1, dc = dir == "across" ? 1 : 0;
                for (var i = 0; i < entry.Word.Length; i++) grid[r + dr * i][c + dc * i] = entry.Word[i].ToString();
                placed.Add(new CrosswordEntry { Word = entry.Word, Clue = entry.Clue, Row = r, Col = c, Dir = dir });
            }

            var first = words[0];
            Put(first, size / 2, (size - first.Word.Length) / 2, "across");

            foreach (var entry in words.Skip(1))
            {
                if (placed.Count >= target) break;
                var word = entry.Word;
                var done = false;
                foreach (var p in Shuffle(placed, rand))
                {
                    if (done) break;
                    for (var i = 0; i < p.Word.Length && !done; i++)
                    {
                        for (var j = 0; j < word.Length && !done; j++)
                        {
                            if (p.Word[i] != word[j]) continue;
                            var dir = p.Dir == "across" ? "down" : "across";
                            var r = p.Dir == "across" ? p.Row - j : p.Row + i;
                            var c = p.Dir == "across" ? p.Col + i : p.Col - j;
                            if (Fits(word, r, c, dir) > 0)
                            {
                                Put(entry, r, c, dir);
                                done = true;
                            }
                        }
                    }
                }
            }
            if (bestPlaced == null || placed.Count > bestPlaced.Count)
            {
                bestGrid = grid;
                bestPlaced = placed;
            }
            if (placed.Count >= target) break;
        }

        // Crop to the used area and number the clues.
        int minR = size, minC = size, maxR = 0, maxC = 0;
        for (var r = 0; r < size; r++)
        {
            for (var c = 0; c < size; c++)
            {
                if (bestGrid[r][c] == null) continue;
                minR = Math.Min(minR, r); minC = Math.Min(minC, c);
                maxR = Math.Max(maxR, r); maxC = Math.Max(maxC, c);
            }
        }
        int rows = maxR - minR + 1, cols = maxC - minC + 1;
        var solutionGrid = Enumerable.Range(0, rows)
            .Select(r => Enumerable.Range(0, cols).Select(c => bestGrid[r + minR][c + minC]).ToArray()).ToArray();

        var starts = bestPlaced
            .Select(p => new CrosswordEntry { Word = p.Word, Clue = p.Clue, Row = p.Row - minR, Col = p.Col - minC, Dir = p.Dir })
            .OrderBy(p => p.Row).ThenBy(p => p.Col).ToList();
        var numbers = new Dictionary<string, int>();
        var n = 0;
        foreach (var p in starts)
        {
            var k = $"{p.Row},{p.Col}";
            if (!numbers.ContainsKey(k)) numbers[k] = ++n;
            p.Number = numbers[k];
        }

        var layout = solutionGrid.Select((row, r) => row.Select((v, c) =>
            v == null ? null : (object)new { number = numbers.TryGetValue($"{r},{c}", out var num) ? num : (int?)null }).ToList()).ToList();
        object Clue(CrosswordEntry p) => new { number = p.Number, row = p.Row, col = p.Col, length = p.Word.Length, clue = p.Clue };

        return new CrosswordResult
        {
            Rows = rows,
            Cols = cols,
            Layout = layout,
            Across = starts.Where(p => p.Dir == "across").Select(Clue).ToList(),
            Down = starts.Where(p => p.Dir == "down").Select(Clue).ToList(),
            SolutionGrid = solutionGrid,
        };
    }

    public static bool CrosswordIsSolved(string[][] solution, string[][] state)
    {
        for (var r = 0; r < solution.Length; r++)
            for (var c = 0; c < solution[r].Length; c++)
                if (solution[r][c] != null && (state[r][c] ?? "").ToUpperInvariant() != solution[r][c]) return false;
        return true;
    }

    /* ------------------------------ Common ------------------------------ */

    public static GeneratedPuzzle GeneratePuzzle(string type, string difficulty = "medium", Random rand = null)
    {
        if (!Difficulty.ContainsKey(difficulty)) throw new ArgumentException("Unknown difficulty");
        switch (type)
        {
            case "sudoku":
            {
                var (givens, solution) = GenerateSudoku(difficulty, rand);
                return new GeneratedPuzzle(
                    ToBsonDoc(new { givens }),
                    ToBsonDoc(new { grid = solution }),
                    ToBsonDoc(new { grid = Clone(givens) }));
            }
            case "wordsearch":
            {
                var (grid, words, placements) = GenerateWordSearch(difficulty, rand);
                return new GeneratedPuzzle(
                    ToBsonDoc(new { grid, words }),
                    ToBsonDoc(new { placements }),
                    ToBsonDoc(new { found = new List<string>() }));
            }
            case "crossword":
            {
                var cw = GenerateCrossword(difficulty, rand);
                return new GeneratedPuzzle(
                    ToBsonDoc(new { rows = cw.Rows, cols = cw.Cols, layout = cw.Layout, clues = new { across = cw.Across, down = cw.Down } }),
                    ToBsonDoc(new { grid = cw.SolutionGrid }),
                    ToBsonDoc(new { grid = cw.SolutionGrid.Select(row => row.Select(v => v == null ? null : "").ToArray()).ToArray() }));
            }
            default:
                throw new ArgumentException("Unknown puzzle type");
        }
    }

    public static int ScoreFor(string difficulty, int hintsUsed, double seconds)
    {
        var timeBonus = Math.Max(0, 100 - (int)Math.Floor(seconds / 15));
        return Math.Max(10, Difficulty[difficulty].Base - hintsUsed * HintPenalty + timeBonus);
    }
}
