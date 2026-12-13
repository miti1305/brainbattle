// MODEL (F6/F7 Farin): one player's progress on one puzzle (autosaved).
using BrainBattle.Core;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace BrainBattle.Models;

public class PuzzleAttempt : Entity
{
    [BsonRepresentation(BsonType.ObjectId)]
    public string User { get; set; }

    [BsonRepresentation(BsonType.ObjectId)]
    public string Puzzle { get; set; }

    public string Type { get; set; }
    public string Difficulty { get; set; }
    public BsonDocument State { get; set; }
    public int HintsUsed { get; set; }
    public bool Solved { get; set; }
    public bool GaveUp { get; set; }
    public int Score { get; set; }
    public bool IsDaily { get; set; }
    public string DailyDate { get; set; } // "YYYY-MM-DD" for daily challenge attempts
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SolvedAt { get; set; }
}

public class PuzzleAttemptIndexes : IIndexSetup
{
    // One daily attempt per user per day.
    public Task CreateIndexesAsync(Db db) =>
        db.Raw("puzzleattempts").Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(
            new BsonDocument { { "user", 1 }, { "dailyDate", 1 } },
            new CreateIndexOptions<BsonDocument>
            {
                Unique = true,
                PartialFilterExpression = new BsonDocument("isDaily", true),
            }));
}
