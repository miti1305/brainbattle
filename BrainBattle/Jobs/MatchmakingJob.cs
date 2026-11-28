// F2 (Abrar): every 5 seconds, pair queued players by rating.
using BrainBattle.Core;
using BrainBattle.Services;

namespace BrainBattle.Jobs;

public class MatchmakingJob : ScheduledJob
{
    private readonly MatchmakingService _matchmaking;

    public MatchmakingJob(MatchmakingService matchmaking)
    {
        _matchmaking = matchmaking;
    }

    protected override TimeSpan Interval => TimeSpan.FromSeconds(5);

    protected override Task RunOnceAsync(CancellationToken ct) => _matchmaking.RunMatchmakingAsync();
}
