// Unit tests for F6 (Farin): puzzle generation, rule checks and scoring.
// Run from the repo root: dotnet test BrainBattle.Tests
using BrainBattle.Services;
using Xunit;

namespace BrainBattle.Tests.Farin;

public class PuzzleTests
{
    [Fact]
    public void Generated_sudoku_is_valid_and_givens_match_difficulty()
    {
        var (givens, solution) = PuzzleGenerator.GenerateSudoku("easy");
        Assert.True(PuzzleGenerator.SudokuIsSolved(solution, givens));
        Assert.Equal(40, givens.SelectMany(r => r).Count(v => v != 0));
    }

    [Fact]
    public void Duplicate_number_in_a_row_is_flagged()
    {
        var (givens, solution) = PuzzleGenerator.GenerateSudoku("medium");
        var grid = solution.Select(r => r.ToArray()).ToArray();
        grid[0][1] = grid[0][0];
        Assert.NotEmpty(PuzzleGenerator.SudokuConflicts(grid, 0, 1));
        Assert.False(PuzzleGenerator.SudokuIsSolved(grid, givens));
    }

    [Fact]
    public void Every_placed_word_can_be_found_forwards_and_backwards()
    {
        var (grid, _, placements) = PuzzleGenerator.GenerateWordSearch("hard");
        foreach (var p in placements)
        {
            Assert.Equal(p.Word, string.Concat(p.Cells.Select(c => grid[c[0]][c[1]])));
            Assert.Equal(p.Word, PuzzleGenerator.WordSearchMatch(placements, Enumerable.Reverse(p.Cells).ToList()));
        }
    }

    [Fact]
    public void Crossword_is_solved_only_with_every_letter_right()
    {
        var cw = PuzzleGenerator.GenerateCrossword("medium");
        var full = cw.SolutionGrid.Select(r => r.ToArray()).ToArray();
        Assert.True(PuzzleGenerator.CrosswordIsSolved(cw.SolutionGrid, full));
        var r0 = Array.FindIndex(full, row => row.Any(v => v != null));
        var c0 = Array.FindIndex(full[r0], v => v != null);
        full[r0][c0] = full[r0][c0] == "A" ? "B" : "A";
        Assert.False(PuzzleGenerator.CrosswordIsSolved(cw.SolutionGrid, full));
    }

    [Fact]
    public void Hints_reduce_the_score()
    {
        Assert.True(PuzzleGenerator.ScoreFor("hard", 2, 0) < PuzzleGenerator.ScoreFor("hard", 0, 0));
    }
}
