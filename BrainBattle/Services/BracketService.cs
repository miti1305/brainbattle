// F11 (Mim): bracket generation and advancement. Pure functions (no database), unit tested.
// A bracket is a flat list of BracketMatch: { Round, Slot, PlayerA, PlayerB, Winner, Status, IsBye, IsDraw }.
using BrainBattle.Models;

namespace BrainBattle.Services;

public class Standing
{
    public string UserId { get; set; }
    public int Played { get; set; }
    public int Wins { get; set; }
    public int Draws { get; set; }
    public int Losses { get; set; }
    public int Points { get; set; }
}

public static class BracketService
{
    // `rand` returns a number in [0, 1) like JavaScript's Math.random (tests pass a fixed value).
    public static List<T> Shuffle<T>(IEnumerable<T> list, Func<double> rand = null)
    {
        rand ??= Random.Shared.NextDouble;
        var a = list.ToList();
        for (var i = a.Count - 1; i > 0; i--)
        {
            var j = (int)Math.Floor(rand() * (i + 1));
            (a[i], a[j]) = (a[j], a[i]);
        }
        return a;
    }

    public static int NextPowerOfTwo(int n) => (int)Math.Pow(2, Math.Ceiling(Math.Log2(Math.Max(2, n))));

    private static int FindIndex(List<BracketMatch> bracket, int round, int slot) =>
        bracket.FindIndex(m => m.Round == round && m.Slot == slot);

    /// Single elimination with byes. Every player gets at most one bye, and byes never meet each other.
    public static List<BracketMatch> GenerateSingleElimination(IList<string> playerIds, Func<double> rand = null)
    {
        if (playerIds.Count < 2) throw new ArgumentException("At least 2 players are needed");
        var players = Shuffle(playerIds, rand);
        var size = NextPowerOfTwo(players.Count);
        var rounds = (int)Math.Log2(size);
        var half = size / 2;
        var bracket = new List<BracketMatch>();
        for (var r = 1; r <= rounds; r++)
        {
            var count = size / (int)Math.Pow(2, r);
            for (var s = 0; s < count; s++) bracket.Add(new BracketMatch { Round = r, Slot = s });
        }
        for (var s = 0; s < half; s++)
        {
            var m = bracket[FindIndex(bracket, 1, s)];
            m.PlayerA = players[s];
            m.PlayerB = s + half < players.Count ? players[s + half] : null;
            if (m.PlayerB == null)
            {
                m.IsBye = true;
                m.Winner = m.PlayerA;
                m.Status = "done";
            }
            else
            {
                m.Status = "ready";
            }
        }
        // Byes move their player into round 2 straight away.
        foreach (var m in bracket.Where(x => x.Round == 1 && x.IsBye).ToList()) PlaceWinner(bracket, m);
        return bracket;
    }

    // Puts the winner of `m` into the next round and marks that match ready if both players are known.
    public static BracketMatch PlaceWinner(List<BracketMatch> bracket, BracketMatch m)
    {
        var idx = FindIndex(bracket, m.Round + 1, m.Slot / 2);
        if (idx < 0) return null;
        var next = bracket[idx];
        if (m.Slot % 2 == 0) next.PlayerA = m.Winner;
        else next.PlayerB = m.Winner;
        if (next.PlayerA != null && next.PlayerB != null && next.Status == "pending") next.Status = "ready";
        return next;
    }

    /// Round robin: everyone plays everyone once (circle method).
    public static List<BracketMatch> GenerateRoundRobin(IList<string> playerIds, Func<double> rand = null)
    {
        if (playerIds.Count < 2) throw new ArgumentException("At least 2 players are needed");
        var players = Shuffle(playerIds, rand);
        if (players.Count % 2 == 1) players.Add(null); // null = rest this round
        var n = players.Count;
        var bracket = new List<BracketMatch>();
        var list = players.ToList();
        for (var r = 1; r < n; r++)
        {
            for (var i = 0; i < n / 2; i++)
            {
                var a = list[i];
                var b = list[n - 1 - i];
                if (a != null && b != null)
                    bracket.Add(new BracketMatch { Round = r, Slot = i, PlayerA = a, PlayerB = b, Status = "ready" });
            }
            // rotate all but the first
            var rotated = new List<string> { list[0], list[n - 1] };
            rotated.AddRange(list.Skip(1).Take(n - 2));
            list = rotated;
        }
        return bracket;
    }

    /// Points: win 3, draw 1. Sorted by points, then wins.
    public static List<Standing> RoundRobinStandings(List<BracketMatch> bracket, IEnumerable<string> playerIds)
    {
        var table = new Dictionary<string, Standing>();
        var order = new List<Standing>();
        foreach (var id in playerIds)
        {
            if (table.ContainsKey(id)) continue;
            var s = new Standing { UserId = id };
            table[id] = s;
            order.Add(s);
        }
        foreach (var m in bracket)
        {
            if (m.Status != "done" || m.PlayerA == null || m.PlayerB == null) continue;
            if (!table.TryGetValue(m.PlayerA, out var a) || !table.TryGetValue(m.PlayerB, out var b)) continue;
            a.Played++;
            b.Played++;
            if (m.IsDraw)
            {
                a.Draws++; b.Draws++;
                a.Points++; b.Points++;
            }
            else
            {
                var winA = m.Winner == m.PlayerA;
                (winA ? a : b).Wins++;
                (winA ? b : a).Losses++;
                (winA ? a : b).Points += 3;
            }
        }
        // stable sort, like JavaScript's Array.sort
        return order.OrderByDescending(x => x.Points).ThenByDescending(x => x.Wins).ToList();
    }

    public class ResultInput
    {
        public string WinnerId { get; set; }
        public bool IsDraw { get; set; }
        public int? ScoreA { get; set; }
        public int? ScoreB { get; set; }
    }

    /// Records a result. For single elimination a draw is not allowed (players must replay).
    public static (List<int> NewlyReady, string ChampionId) RecordResult(
        string format, List<BracketMatch> bracket, int index, ResultInput result, IEnumerable<string> playerIds = null)
    {
        var m = index >= 0 && index < bracket.Count ? bracket[index] : null;
        if (m == null || m.Status == "done") throw new ArgumentException("This bracket match is already finished");
        if (!result.IsDraw && (result.WinnerId == null || (result.WinnerId != m.PlayerA && result.WinnerId != m.PlayerB)))
            throw new ArgumentException("Winner must be one of the two players");
        if (result.IsDraw && format == "single") throw new ArgumentException("Single elimination matches cannot end in a draw");

        m.Status = "done";
        m.IsDraw = result.IsDraw;
        m.Winner = result.IsDraw ? null : result.WinnerId;
        if (result.ScoreA.HasValue) m.ScoreA = result.ScoreA;
        if (result.ScoreB.HasValue) m.ScoreB = result.ScoreB;

        var newlyReady = new List<int>();
        string championId = null;
        if (format == "single")
        {
            var next = PlaceWinner(bracket, m);
            if (next != null && next.Status == "ready") newlyReady.Add(bracket.IndexOf(next));
            var lastRound = bracket.Max(x => x.Round);
            if (m.Round == lastRound) championId = m.Winner;
        }
        else if (bracket.All(x => x.Status == "done"))
        {
            championId = RoundRobinStandings(bracket, playerIds ?? Enumerable.Empty<string>()).FirstOrDefault()?.UserId;
        }
        return (newlyReady, championId);
    }
}
