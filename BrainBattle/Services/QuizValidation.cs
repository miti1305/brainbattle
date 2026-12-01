// F8 (Farin): quiz/question validation and CSV import. Pure functions, unit tested.
using System.Text;
using System.Text.RegularExpressions;
using BrainBattle.Models;

namespace BrainBattle.Services;

public record CsvRowError(int Row, string Message);

public static class QuizValidation
{
    public static readonly string[] Types = { "mcq", "truefalse", "image" };
    public static readonly string[] CsvColumns = { "text", "type", "optionA", "optionB", "optionC", "optionD", "correct", "explanation", "imageUrl" };

    /// Returns a list of problems with one question (empty list = valid).
    public static List<string> ValidateQuestion(Question q)
    {
        var errors = new List<string>();
        if (q == null) return new List<string> { "Question is empty" };
        if (string.IsNullOrWhiteSpace(q.Text)) errors.Add("question text is missing");
        var type = string.IsNullOrEmpty(q.Type) ? "mcq" : q.Type;
        if (!Types.Contains(type)) errors.Add($"type must be one of {string.Join(", ", Types)}");
        var options = q.Options ?? new List<string>();
        if (type == "truefalse")
        {
            if (options.Count != 2) errors.Add("true/false questions need exactly 2 options");
        }
        else if (options.Count < 2 || options.Count > 6)
        {
            errors.Add("needs 2 to 6 options");
        }
        if (options.Any(o => string.IsNullOrWhiteSpace(o))) errors.Add("an option is empty");
        if (q.CorrectIndex < 0 || q.CorrectIndex >= options.Count) errors.Add("correct answer is not one of the options");
        if (type == "image" && string.IsNullOrEmpty(q.ImageUrl)) errors.Add("image questions need an image URL");
        return errors;
    }

    /// Returns all problems that block publishing.
    public static List<string> ValidateQuiz(Quiz quiz)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(quiz.Title)) errors.Add("Title is missing");
        if (string.IsNullOrEmpty(quiz.Category)) errors.Add("Category is missing");
        if (quiz.Questions == null || quiz.Questions.Count == 0) errors.Add("Add at least one question");
        var i = 0;
        foreach (var q in quiz.Questions ?? new List<Question>())
        {
            i++;
            foreach (var e in ValidateQuestion(q)) errors.Add($"Question {i}: {e}");
        }
        return errors;
    }

    /// Minimal CSV parser: handles quotes, commas and new lines inside quotes.
    public static List<List<string>> ParseCsv(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var s = (text ?? "").TrimStart('﻿');
        for (var i = 0; i < s.Length; i++)
        {
            var ch = s[i];
            if (inQuotes)
            {
                if (ch == '"' && i + 1 < s.Length && s[i + 1] == '"') { field.Append('"'); i++; }
                else if (ch == '"') inQuotes = false;
                else field.Append(ch);
            }
            else if (ch == '"') inQuotes = true;
            else if (ch == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (ch == '\n' || ch == '\r')
            {
                if (ch == '\r' && i + 1 < s.Length && s[i + 1] == '\n') i++;
                row.Add(field.ToString());
                rows.Add(row);
                row = new List<string>();
                field.Clear();
            }
            else field.Append(ch);
        }
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }
        return rows.Where(r => r.Any(cell => cell.Trim() != "")).ToList();
    }

    /// CSV -> questions. Expected header: text,type,optionA,optionB,optionC,optionD,correct,explanation,imageUrl
    /// correct = A/B/C/D or 1/2/3/4 (true/false questions also accept True/False).
    public static (List<Question> Questions, List<CsvRowError> Errors) QuestionsFromCsv(string text)
    {
        var rows = ParseCsv(text);
        var errors = new List<CsvRowError>();
        var questions = new List<Question>();
        if (rows.Count < 2)
            return (questions, new List<CsvRowError> { new(1, "The file needs a header row and at least one question row") });

        var header = rows[0].Select(h => h.Trim()).ToList();
        var missing = new[] { "text", "optionA", "optionB", "correct" }.Where(c => !header.Contains(c)).ToList();
        if (missing.Count > 0)
            return (questions, new List<CsvRowError> { new(1, $"Missing columns: {string.Join(", ", missing)}. Expected: {string.Join(",", CsvColumns)}") });

        string Col(List<string> r, string name)
        {
            var idx = header.IndexOf(name);
            return idx >= 0 && idx < r.Count ? (r[idx] ?? "").Trim() : "";
        }

        for (var i = 1; i < rows.Count; i++)
        {
            var r = rows[i];
            var rowNumber = i + 1;
            var typeText = Col(r, "type");
            var type = (typeText == "" ? "mcq" : typeText).ToLowerInvariant();
            var options = new[] { "optionA", "optionB", "optionC", "optionD" }.Select(k => Col(r, k)).Where(o => o != "").ToList();
            var correct = Col(r, "correct").ToUpperInvariant();
            if (type == "truefalse")
            {
                options = new List<string> { "True", "False" };
                if (correct == "TRUE") correct = "A";
                if (correct == "FALSE") correct = "B";
            }
            var correctIndex = -1;
            if (Regex.IsMatch(correct, "^[A-F]$")) correctIndex = correct[0] - 'A';
            else if (Regex.IsMatch(correct, "^[1-6]$")) correctIndex = int.Parse(correct) - 1;

            var q = new Question
            {
                Text = Col(r, "text"), Type = type, Options = options, CorrectIndex = correctIndex,
                Explanation = Col(r, "explanation"), ImageUrl = Col(r, "imageUrl"),
            };
            var problems = ValidateQuestion(q);
            if (problems.Count > 0) errors.Add(new CsvRowError(rowNumber, string.Join("; ", problems)));
            else questions.Add(q);
        }
        return (questions, errors);
    }
}
