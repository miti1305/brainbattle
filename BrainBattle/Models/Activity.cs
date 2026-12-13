// MODEL (F14 Mim): one item in the activity feed.
using BrainBattle.Core;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace BrainBattle.Models;

public class Activity : Entity
{
    public static readonly string[] Types = { "match_won", "badge_earned", "quiz_published", "puzzle_solved", "tournament_won", "shared_result" };

    [BsonRepresentation(BsonType.ObjectId)]
    public string User { get; set; }

    public string Username { get; set; }
    public string Type { get; set; }
    public string Text { get; set; }
    public BsonDocument Data { get; set; } = new();
    public string Visibility { get; set; } = "friends"; // public | friends
    public List<Reaction> Reactions { get; set; } = new();
}

public class Reaction
{
    [BsonRepresentation(BsonType.ObjectId)]
    public string User { get; set; }

    public string Emoji { get; set; }
}

public class ActivityIndexes : IIndexSetup
{
    public Task CreateIndexesAsync(Db db) =>
        db.Raw("activities").Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(new BsonDocument { { "user", 1 }, { "createdAt", -1 } }));
}
