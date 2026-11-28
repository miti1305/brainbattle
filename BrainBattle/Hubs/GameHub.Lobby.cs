// F4 (Abrar): players on the lobby page subscribe to live updates of their room.
// The lobby page (wwwroot/js/lobby.js) calls:  lobby:subscribe {code}, lobby:unsubscribe {code}
// Server sends (from RoomController / BattleService): lobby:update, lobby:started, lobby:kicked
using System.Text.Json;
using BrainBattle.Core;
using Microsoft.AspNetCore.SignalR;

namespace BrainBattle.Hubs;

public partial class GameHub
{
    [HubMethodName("lobby:subscribe")]
    public async Task LobbySubscribe(JsonElement data)
    {
        var code = Arg.Str(data, "code");
        if (!string.IsNullOrEmpty(code)) await Groups.AddToGroupAsync(Context.ConnectionId, $"room:{code.ToUpperInvariant()}");
    }

    [HubMethodName("lobby:unsubscribe")]
    public async Task LobbyUnsubscribe(JsonElement data)
    {
        var code = Arg.Str(data, "code");
        if (!string.IsNullOrEmpty(code)) await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"room:{code.ToUpperInvariant()}");
    }
}
