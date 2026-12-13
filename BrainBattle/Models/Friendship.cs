// MODEL (F12 Mim): friend request / friendship / block between two users.
using BrainBattle.Core;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace BrainBattle.Models;

public class Friendship : Entity
{
    [BsonRepresentation(BsonType.ObjectId)]
    public string Requester { get; set; }

    [BsonRepresentation(BsonType.ObjectId)]
    public string Recipient { get; set; }

    public string Status { get; set; } = "pending"; // pending | accepted | blocked

    [BsonRepresentation(BsonType.ObjectId)]
    public string BlockedBy { get; set; }

    public string PairKey { get; set; } // smallerId_largerId -> one document per pair

    public static string KeyFor(string a, string b) =>
        string.CompareOrdinal(a, b) <= 0 ? $"{a}_{b}" : $"{b}_{a}";

    // The id of the other person in this friendship.
    public string Other(string me) => Requester == me ? Recipient : Requester;
}

public class FriendshipIndexes : IIndexSetup
{
    public Task CreateIndexesAsync(Db db) =>
        db.Raw("friendships").Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(new BsonDocument("pairKey", 1), new CreateIndexOptions { Unique = true }));
}
