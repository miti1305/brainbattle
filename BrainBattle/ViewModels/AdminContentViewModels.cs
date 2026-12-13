// View models for F10 Category & Official Question Bank Management (Farin, admin only).
using BrainBattle.Models;

namespace BrainBattle.ViewModels;

public class CategoryRow
{
    public Category Category { get; set; }
    public int QuizCount { get; set; }
}

public class AdminCategoriesViewModel
{
    public List<CategoryRow> Rows { get; set; } = new();
}

public class QuestionBankViewModel
{
    public static readonly (string Key, string Label)[] Filters =
        { ("pending", "Waiting for approval"), ("official", "Official bank"), ("featured", "Featured"), ("all", "All published") };

    public string Filter { get; set; } = "pending";
    public string Q { get; set; }
    public List<QuizSummary> Quizzes { get; set; } = new();

    // The quiz opened on the right side (with answers) and the problems that block approval.
    public Quiz Review { get; set; }
    public QuizSummary ReviewInfo { get; set; }
    public List<string> Problems { get; set; } = new();

    public string Url(string reviewId = null) =>
        $"/admin/content?filter={Filter}&q={Uri.EscapeDataString(Q ?? "")}" + (reviewId == null ? "" : $"&review={reviewId}");
}
