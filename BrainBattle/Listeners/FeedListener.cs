// F14 (Mim): turns events from other features into feed items.
using BrainBattle.Core;
using BrainBattle.Services;

namespace BrainBattle.Listeners;

public class FeedListener : IEventListener
{
    private readonly FeedService _feed;

    public FeedListener(FeedService feed)
    {
        _feed = feed;
    }

    public void Register(EventBus bus)
    {
        bus.On(Events.MatchFinished, async d =>
        {
            var mode = d.Str("mode");
            if (mode == "casual") return;
            var players = d.List("players");
            foreach (var p in players.Where(x => x.Str("result") == "win"))
            {
                var others = string.Join(", ", players.Where(x => x.Str("userId") != p.Str("userId")).Select(x => x.Str("username")));
                await _feed.AddActivityAsync(p.Str("userId"), "match_won",
                    $"won a {mode} battle against {others} ({p.Int("score")} points)",
                    new Dictionary<string, object> { ["matchId"] = d.Str("matchId") });
            }
        });

        bus.On(Events.BadgeEarned, d =>
            _feed.AddActivityAsync(d.Str("userId"), "badge_earned", $"earned the badge \"{d.Str("badgeName")}\"",
                new Dictionary<string, object> { ["badgeKey"] = d.Str("badgeKey") }));

        bus.On(Events.QuizPublished, d =>
            _feed.AddActivityAsync(d.Str("authorId"), "quiz_published", $"published a new quiz: {d.Str("title")}",
                new Dictionary<string, object> { ["quizId"] = d.Str("quizId") }));

        bus.On(Events.PuzzleSolved, async d =>
        {
            var isDaily = d.Bool("isDaily");
            var difficulty = d.Str("difficulty");
            if (!isDaily && difficulty != "hard") return; // keep the feed interesting
            var what = isDaily ? "today's Daily Challenge" : $"a hard {d.Str("puzzleType")} puzzle";
            await _feed.AddActivityAsync(d.Str("userId"), "puzzle_solved", $"solved {what} ({d.Int("score")} points)",
                new Dictionary<string, object> { ["puzzleType"] = d.Str("puzzleType"), ["difficulty"] = difficulty });
        });

        bus.On(Events.TournamentFinished, d =>
            _feed.AddActivityAsync(d.Str("championId"), "tournament_won", $"won the tournament \"{d.Str("name")}\" 🏆",
                new Dictionary<string, object> { ["tournamentId"] = d.Str("tournamentId") }));
    }
}
