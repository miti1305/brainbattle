// MODEL (F14/F15 Mim): privacy settings of a user.
using System.Text.Json.Serialization;
using BrainBattle.Core;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace BrainBattle.Models;

public class ProfileSettings
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    [JsonPropertyName("_id")]
    public string Id { get; set; }

    [BsonRepresentation(BsonType.ObjectId)]
    public string User { get; set; }

    public string FeedVisibility { get; set; } = "friends"; // public | friends | private
    public bool ProfilePrivate { get; set; }                // hide analytics from non-friends

    // Saved settings of a user, or the defaults if they never changed them.
    public static async Task<ProfileSettings> ForUserAsync(Db db, string userId) =>
        await db.Collection<ProfileSettings>("profilesettings").Find(s => s.User == userId).FirstOrDefaultAsync()
        ?? new ProfileSettings { User = userId };
}

public class ProfileSettingsIndexes : IIndexSetup
{
    public Task CreateIndexesAsync(Db db) =>
        db.Raw("profilesettings").Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(new BsonDocument("user", 1), new CreateIndexOptions { Unique = true }));
}
