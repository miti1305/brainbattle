// MODEL (F11 Mim): a tournament with its bracket (list of bracket matches).
using BrainBattle.Core;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace BrainBattle.Models;

public class Tournament : Entity
{
    public string Name { get; set; }
    public string Description { get; set; } = "";

    [BsonRepresentation(BsonType.ObjectId)]
    public string Organizer { get; set; }

    public string Format { get; set; } = "single"; // single | roundrobin

    [BsonRepresentation(BsonType.ObjectId)]
    public string Category { get; set; }

    public int MaxPlayers { get; set; } = 8;          // 2-32
    public DateTime RegDeadline { get; set; }
    public int MatchDeadlineHours { get; set; } = 24; // 1-168
    public string Status { get; set; } = "registration"; // registration | ongoing | finished | cancelled
    public List<TournamentParticipant> Participants { get; set; } = new();
    public List<BracketMatch> Matches { get; set; } = new();

    [BsonRepresentation(BsonType.ObjectId)]
    public string Champion { get; set; }
}

public class TournamentParticipant
{
    [BsonRepresentation(BsonType.ObjectId)]
    public string User { get; set; }

    public string Username { get; set; }
}

public class BracketMatch
{
    public int Round { get; set; }
    public int Slot { get; set; }

    [BsonRepresentation(BsonType.ObjectId)]
    public string PlayerA { get; set; }

    [BsonRepresentation(BsonType.ObjectId)]
    public string PlayerB { get; set; }

    [BsonRepresentation(BsonType.ObjectId)]
    public string Winner { get; set; }

    public bool IsDraw { get; set; }                 // round robin only
    public string Status { get; set; } = "pending";  // pending | ready | live | done
    public bool IsBye { get; set; }

    [BsonRepresentation(BsonType.ObjectId)]
    public string Match { get; set; }                // F1 battle (Abrar)

    public DateTime? ReadyAt { get; set; }
    public int? ScoreA { get; set; }
    public int? ScoreB { get; set; }
}
