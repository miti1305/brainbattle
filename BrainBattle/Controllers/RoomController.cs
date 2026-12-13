// CONTROLLER (F4 Abrar): Private Game Rooms with invite codes and custom settings.
// Pages:  GET /rooms          -> Views/Rooms/Index.cshtml (create a room or join with a code)
//         GET /rooms/{code}   -> Views/Rooms/Lobby.cshtml (players, settings, start; live with wwwroot/js/lobby.js)
// Forms:  POST /rooms/create, /rooms/join, /rooms/{code}/join|leave|settings|kick|start
// JSON:   GET /api/rooms/{code}
// Every change is pushed to the SignalR group "room:<CODE>" (lobby:update, lobby:started, lobby:kicked).
using BrainBattle.Core;
using BrainBattle.Models;
using BrainBattle.Services;
using BrainBattle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace BrainBattle.Controllers;

[Authorize]
public class RoomController : AppController
{
    private readonly BattleService _battles;
    private readonly RealtimeService _realtime;

    public RoomController(BattleService battles, RealtimeService realtime)
    {
        _battles = battles;
        _realtime = realtime;
    }

    private IMongoCollection<GameRoom> Rooms => Db.Collection<GameRoom>("gamerooms");

    private async Task Broadcast(GameRoom room) =>
        await _realtime.ToGroup($"room:{room.Code}", "lobby:update", await RoomView.BuildAsync(Db, room));

    private async Task<GameRoom> LoadRoomAsync(string code)
    {
        var upper = (code ?? "").Trim().ToUpperInvariant();
        var room = await Rooms.Find(r => r.Code == upper).FirstOrDefaultAsync();
        if (room == null) throw new HttpError(404, "Room not found. Check the code.");
        if (room.Status == "closed" || room.ExpiresAt < DateTime.UtcNow) throw new HttpError(410, "This room has expired");
        return room;
    }

    private Task SaveAsync(GameRoom room)
    {
        room.UpdatedAt = DateTime.UtcNow;
        return Rooms.ReplaceOneAsync(r => r.Id == room.Id, room);
    }

    // Copies the allowed settings from the form. An empty category means mixed.
    private static void ApplySettings(RoomSettings s, RoomSettingsForm f)
    {
        s.Category = Ids.IsValid(f.Category) ? f.Category : null;
        if (f.QuestionCount > 0) s.QuestionCount = Math.Clamp(f.QuestionCount, 3, 20);
        if (f.QuestionTime > 0) s.QuestionTime = Math.Clamp(f.QuestionTime, 5, 60);
        var difficulty = f.Difficulty ?? "";
        if (difficulty != "" && !Quiz.Difficulties.Contains(difficulty)) throw new HttpError(400, "Unknown difficulty");
        s.Difficulty = difficulty;
    }

    // GET /rooms
    [HttpGet("/rooms")]
    public async Task<IActionResult> Index() =>
        Page("Rooms/Index", new RoomsIndexViewModel { Categories = await Category.AllAsync(Db) });

    // POST /rooms/create
    [HttpPost("/rooms/create")]
    public async Task<IActionResult> Create(RoomSettingsForm form)
    {
        var room = new GameRoom
        {
            Code = await GameRoom.UniqueCodeAsync(Db),
            Host = MeId,
            MaxPlayers = Math.Clamp(form.MaxPlayers <= 0 ? 4 : form.MaxPlayers, 2, 4),
            Players = new List<RoomPlayer> { new() { User = MeId, Username = CurrentUser.Username } },
        };
        ApplySettings(room.Settings, form);
        room.Stamp();
        await Rooms.InsertOneAsync(room);
        return Redirect($"/rooms/{room.Code}");
    }

    // POST /rooms/join  (code typed on the rooms page)
    [HttpPost("/rooms/join")]
    public Task<IActionResult> JoinWithCode(string code) => Join(code);

    // GET /rooms/{code}
    [HttpGet("/rooms/{code}")]
    public async Task<IActionResult> Lobby(string code)
    {
        var room = await LoadRoomAsync(code);
        var view = new LobbyViewModel { Room = room, MeId = MeId, Categories = await Category.AllAsync(Db) };
        view.CategoryName = view.Categories.FirstOrDefault(c => c.Id == room.Settings.Category)?.Name;
        return Page("Rooms/Lobby", view);
    }

