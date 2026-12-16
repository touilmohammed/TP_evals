using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TpEvals.Core;

namespace TpEvals.Pipeline;

/// <summary>Recherche simple par mots-clés, pour comparer avec les embeddings.</summary>
public class KeywordSearch(IEnumerable<(string DocId, string Text)> documents)
{
    // Mots trop fréquents pour aider à distinguer un document d'un autre.
    private static readonly HashSet<string> StopWords =
    [
        "au", "aux", "avec", "ce", "ces", "cette", "ca", "comment", "combien", "dans", "de", "des", "du",
        "elle", "en", "est", "et", "faut", "il", "ils", "je", "la", "le", "les", "leur", "ma", "me", "mes",
        "moi", "mon", "ne", "nous", "on", "ou", "par", "pas", "peut", "peux", "plus", "pour", "puis",
        "quand", "que", "quel", "quelle", "quels", "quelles", "qui", "sa", "sans", "se", "ses", "son",
        "sont", "sur", "ta", "te", "tes", "ton", "tu", "un", "une", "veux", "vos", "votre", "vous",
    ];

    private readonly List<(string DocId, string Text, HashSet<string> Words)> _documents =
        [.. documents.Select(d => (d.DocId, d.Text, Words(d.Text)))];

    /// <summary>Score = part des mots de la question présents dans le document (0 à 1).</summary>
    public List<RetrievedChunk> Search(string question, int k)
    {
        var words = Words(question);
        if (words.Count == 0) return [];

        return _documents
            .Select(d => new RetrievedChunk(d.DocId, d.Text, (double)words.Count(d.Words.Contains) / words.Count))
            .Where(c => c.Score > 0)
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.DocId, StringComparer.Ordinal) // ordre stable en cas d'égalité
            .Take(k)
            .ToList();
    }

    /// <summary>Découpe un texte en mots : minuscules, sans accents, sans mots vides ni lettres seules.</summary>
    private static HashSet<string> Words(string text)
    {
        var decomposed = text.ToLowerInvariant().Replace("œ", "oe").Normalize(NormalizationForm.FormD);
        var withoutAccents = string.Concat(
            decomposed.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));

        return Regex.Matches(withoutAccents, "[a-z0-9]+")
            .Select(m => m.Value)
            .Where(w => w.Length > 1 && !StopWords.Contains(w))
            .ToHashSet();
    }
}
