using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TpEvals.Evals.Runner;

public record ChunkInfo(string DocId, double Score, string Text);

/// <summary>Tout ce qu'on sait d'un cas après un run : de quoi relire, recalculer et diagnostiquer sans relancer.</summary>
public sealed class CaseResult
{
    public string Id { get; set; } = "";
    public string Category { get; set; } = "";
    public string Metric { get; set; } = "";
    public string Question { get; set; } = "";
    public string Expected { get; set; } = "";
    public string? ExpectedDocId { get; set; }

    public string Answer { get; set; } = "";
    public string AnswerVersion { get; set; } = "";
    public List<ChunkInfo> Chunks { get; set; } = [];
    public long LatencyMs { get; set; }

    /// <summary>Rang du document attendu parmi les chunks (0 = absent), null si le cas n'attend pas de document.</summary>
    public int? RetrievalRank { get; set; }
    /// <summary>La réponse cite le document attendu ; null si le cas n'attend pas de document.</summary>
    public bool? Cited { get; set; }

    /// <summary>Score normalisé entre 0 et 1 (null = non évalué).</summary>
    public double? Score { get; set; }
    /// <summary>Valeur native : 0/1 pour exact et rule, cosinus brut, ou note moyenne du juge sur 5.</summary>
    public double? Raw { get; set; }
    public bool? Passed { get; set; }
    public string Detail { get; set; } = "";

    public List<int> JudgeScores { get; set; } = [];
    public List<string> JudgeJustifications { get; set; } = [];

    public string? Error { get; set; }

    public bool Evaluated => Score is not null;
}

public sealed class RunResult
{
    public string Label { get; set; } = "";
    public string Version { get; set; } = "";
    public string Assistant { get; set; } = "";
    public string? JudgeId { get; set; }
    public int JudgePasses { get; set; }
    public double CosineThreshold { get; set; }
    public double JudgePassScore { get; set; }
    public bool EmbedderAvailable { get; set; }
    public DateTime StartedAt { get; set; }
    public List<string> Warnings { get; set; } = [];
    public List<CaseResult> Cases { get; set; } = [];

    public bool IsFake => Assistant == "fake";
}

/// <summary>Lecture et écriture des fichiers de résultats (commités : le rapport se relit sans relancer le runner).</summary>
public static class ResultFiles
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string JsonPath(string dir, string label) => Path.Combine(dir, $"results-{label}.json");
    public static string CsvPath(string dir, string label) => Path.Combine(dir, $"results-{label}.csv");

    public static void WriteJson(RunResult run, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(run, Json), new UTF8Encoding(false));
    }

    public static RunResult ReadJson(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"{Path.GetFileName(path)} introuvable : lancez d'abord « run » pour cette version.", path);
        return JsonSerializer.Deserialize<RunResult>(File.ReadAllText(path), Json)
               ?? throw new InvalidDataException($"{path} est vide.");
    }

    public static readonly string[] CsvColumns =
    [
        "version", "id", "category", "metric", "expected_doc_id", "score", "passed", "raw", "detail",
        "retrieval_rank", "cited", "judge_scores", "judge_model", "latency_ms", "retrieved_doc_ids",
        "question", "expected", "answer", "error",
    ];

    /// <summary>CSV standard (virgule, point décimal), UTF-8 avec BOM pour qu'Excel lise les accents.</summary>
    public static void WriteCsv(RunResult run, string path)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', CsvColumns));
        foreach (var c in run.Cases)
        {
            string[] row =
            [
                run.Version, c.Id, c.Category, c.Metric, c.ExpectedDocId ?? "",
                Num(c.Score), c.Passed is null ? "" : c.Passed.Value ? "1" : "0", Num(c.Raw), c.Detail,
                c.RetrievalRank?.ToString(CultureInfo.InvariantCulture) ?? "",
                c.Cited is null ? "" : c.Cited.Value ? "1" : "0",
                string.Join(';', c.JudgeScores), c.JudgeScores.Count > 0 ? run.JudgeId ?? "" : "",
                c.LatencyMs.ToString(CultureInfo.InvariantCulture),
                string.Join(';', c.Chunks.Select(ch => ch.DocId)),
                c.Question, c.Expected, c.Answer, c.Error ?? "",
            ];
            sb.AppendLine(string.Join(',', row.Select(Escape)));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    public static string Num(double? v) => v?.ToString("0.###", CultureInfo.InvariantCulture) ?? "";

    private static string Escape(string field) =>
        field.IndexOfAny([',', '"', '\n', '\r']) >= 0 || field != field.Trim()
            ? "\"" + field.Replace("\"", "\"\"") + "\""
            : field;
}
