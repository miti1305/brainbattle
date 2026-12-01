// F7 (Farin): on startup and every midnight, create the new daily challenge so it is ready for everyone.
using BrainBattle.Core;
using BrainBattle.Services;

namespace BrainBattle.Jobs;

public class DailyResetJob : ScheduledJob
{
    private readonly DailyChallengeService _daily;
    private string _readyFor;

    public DailyResetJob(DailyChallengeService daily)
    {
        _daily = daily;
    }

    protected override TimeSpan Interval => TimeSpan.FromMinutes(1);

    protected override async Task RunOnceAsync(CancellationToken ct)
    {
        var today = PuzzleService.LocalDate();
        if (_readyFor == today) return;
        var d = await _daily.GetOrCreateDailyAsync(today);
        _readyFor = today;
        Console.WriteLine($"Daily challenge ready for {d.Date} ({d.Type})");
    }
}
