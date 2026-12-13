// MODEL (F7 Farin): the puzzle everyone gets on a given day.
using BrainBattle.Core;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace BrainBattle.Models;

public class DailyChallenge : Entity
{
    public string Date { get; set; } // "YYYY-MM-DD" (server local time)

    [BsonRepresentation(BsonType.ObjectId)]
    public string Puzzle { get; set; }

    public string Type { get; set; }
    public string Difficulty { get; set; }
}

public class DailyChallengeIndexes : IIndexSetup
{
    public Task CreateIndexesAsync(Db db) =>
        db.Raw("dailychallenges").Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(new BsonDocument("date", 1), new CreateIndexOptions { Unique = true }));
}
