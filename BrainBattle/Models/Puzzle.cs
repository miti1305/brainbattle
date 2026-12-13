// MODEL (F6 Farin): a generated puzzle. The solution is never sent to the browser
// (only when the player gives up).
using BrainBattle.Core;
using MongoDB.Bson;

namespace BrainBattle.Models;

public class Puzzle : Entity
{
    public static readonly string[] Types = { "sudoku", "wordsearch", "crossword" };

    public string Type { get; set; }                  // sudoku | wordsearch | crossword
    public string Difficulty { get; set; } = "medium";
    public BsonDocument Data { get; set; }            // what the player sees
    public BsonDocument Solution { get; set; }        // never sent to the client
    public BsonDocument InitialState { get; set; }
    public int MaxHints { get; set; } = 3;
    public bool IsDaily { get; set; }
}
