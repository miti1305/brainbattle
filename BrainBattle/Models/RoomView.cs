// F1/F4 (Abrar): what a page script receives for a private room (lobby).
// Same fields as GameRoom, but settings.category is { _id, name } (or null = mixed categories).
// Used by BattleService (room is reopened after its game) and RoomController (F4).
using BrainBattle.Core;
using MongoDB.Driver;

namespace BrainBattle.Models;

public static class RoomView
{
    public static async Task<object> BuildAsync(Db db, GameRoom room)
    {
        CategoryRef category = null;
        if (!string.IsNullOrEmpty(room.Settings?.Category))
        {
            var c = await db.Collection<Category>("categories").Find(x => x.Id == room.Settings.Category).FirstOrDefaultAsync();
            if (c != null) category = new CategoryRef(c.Id, c.Name);
        }
        return new
        {
            _id = room.Id,
            room.Code,
            room.Host,
            settings = new
            {
                category,
                room.Settings.QuestionCount,
                room.Settings.QuestionTime,
                room.Settings.Difficulty,
            },
            room.MaxPlayers,
            room.Players,
            room.Status,
            room.Match,
            room.ExpiresAt,
            room.CreatedAt,
            room.UpdatedAt,
        };
    }
}
