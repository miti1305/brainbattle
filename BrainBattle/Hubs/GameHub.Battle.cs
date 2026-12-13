// F1 / F2 (Abrar): live battle methods on the SignalR hub.
// React calls:   battle:join {matchId}, battle:answer {matchId, qIndex, choice}, battle:leave {matchId}
// Server sends:  battle:state, battle:starting, battle:question, battle:answered, battle:reveal,
//                battle:finished, battle:playerLeft, battle:cancelled
using System.Text.Json;
using BrainBattle.Core;
using BrainBattle.Services;
using Microsoft.AspNetCore.SignalR;

namespace BrainBattle.Hubs;

public partial class GameHub
{
    [HubMethodName("battle:join")]
    public async Task<object> BattleJoin(JsonElement data)
    {
        try
        {
            await Svc<BattleService>().JoinMatchAsync(Arg.Str(data, "matchId"), UserId, Context.ConnectionId);
            return new { ok = true };
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HubMethodName("battle:answer")]
    public async Task<object> BattleAnswer(JsonElement data)
    {
        try
        {
            return await Svc<BattleService>().SubmitAnswerAsync(
                Arg.Str(data, "matchId"), UserId, Arg.Int(data, "qIndex"), Arg.Int(data, "choice", -1));
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HubMethodName("battle:leave")]
    public async Task<object> BattleLeave(JsonElement data)
    {
        try
        {
            var matchId = Arg.Str(data, "matchId");
            await Svc<BattleService>().ForfeitAsync(matchId, UserId);
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"match:{matchId}");
            return new { ok = true };
        }
        catch (Exception ex) { return Fail(ex); }
    }
}
