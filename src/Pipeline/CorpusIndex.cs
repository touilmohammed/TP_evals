using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TpEvals.Core;

namespace TpEvals.Pipeline;

/// <summary>Garde en mémoire les documents du corpus et leurs vecteurs (1 fichier = 1 chunk).</summary>
public class CorpusIndex
{
    private record Entry(string DocId, string Text, float[] Vector);
    private record CachedVector(string Hash, float[] Vector);

    private readonly List<Entry> _entries = [];

    public int Count => _entries.Count;

    public IEnumerable<(string DocId, string Text)> Documents => _entries.Select(e => (e.DocId, e.Text));

    public IEnumerable<(string DocId, float[] Vector)> Vectors => _entries.Select(e => (e.DocId, e.Vector));

    /// <summary>Nombre de vecteurs recalculés au chargement (0 si tout vient du cache).</summary>
    public int ComputedCount { get; private set; }

    /// <summary>Charge les .md du dossier ; seuls les documents nouveaux ou modifiés sont vectorisés.</summary>
    public static async Task<CorpusIndex> LoadAsync(
        string corpusDir, string cachePath, IEmbedder embedder, string embeddingModel)
    {
        var oldCache = ReadCache(cachePath);
        var newCache = new SortedDictionary<string, CachedVector>(StringComparer.Ordinal);
        var index = new CorpusIndex();

        foreach (var path in Directory.GetFiles(corpusDir, "*.md").Order(StringComparer.Ordinal))
        {
            var docId = Path.GetFileNameWithoutExtension(path);
            // Git peut changer les fins de ligne selon la machine : on les uniformise
            // pour obtenir le même texte, donc le même vecteur, partout.
            var text = (await File.ReadAllTextAsync(path)).ReplaceLineEndings("\n").Trim();
            var hash = Hash($"{embeddingModel}\n{text}");

            if (!oldCache.TryGetValue(docId, out var cached) || cached.Hash != hash)
            {
                cached = new CachedVector(hash, await embedder.EmbedAsync(text));
                index.ComputedCount++;
            }

            newCache[docId] = cached;
            index._entries.Add(new Entry(docId, text, cached.Vector));
        }

        if (index.Count == 0)
            throw new InvalidOperationException($"Aucun fichier .md dans {Path.GetFullPath(corpusDir)}.");

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(cachePath))!);
        await File.WriteAllTextAsync(cachePath, JsonSerializer.Serialize(newCache));
        return index;
    }

    /// <summary>Renvoie les k documents les plus proches de la question, du meilleur au moins bon.</summary>
    public List<RetrievedChunk> Search(float[] question, int k) =>
        _entries
            .Select(e => new RetrievedChunk(e.DocId, e.Text, Vec.Cosine(question, e.Vector)))
            .OrderByDescending(c => c.Score)
            .Take(k)
            .ToList();

    private static Dictionary<string, CachedVector> ReadCache(string path) =>
        File.Exists(path)
            ? JsonSerializer.Deserialize<Dictionary<string, CachedVector>>(File.ReadAllText(path)) ?? []
            : [];

    private static string Hash(string content) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
}
