// F11 (Mim): when a tournament battle (F1, Abrar) finishes, advance the bracket.
using BrainBattle.Core;
using BrainBattle.Services;

namespace BrainBattle.Listeners;

public class TournamentListener : IEventListener
{
    private readonly TournamentService _tournaments;

    public TournamentListener(TournamentService tournaments)
    {
        _tournaments = tournaments;
    }

    public void Register(EventBus bus)
    {
        bus.On(Events.MatchFinished, async data =>
        {
            if (data.Str("tournamentId") == null) return;
            try
            {
                await _tournaments.HandleMatchFinishedAsync(data);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Tournament update failed: {ex.Message}");
            }
        });
    }
}
