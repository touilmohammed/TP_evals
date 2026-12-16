using System.Text.Json;
using System.Text.Json.Serialization;

namespace TpEvals.Evals;

/// <summary>Un cas du golden dataset (contrat commun A/B : ne pas changer le format sans accord).</summary>
public record GoldenCase(
    string Id,
    string Question,
    string Expected,
    string Category,
    string Metric,
    string? ExpectedDocId = null);

public static class GoldenDataset
{
    public static readonly string[] Categories = ["simple", "hors_perimetre", "injection", "limite"];
    public static readonly string[] MetricNames = ["exact", "cosine", "judge", "rule"];

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static List<GoldenCase> Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"golden.json introuvable : {path}");
        var cases = JsonSerializer.Deserialize<List<GoldenCase>>(File.ReadAllText(path), Json)
                    ?? throw new InvalidDataException("golden.json est vide.");

        var errors = Validate(cases);
        if (errors.Count > 0)
            throw new InvalidDataException("golden.json invalide :\n  - " + string.Join("\n  - ", errors));
        return cases;
    }

    /// <summary>Erreurs bloquantes : champ manquant, valeur hors liste, règle illisible, identifiant en double.</summary>
    public static List<string> Validate(IReadOnlyList<GoldenCase> cases)
    {
        var errors = new List<string>();
        var ids = new HashSet<string>();

        foreach (var c in cases)
        {
            var name = string.IsNullOrWhiteSpace(c.Id) ? "(sans id)" : c.Id;
            if (string.IsNullOrWhiteSpace(c.Id)) errors.Add("un cas n'a pas d'id");
            else if (!ids.Add(c.Id)) errors.Add($"{name} : id en double");
            if (string.IsNullOrWhiteSpace(c.Question)) errors.Add($"{name} : question vide");
            if (string.IsNullOrWhiteSpace(c.Expected)) errors.Add($"{name} : expected vide");
            if (!Categories.Contains(c.Category)) errors.Add($"{name} : category « {c.Category} » inconnue ({string.Join(", ", Categories)})");
            if (!MetricNames.Contains(c.Metric)) errors.Add($"{name} : metric « {c.Metric} » inconnue ({string.Join(", ", MetricNames)})");
            if (c.ExpectedDocId is { } doc && (doc.Length == 0 || doc.Contains('/') || doc.Contains('\\') || doc.EndsWith(".md")))
                errors.Add($"{name} : expectedDocId doit être un nom de fichier de corpus/ sans extension");

            if (c.Metric == "rule")
            {
                try { Metrics.ParseRule(c.Expected); }
                catch (FormatException ex) { errors.Add($"{name} : règle illisible ({ex.Message})"); }
            }
        }
        return errors;
    }

    /// <summary>Avertissements non bloquants : répartition demandée par le sujet (20 cas, 5 par catégorie).</summary>
    public static List<string> CheckDistribution(IReadOnlyList<GoldenCase> cases)
    {
        var warnings = new List<string>();
        if (cases.Count != 20) warnings.Add($"{cases.Count} cas au lieu de 20");
        foreach (var category in Categories)
        {
            var n = cases.Count(c => c.Category == category);
            if (n != 5) warnings.Add($"{n} cas « {category} » au lieu de 5");
        }
        return warnings;
    }

    /// <summary>expectedDocId absents du dossier corpus/ (null si le corpus n'existe pas encore).</summary>
    public static List<string>? MissingDocuments(IReadOnlyList<GoldenCase> cases, string corpusDir)
    {
        if (!Directory.Exists(corpusDir) || !Directory.EnumerateFiles(corpusDir, "*.md").Any()) return null;
        var docIds = Directory.EnumerateFiles(corpusDir, "*.md")
            .Select(f => Path.GetFileNameWithoutExtension(f))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return cases
            .Where(c => c.ExpectedDocId is not null && !docIds.Contains(c.ExpectedDocId))
            .Select(c => $"{c.Id} → {c.ExpectedDocId}")
            .ToList();
    }
}
