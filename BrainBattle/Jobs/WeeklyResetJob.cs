// F3 (Abrar): every Monday at 00:00 (server time), reset weekly leaderboard points.
using BrainBattle.Core;
using MongoDB.Bson;

namespace BrainBattle.Jobs;

public class WeeklyResetJob : ScheduledJob
{
    private readonly Db _db;
    private DateTime _lastResetDay = DateTime.MinValue;

    public WeeklyResetJob(Db db)
    {
        _db = db;
    }

    protected override TimeSpan Interval => TimeSpan.FromMinutes(1);

    protected override async Task RunOnceAsync(CancellationToken ct)
    {
        var now = DateTime.Now;
        if (now.DayOfWeek != DayOfWeek.Monday || now.Hour != 0 || _lastResetDay == now.Date) return;
        _lastResetDay = now.Date;
        await ResetWeeklyAsync(_db);
    }

    public static async Task ResetWeeklyAsync(Db db)
    {
        var res = await db.Raw("playerratings").UpdateManyAsync(
            new BsonDocument("weeklyPoints", new BsonDocument("$gt", 0)),
            new BsonDocument("$set", new BsonDocument { { "weeklyPoints", 0 }, { "weeklyUpdatedAt", DateTime.UtcNow } }));
        Console.WriteLine($"Weekly leaderboard reset ({res.ModifiedCount} players)");
    }
}
