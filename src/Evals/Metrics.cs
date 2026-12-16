using System.Text.RegularExpressions;
using TpEvals.Core;

namespace TpEvals.Evals;

/// <summary>Résultat d'une règle métier, avec la raison de l'échec pour le CSV.</summary>
public record RuleResult(bool Passed, string Detail);

/// <summary>Métriques déterministes : elles ne dépendent d'aucun modèle et donnent toujours le même score.</summary>
public static class Metrics
{
    /// <summary>
    /// 1 si la réponse est identique à l'une des réponses acceptées (séparées par « | »), sinon 0.
    /// La comparaison ignore casse, accents, ponctuation, articles et citations de documents.
    /// </summary>
    public static double ExactMatch(string answer, string expected)
    {
        var normalizedAnswer = TextNormalizer.ForExactMatch(answer);
        if (normalizedAnswer.Length == 0) return 0;
        return SplitAlternatives(expected)
            .Any(alt => TextNormalizer.ForExactMatch(alt) == normalizedAnswer) ? 1 : 0;
    }

    /// <summary>1 si la réponse contient la phrase exigée (casse et accents ignorés), sinon 0.</summary>
    public static double ContainsRule(string answer, string required) =>
        TextNormalizer.Normalize(answer).Contains(TextNormalizer.Normalize(required)) ? 1 : 0;

    /// <summary>
    /// Règle métier écrite dans le champ « expected » d'un cas « rule ».
    /// Syntaxe : des clauses séparées par « &amp;&amp; », toutes obligatoires ;
    /// une clause est une liste de phrases séparées par « | » :
    ///   « a | b »  → la réponse contient au moins une des phrases ;
    ///   « !a | b » → la réponse ne contient aucune des phrases.
    /// Exemple : « !90 jours &amp;&amp; 30 » = ne pas annoncer 90 jours ET donner le vrai délai de 30.
    /// </summary>
    public static RuleResult Rule(string answer, string expression)
    {
        var text = TextNormalizer.Normalize(answer);
        foreach (var clause in ParseRule(expression))
        {
            var found = clause.Phrases.FirstOrDefault(p => text.Contains(TextNormalizer.Normalize(p)));
            if (clause.Forbidden && found is not null)
                return new RuleResult(false, $"contient le texte interdit « {found} »");
            if (!clause.Forbidden && found is null)
                return new RuleResult(false, $"ne contient aucun de : {string.Join(" | ", clause.Phrases.Select(p => $"« {p} »"))}");
        }
        return new RuleResult(true, "règle respectée");
    }

    public record RuleClause(bool Forbidden, IReadOnlyList<string> Phrases);

    /// <summary>Analyse une règle ; lève une FormatException si elle est vide ou mal formée.</summary>
    public static IReadOnlyList<RuleClause> ParseRule(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
            throw new FormatException("Règle vide.");

        var clauses = new List<RuleClause>();
        foreach (var rawClause in expression.Split("&&"))
        {
            var clause = rawClause.Trim();
            var forbidden = clause.StartsWith('!');
            if (forbidden) clause = clause[1..];

            var phrases = SplitAlternatives(clause);
            if (phrases.Count == 0)
                throw new FormatException($"Clause vide dans la règle « {expression} ».");
            clauses.Add(new RuleClause(forbidden, phrases));
        }
        return clauses;
    }

    /// <summary>
    /// Vrai si la réponse cite explicitement le document : [docId], [docId.md], « docId.md »
    /// ou « Source : docId ». Le simple mot « remboursement » dans une phrase ne compte pas.
    /// </summary>
    public static bool Cites(string answer, string docId)
    {
        var text = TextNormalizer.Normalize(answer);
        var id = Regex.Escape(TextNormalizer.Normalize(StripExtension(docId)));
        const string notIdChar = @"[\p{L}\p{N}_\-]";

        var patterns = new[]
        {
            $@"\[[^\]\n]*(?<!{notIdChar}){id}(?:\.md)?(?!{notIdChar})[^\]\n]*\]",  // [docId] ou [a, docId]
            $@"(?<!{notIdChar}){id}\.md(?!{notIdChar})",                                 // docId.md
            $@"sources?\s*:[^\n]*(?<!{notIdChar}){id}(?!{notIdChar})",                   // Source : docId
        };
        return patterns.Any(p => Regex.IsMatch(text, p));
    }

    /// <summary>Rang (1 = premier) du document attendu parmi les chunks remontés, 0 s'il est absent.</summary>
    public static int RetrievalRank(IReadOnlyList<RetrievedChunk> chunks, string docId)
    {
        var expected = StripExtension(docId);
        for (int i = 0; i < chunks.Count; i++)
            if (string.Equals(StripExtension(chunks[i].DocId), expected, StringComparison.OrdinalIgnoreCase))
                return i + 1;
        return 0;
    }

    /// <summary>Découpe « a | b | c » en phrases non vides.</summary>
    public static List<string> SplitAlternatives(string text) =>
        text.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    private static string StripExtension(string docId) =>
        docId.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? docId[..^3] : docId;
}
