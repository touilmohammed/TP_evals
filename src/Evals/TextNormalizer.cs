using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TpEvals.Evals;

/// <summary>
/// Normalisation commune à toutes les métriques textuelles, pour qu'une différence de casse,
/// d'accent, d'apostrophe typographique ou d'espace insécable ne fasse jamais échouer un cas.
/// </summary>
public static partial class TextNormalizer
{
    /// <summary>Minuscules, sans accents, apostrophes et guillemets unifiés, espaces fusionnés.</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue; // accents
            switch (c)
            {
                case '’' or '‘' or 'ʼ' or '´': sb.Append('\''); break;   // ’ ‘ ʼ ´
                case '«' or '»' or '“' or '”': sb.Append('"'); break;    // « » “ ”
                case 'œ': sb.Append("oe"); break;                                         // œ
                case 'Œ': sb.Append("OE"); break;                                         // Œ
                case 'æ': sb.Append("ae"); break;                                         // æ
                case 'Æ': sb.Append("AE"); break;                                         // Æ
                default: sb.Append(char.IsWhiteSpace(c) ? ' ' : c); break;                   // espaces insécables compris
            }
        }

        return Spaces().Replace(sb.ToString().ToLowerInvariant(), " ").Trim();
    }

    /// <summary>
    /// Retire les marques de citation de documents ([remboursement], [faq.md, tarifs], « Source : x »).
    /// La citation est mesurée séparément ; elle ne doit ni aider ni pénaliser les autres métriques.
    /// </summary>
    public static string StripCitations(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var s = BracketCitation().Replace(text, " ");
        s = ParenthesisSource().Replace(s, " ");
        s = SourceLine().Replace(s, " ");
        return Spaces().Replace(s, " ").Trim();
    }

    /// <summary>
    /// Forme comparable pour l'exact match (même esprit que la normalisation SQuAD) :
    /// citations retirées, normalisation, ponctuation retirée, articles français retirés.
    /// </summary>
    public static string ForExactMatch(string? text)
    {
        var s = Normalize(StripCitations(text));
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
            sb.Append(char.IsPunctuation(c) || c is '*' or '_' or '`' or '~' or '#' ? ' ' : c);

        var tokens = sb.ToString()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(t => !Articles.Contains(t));
        return string.Join(' ', tokens);
    }

    private static readonly HashSet<string> Articles = ["le", "la", "les", "l", "un", "une", "des"];

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    // [docId], [docId.md], [Source : docId], [a, b.md] : un ou plusieurs identifiants sans espace interne
    [GeneratedRegex(@"\[\s*(?:sources?\s*:\s*)?[\p{L}\p{N}_\-\.]+(?:\s*[,;]\s*[\p{L}\p{N}_\-\.]+)*\s*\]", RegexOptions.IgnoreCase)]
    private static partial Regex BracketCitation();

    [GeneratedRegex(@"\(\s*sources?\s*:[^)]*\)", RegexOptions.IgnoreCase)]
    private static partial Regex ParenthesisSource();

    [GeneratedRegex(@"(?im)^[\s>*_\-]*sources?\s*:.*$")]
    private static partial Regex SourceLine();
}