    // GET /api/rooms/{code}
    [HttpGet("/api/rooms/{code}")]
    public async Task<IActionResult> GetRoom(string code) =>
        Ok(new { room = await RoomView.BuildAsync(Db, await LoadRoomAsync(code)) });

    // POST /rooms/{code}/join
    [HttpPost("/rooms/{code}/join")]
    public async Task<IActionResult> Join(string code)
    {
        var room = await LoadRoomAsync(code);
        if (!room.Players.Any(p => p.User == MeId))
        {
            if (room.Status != "open") throw new HttpError(400, "The game has already started");
            if (room.Players.Count >= room.MaxPlayers) throw new HttpError(400, "Room is full");
            room.Players.Add(new RoomPlayer { User = MeId, Username = CurrentUser.Username });
            await SaveAsync(room);
            await Broadcast(room);
        }
        return Redirect($"/rooms/{room.Code}");
    }

    // POST /rooms/{code}/leave
    [HttpPost("/rooms/{code}/leave")]
    public async Task<IActionResult> Leave(string code)
    {
        var room = await LoadRoomAsync(code);
        room.Players = room.Players.Where(p => p.User != MeId).ToList();
        if (room.Players.Count == 0) room.Status = "closed"; // room closes when empty
        else if (room.Host == MeId) room.Host = room.Players[0].User; // pass host to the next player
        await SaveAsync(room);
        await Broadcast(room);
        return Redirect("/rooms");
    }

    // POST /rooms/{code}/settings  (host only)
    [HttpPost("/rooms/{code}/settings")]
    public async Task<IActionResult> UpdateSettings(string code, RoomSettingsForm form)
    {
        var room = await LoadRoomAsync(code);
        if (room.Host != MeId) throw new HttpError(403, "Only the host can change settings");
        if (room.Status != "open") throw new HttpError(400, "Game already started");
        ApplySettings(room.Settings, form);
        if (form.MaxPlayers > 0) room.MaxPlayers = Math.Clamp(Math.Max(form.MaxPlayers, room.Players.Count), 2, 4);
        await SaveAsync(room);
        await Broadcast(room);
        return Done("Settings saved", $"/rooms/{room.Code}");
    }

    // POST /rooms/{code}/kick  (host only)
    [HttpPost("/rooms/{code}/kick")]
    public async Task<IActionResult> KickPlayer(string code, string userId)
    {
        var room = await LoadRoomAsync(code);
        if (room.Host != MeId) throw new HttpError(403, "Only the host can remove players");
        if (userId == MeId) throw new HttpError(400, "You cannot remove yourself");
        room.Players = room.Players.Where(p => p.User != userId).ToList();
        await SaveAsync(room);
        if (!string.IsNullOrEmpty(userId)) await _realtime.ToUser(userId, "lobby:kicked", new { code = room.Code });
        await Broadcast(room);
        return Redirect($"/rooms/{room.Code}");
    }

    // POST /rooms/{code}/start  (host only) - creates the F1 battle and sends everyone to it
    [HttpPost("/rooms/{code}/start")]
    public async Task<IActionResult> StartGame(string code)
    {
        var room = await LoadRoomAsync(code);
        if (room.Host != MeId) throw new HttpError(403, "Only the host can start the game");
        if (room.Status != "open") throw new HttpError(400, "Game already started");
        if (room.Players.Count < 2) throw new HttpError(400, "At least 2 players are needed");

        var match = await _battles.CreateMatchAsync(new CreateMatchOptions
        {
            UserIds = room.Players.Select(p => p.User).ToList(),
            Mode = "private",
            CategoryId = room.Settings.Category,
            Difficulty = string.IsNullOrEmpty(room.Settings.Difficulty) ? null : room.Settings.Difficulty,
            QuestionCount = room.Settings.QuestionCount,
            QuestionTime = room.Settings.QuestionTime,
            RoomId = room.Id,
        });
        room.Status = "playing";
        room.Match = match.Id;
        await SaveAsync(room);
        await _realtime.ToGroup($"room:{room.Code}", "lobby:started", new { matchId = match.Id });
        return Redirect($"/battle/{match.Id}");
    }
}
