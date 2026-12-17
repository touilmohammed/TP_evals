using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TpEvals.Evals.Judge;

/// <summary>
/// Cache des notes du juge, dans un fichier JSON commité avec les résultats.
/// Clé : version | id du cas | numéro de passage | juge (fournisseur, modèle, température).
/// L'empreinte de la réponse est stockée : si la réponse a changé, l'ancienne note n'est pas réutilisée.
/// Un deuxième run ne rappelle donc pas l'API pour ce qui est déjà noté (limites de débit de l'offre gratuite).
/// </summary>
public sealed class JudgeCache
{
    public record Entry(int Score, string Justification, string AnswerHash, DateTime JudgedAt);

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // accents lisibles dans le diff
    };

    private readonly string? _path;
    private readonly SortedDictionary<string, Entry> _entries;

    public int Count => _entries.Count;

    private JudgeCache(string? path, SortedDictionary<string, Entry> entries)
    {
        _path = path;
        _entries = entries;
    }

    public static JudgeCache InMemory() => new(null, new(StringComparer.Ordinal));

    public static JudgeCache Load(string path)
    {
        var entries = new SortedDictionary<string, Entry>(StringComparer.Ordinal);
        if (File.Exists(path))
        {
            var loaded = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(path), Json);
            foreach (var (k, v) in loaded ?? []) entries[k] = v;
        }
        return new JudgeCache(path, entries);
    }

    public static string Key(string version, string caseId, int pass, string judgeId) =>
        $"{version}|{caseId}|{pass}|{judgeId}";

    public static string Hash(string answer) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(answer)))[..16].ToLowerInvariant();

    public bool TryGet(string key, string answer, out JudgeVerdict verdict)
    {
        if (_entries.TryGetValue(key, out var e) && e.AnswerHash == Hash(answer))
        {
            verdict = new JudgeVerdict(e.Score, e.Justification);
            return true;
        }
        verdict = null!;
        return false;
    }

    /// <summary>Tous les passages déjà notés d'une réponse, dans l'ordre.</summary>
    public List<JudgeVerdict> AllPasses(string version, string caseId, string judgeId, string answer)
    {
        var verdicts = new List<JudgeVerdict>();
        while (TryGet(Key(version, caseId, verdicts.Count + 1, judgeId), answer, out var verdict)) verdicts.Add(verdict);
        return verdicts;
    }

    /// <summary>Ajoute une note et réécrit le fichier tout de suite : un run interrompu ne perd rien.</summary>
    public void Put(string key, string answer, JudgeVerdict verdict)
    {
        _entries[key] = new Entry(verdict.Score, verdict.Justification, Hash(answer), DateTime.UtcNow);
        Save();
    }

    private void Save()
    {
        if (_path is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_entries, Json), new UTF8Encoding(false));
        File.Move(tmp, _path, overwrite: true);
    }
}
