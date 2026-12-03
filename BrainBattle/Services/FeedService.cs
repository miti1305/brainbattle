// F14 (Mim): creates feed activities, respecting the user's privacy settings.
using BrainBattle.Core;
using BrainBattle.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BrainBattle.Services;

public class FeedService
{
    private readonly Db _db;

    public FeedService(Db db)
    {
        _db = db;
    }

    public async Task<Activity> AddActivityAsync(string userId, string type, string text, Dictionary<string, object> data = null)
    {
        if (string.IsNullOrEmpty(userId)) return null;
        var settings = await ProfileSettings.ForUserAsync(_db, userId);
        if (settings.FeedVisibility == "private") return null; // user chose not to share activity
        var user = await _db.Collection<User>("users").Find(u => u.Id == userId).FirstOrDefaultAsync();
        if (user == null) return null;
        var activity = new Activity
        {
            User = userId,
            Username = user.Username,
            Type = type,
            Text = text,
            Data = data == null ? new BsonDocument() : new BsonDocument(data),
            Visibility = settings.FeedVisibility,
        };
        activity.Stamp();
        await _db.Collection<Activity>("activities").InsertOneAsync(activity);
        return activity;
    }
}
