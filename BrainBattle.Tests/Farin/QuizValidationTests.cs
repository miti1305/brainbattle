// Unit tests for F8 (Farin): publishing rules and CSV import.
// Run from the repo root: dotnet test BrainBattle.Tests
using BrainBattle.Models;
using BrainBattle.Services;
using Xunit;

namespace BrainBattle.Tests.Farin;

public class QuizValidationTests
{
    [Fact]
    public void Incomplete_quiz_cannot_be_published()
    {
        var quiz = new Quiz
        {
            Title = "T",
            Category = "c",
            Questions = new List<Question> { new() { Text = "", Options = new List<string> { "a" }, CorrectIndex = 3 } },
        };
        Assert.NotEmpty(QuizValidation.ValidateQuiz(quiz));
    }

    [Fact]
    public void Complete_quiz_has_no_problems()
    {
        var quiz = new Quiz
        {
            Title = "Capitals",
            Category = "c",
            Questions = new List<Question> { new() { Text = "Capital of Japan?", Options = new List<string> { "Osaka", "Tokyo" }, CorrectIndex = 1 } },
        };
        Assert.Empty(QuizValidation.ValidateQuiz(quiz));
    }

    [Fact]
    public void Malformed_csv_gives_row_level_errors()
    {
        var csv = "text,type,optionA,optionB,optionC,optionD,correct\nGood?,mcq,yes,no,,,A\nBad,mcq,only,,,,A\n";
        var (questions, errors) = QuizValidation.QuestionsFromCsv(csv);
        Assert.Single(questions);
        Assert.Single(errors);
        Assert.Equal(3, errors[0].Row);
        Assert.Contains("options", errors[0].Message);
    }

    [Fact]
    public void Csv_true_false_rows_are_understood()
    {
        var csv = "text,type,optionA,optionB,correct\n\"The sun is a star\",truefalse,,,True\n";
        var (questions, errors) = QuizValidation.QuestionsFromCsv(csv);
        Assert.Empty(errors);
        Assert.Equal(new[] { "True", "False" }, questions[0].Options);
        Assert.Equal(0, questions[0].CorrectIndex);
    }
}
