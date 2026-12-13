// View models for F6 Interactive Puzzle Engine (Farin).
using BrainBattle.Models;

namespace BrainBattle.ViewModels;

public class PuzzleIndexViewModel
{
    public static readonly (string Type, string Name, string Description)[] Types =
    {
        ("sudoku", "Sudoku", "Fill the 9×9 grid so every row, column and box has 1-9."),
        ("crossword", "Crossword", "Fill in the words from the clues."),
        ("wordsearch", "Word Search", "Find all the hidden words in the grid."),
    };

    public string Difficulty { get; set; } = "medium";
    public List<PuzzleAttempt> Attempts { get; set; } = new();
}

public class PuzzlePlayViewModel
{
    public Dictionary<string, object> Attempt { get; set; } // PuzzleService.View(...) - sent to wwwroot/js/puzzle-board.js
    public bool IsDaily { get; set; }
}
