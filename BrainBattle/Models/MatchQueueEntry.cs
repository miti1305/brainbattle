// MODEL (F2 Abrar): a player waiting in the ranked queue.
using BrainBattle.Core;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace BrainBattle.Models;

public class MatchQueueEntry
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    [System.Text.Json.Serialization.JsonPropertyName("_id")]
    public string Id { get; set; }

    [BsonRepresentation(BsonType.ObjectId)]
    public string User { get; set; }

    public int Rating { get; set; }

    [BsonRepresentation(BsonType.ObjectId)]
    public string Category { get; set; } // optional: only match in this category

    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
}

public class MatchQueueIndexes : IIndexSetup
{
    public Task CreateIndexesAsync(Db db) =>
        db.Raw("matchqueueentries").Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(new BsonDocument("user", 1), new CreateIndexOptions { Unique = true }));
}
