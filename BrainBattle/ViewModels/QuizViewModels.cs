// View models for F8 Quiz Authoring & Publishing (Farin).
using BrainBattle.Models;

namespace BrainBattle.ViewModels;

// One row in "My quizzes" or "Browse".
public class QuizSummary
{
    public string Id { get; set; }
    public string Title { get; set; }
    public string Description { get; set; }
    public string CategoryName { get; set; }
    public string Difficulty { get; set; }
    public string Status { get; set; }
    public bool IsOfficial { get; set; }
    public bool IsFeatured { get; set; }
    public int PlayCount { get; set; }
    public string AuthorName { get; set; }
    public int QuestionCount { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class QuizListViewModel
{
    public string Tab { get; set; } = "mine"; // mine | browse
    public List<QuizSummary> Mine { get; set; } = new();
    public List<QuizSummary> Browse { get; set; } = new();
    public List<Category> Categories { get; set; } = new();
    public string Q { get; set; }
    public string Category { get; set; }
    public string Difficulty { get; set; }
}

public class QuizEditViewModel
{
    public Quiz Quiz { get; set; } // null = new quiz
    public List<Category> Categories { get; set; } = new();
}

public class QuizDetailsViewModel
{
    public Quiz Quiz { get; set; }
    public string CategoryName { get; set; }
    public string AuthorName { get; set; }
    public bool CanEdit { get; set; }
}
