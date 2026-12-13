// MODEL (F13 Mim): clan / study group with roles and group challenges.
using System.Text.Json.Serialization;
using BrainBattle.Core;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace BrainBattle.Models;

public class Clan : Entity
{
    public string Name { get; set; }               // 3-40 characters, unique
    public string Description { get; set; } = "";  // max 300 characters

    [BsonRepresentation(BsonType.ObjectId)]
    public string Owner { get; set; }

    public int MemberCap { get; set; } = 20;       // 2-50
    public List<ClanMember> Members { get; set; } = new();
    public List<ClanChallenge> Challenges { get; set; } = new();

    public string RoleOf(string userId) => Members.FirstOrDefault(m => m.User == userId)?.Role;
}

public class ClanMember
{
    [BsonRepresentation(BsonType.ObjectId)]
    public string User { get; set; }

    public string Username { get; set; }
    public string Role { get; set; } = "member"; // owner | admin | member
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
}

public class ClanChallenge
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    [JsonPropertyName("_id")]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

    public string Title { get; set; }
    public string Description { get; set; }

    [BsonRepresentation(BsonType.ObjectId)]
    public string CreatedBy { get; set; }

    public DateTime? EndsAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ClanIndexes : IIndexSetup
{
    public Task CreateIndexesAsync(Db db) =>
        db.Raw("clans").Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(new BsonDocument("name", 1), new CreateIndexOptions { Unique = true }));
}
