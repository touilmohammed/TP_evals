using System.Collections.Concurrent;
using TpEvals.Core;

namespace TpEvals.Evals;

/// <summary>
/// Similarité cosinus entre la réponse générée et la réponse de référence (tâche B7),
/// via l'IEmbedder de A et Vec.Cosine de Core.
/// </summary>
public sealed class CosineMetric(IEmbedder embedder)
{
    // Les références ne changent pas d'un run à l'autre : on ne les vectorise qu'une fois.
    private readonly ConcurrentDictionary<string, float[]> _referenceVectors = new();

    public async Task<double> ScoreAsync(string answer, string expected)
    {
        // Les citations [docId] sont retirées : elles sont mesurées à part et biaiseraient v2.
        var cleaned = TextNormalizer.StripCitations(answer);
        if (string.IsNullOrWhiteSpace(cleaned)) return 0;

        if (!_referenceVectors.TryGetValue(expected, out var reference))
        {
            reference = await embedder.EmbedAsync(expected);
            _referenceVectors[expected] = reference;
        }

        var vector = await embedder.EmbedAsync(cleaned);
        return Vec.Cosine(vector, reference);
    }
}
