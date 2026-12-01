// MODEL (F7 Farin): consecutive days a player solved the Daily Challenge.
// (Added in Step 3 because solving a daily puzzle updates the streak.)
using System.Text.Json.Serialization;
using BrainBattle.Core;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace BrainBattle.Models;

public class DailyStreak
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    [JsonPropertyName("_id")]
    public string Id { get; set; }

    [BsonRepresentation(BsonType.ObjectId)]
    public string User { get; set; }

    public int Current { get; set; }
    public int Best { get; set; }
    public string LastDate { get; set; } // last "YYYY-MM-DD" solved
}

public class DailyStreakIndexes : IIndexSetup
{
    public Task CreateIndexesAsync(Db db) =>
        db.Raw("dailystreaks").Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(new BsonDocument("user", 1), new CreateIndexOptions { Unique = true }));
}
