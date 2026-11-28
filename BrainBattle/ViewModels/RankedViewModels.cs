// View model for F2 Ranked queue (Abrar).
using BrainBattle.Models;

namespace BrainBattle.ViewModels;

public class RankedViewModel
{
    public PlayerRating Rating { get; set; }
    public List<Category> Categories { get; set; } = new();
    public bool InQueue { get; set; }
    public int WaitedSeconds { get; set; }
    public int RangeStep { get; set; } = 50;
}
