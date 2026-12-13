// F7 (Farin): creates the daily challenge (same puzzle for everyone, rotates every midnight).
using BrainBattle.Core;
using BrainBattle.Models;
using MongoDB.Driver;

namespace BrainBattle.Services;

public class DailyChallengeService
{
    public static readonly string[] Rotation = { "sudoku", "wordsearch", "crossword" };

    private readonly Db _db;
    private readonly PuzzleService _puzzles;

    public DailyChallengeService(Db db, PuzzleService puzzles)
    {
        _db = db;
        _puzzles = puzzles;
    }

    private IMongoCollection<DailyChallenge> Dailies => _db.Collection<DailyChallenge>("dailychallenges");

    public static string TypeForDate(string date)
    {
        var day = DateTime.ParseExact(date, "yyyy-MM-dd", null);
        var dayNumber = (int)(day - new DateTime(1970, 1, 1)).TotalDays;
        return Rotation[dayNumber % Rotation.Length];
    }

    public async Task<DailyChallenge> GetOrCreateDailyAsync(string date = null)
    {
        date ??= PuzzleService.LocalDate();
        var existing = await Dailies.Find(d => d.Date == date).FirstOrDefaultAsync();
        if (existing != null) return existing;

        var type = TypeForDate(date);
        const string difficulty = "medium";
        var puzzle = await _puzzles.CreatePuzzleAsync(type, difficulty, isDaily: true);
        try
        {
            var daily = new DailyChallenge { Date = date, Puzzle = puzzle.Id, Type = type, Difficulty = difficulty };
            daily.Stamp();
            await Dailies.InsertOneAsync(daily);
            return daily;
        }
        catch (Exception ex) when (ErrorMiddleware.IsDuplicateKey(ex))
        {
            // another request created it at the same moment
            return await Dailies.Find(d => d.Date == date).FirstAsync();
        }
    }
}
