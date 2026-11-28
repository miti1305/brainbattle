// View models and form models for F4 Private Game Rooms (Abrar).
using BrainBattle.Models;

namespace BrainBattle.ViewModels;

// Form fields of the room settings (create room and "Save settings").
public class RoomSettingsForm
{
    public string Category { get; set; } = "";   // "" = mixed
    public string Difficulty { get; set; } = ""; // "" = any
    public int QuestionCount { get; set; } = 10;
    public int QuestionTime { get; set; } = 15;
    public int MaxPlayers { get; set; } = 4;
}

// Model of the shared settings fields partial (Views/Rooms/_SettingsFields.cshtml).
public class RoomSettingsFieldsModel
{
    public RoomSettingsForm Form { get; set; }
    public List<Category> Categories { get; set; } = new();

    public RoomSettingsFieldsModel(RoomSettingsForm form, List<Category> categories)
    {
        Form = form;
        Categories = categories;
    }
}

public class RoomsIndexViewModel
{
    public List<Category> Categories { get; set; } = new();
    public RoomSettingsForm Settings { get; set; } = new();
}

public class LobbyViewModel
{
    public GameRoom Room { get; set; }
    public string CategoryName { get; set; } // null = mixed
    public List<Category> Categories { get; set; } = new();
    public string MeId { get; set; }

    public bool IsHost => Room.Host == MeId;
    public bool IsMember => Room.Players.Any(p => p.User == MeId);

    public RoomSettingsForm Form => new()
    {
        Category = Room.Settings.Category ?? "",
        Difficulty = Room.Settings.Difficulty ?? "",
        QuestionCount = Room.Settings.QuestionCount,
        QuestionTime = Room.Settings.QuestionTime,
        MaxPlayers = Room.MaxPlayers,
    };
}
