// View models for F9 Personalized Quiz Recommendations (Farin).
namespace BrainBattle.ViewModels;

public record CategoryAccuracy(string CategoryId, int Answered, int Correct, int Accuracy);

public class RecommendationSection
{
    public string Key { get; set; }
    public string Title { get; set; }
    public string Reason { get; set; }
    public List<QuizSummary> Quizzes { get; set; } = new();
}

public class WeakCategory
{
    public string CategoryId { get; set; }
    public string Name { get; set; }
    public int Accuracy { get; set; }
}

public class RecommendationViewModel
{
    public bool HasHistory { get; set; }
    public List<WeakCategory> WeakCategories { get; set; } = new();
    public List<RecommendationSection> Sections { get; set; } = new();
}
