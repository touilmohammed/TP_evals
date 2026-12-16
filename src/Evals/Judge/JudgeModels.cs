using System.Text.Json;
using TpEvals.Core;

namespace TpEvals.Evals.Judge;

/// <summary>Ce que le juge voit d'un cas. Il ne voit jamais la version du prompt (évaluation à l'aveugle).</summary>
public record JudgeInput(string Question, string Reference, string Answer, IReadOnlyList<RetrievedChunk> Context);

/// <summary>Note de 1 à 5 et justification, telles que renvoyées par le juge.</summary>
public record JudgeVerdict(int Score, string Justification);

public interface IJudge
{
    /// <summary>Identifiant stable du juge (fournisseur, modèle, température), utilisé dans la clé du cache.</summary>
    string Id { get; }

    Task<JudgeVerdict> EvaluateAsync(JudgeInput input, CancellationToken ct = default);
}

/// <summary>Le juge a répondu, mais pas avec un JSON exploitable.</summary>
public class JudgeFormatException(string message) : Exception(message);

/// <summary>Le fournisseur refuse durablement (limite de débit, clé invalide) : inutile d'insister pendant ce run.</summary>
public class JudgeUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public static class JudgeResponseParser
{
    /// <summary>
    /// Extrait {"score": X, "justification": "..."} d'une réponse de modèle, même entourée de texte
    /// ou d'un bloc ```json. Refuse une note hors de 1..5 plutôt que de la corriger en silence.
    /// </summary>
    public static JudgeVerdict Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            throw new JudgeFormatException("réponse vide");

        var start = raw.IndexOf('{');
        var end = raw.LastIndexOf('}');
        if (start < 0 || end <= start)
            throw new JudgeFormatException($"aucun objet JSON dans « {Shorten(raw)} »");

        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(raw[start..(end + 1)]);
            root = doc.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new JudgeFormatException($"JSON invalide ({ex.Message}) dans « {Shorten(raw)} »");
        }

        var score = ReadScore(root) ?? throw new JudgeFormatException($"champ « score » absent dans « {Shorten(raw)} »");
        if (score < 1 || score > 5)
            throw new JudgeFormatException($"note {score} hors de l'échelle 1 à 5");

        var justification = TryGet(root, "justification") is { ValueKind: JsonValueKind.String } j ? j.GetString() ?? "" : "";
        return new JudgeVerdict(score, justification.Trim());
    }

    private static int? ReadScore(JsonElement root)
    {
        if (TryGet(root, "score") is not { } s) return null;
        double value;
        if (s.ValueKind == JsonValueKind.Number) value = s.GetDouble();
        else if (s.ValueKind == JsonValueKind.String && double.TryParse(s.GetString()?.Replace(',', '.'),
                     System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed)) value = parsed;
        else return null;
        return (int)Math.Round(value, MidpointRounding.AwayFromZero);
    }

    private static JsonElement? TryGet(JsonElement root, string name)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        foreach (var p in root.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p.Value;
        return null;
    }

    private static string Shorten(string s) => s.Length <= 120 ? s : s[..120] + "…";
}
