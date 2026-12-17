using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using TpEvals.Evals.Runner;

namespace TpEvals.Evals.Judge;

/// <summary>Un évaluateur de Phoenix : son prompt d'origine et ses deux étiquettes.</summary>
public sealed record PhoenixEvaluator(string Name, string Template, string GoodLabel, string BadLabel)
{
    public static async Task<PhoenixEvaluator[]> LoadAsync(string promptsDir) =>
    [
        new("hallucination", await File.ReadAllTextAsync(Path.Combine(promptsDir, "hallucination.md")), "grounded", "hallucinated"),
        new("correctness", await File.ReadAllTextAsync(Path.Combine(promptsDir, "correctness.md")), "correct", "incorrect"),
    ];

    public List<ChatMessage> BuildMessages(CaseResult c)
    {
        // Un seul passage : un « {{output}} » écrit dans une question ne doit pas être remplacé.
        var input = BuildInput(c);
        var prompt = Regex.Replace(Template, @"\{\{(input|output)\}\}", m => m.Groups[1].Value == "input" ? input : c.Answer);
        return
        [
            new(ChatRole.User, prompt.TrimEnd()),
            new(ChatRole.User,
                $$"""Answer only with a JSON object: {"explanation": "<two sentences maximum, in French>", "label": "{{GoodLabel}}" or "{{BadLabel}}"}"""),
        ];
    }

    /// <summary>Ce que l'assistant avait sous les yeux : documents et question, sans le prompt système ni la référence.</summary>
    public static string BuildInput(CaseResult c) =>
        $"Documents :\n\n{string.Join("\n\n", c.Chunks.Select(d => $"[{d.DocId}]\n{d.Text}"))}\n\nQuestion du client : {c.Question}";

    /// <summary>Note 1 si l'étiquette est favorable, 0 sinon. Toute autre étiquette est refusée.</summary>
    public JudgeVerdict Parse(string? raw)
    {
        int start = raw?.IndexOf('{') ?? -1, end = raw?.LastIndexOf('}') ?? -1;
        if (start < 0 || end <= start) throw new JudgeFormatException("aucun objet JSON");
        try
        {
            using var doc = JsonDocument.Parse(raw![start..(end + 1)]);
            var label = Text(doc.RootElement, "label").Trim().ToLowerInvariant();
            if (label != GoodLabel && label != BadLabel) throw new JudgeFormatException($"étiquette « {label} » inconnue");
            return new JudgeVerdict(label == GoodLabel ? 1 : 0, Text(doc.RootElement, "explanation").Trim());
        }
        catch (JsonException ex)
        {
            throw new JudgeFormatException($"JSON invalide ({ex.Message})");
        }
    }

    private static string Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
}
