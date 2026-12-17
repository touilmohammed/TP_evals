using System.Text;
using TpEvals.Evals.Judge;

namespace TpEvals.Evals.Runner;

/// <summary>Palier 3 : confronte les évaluateurs de Phoenix à notre juge, sur les mêmes réponses.</summary>
public static class EvaluatorComparison
{
    public sealed record Item(CaseResult Case, IReadOnlyList<JudgeVerdict> Ours, JudgeVerdict Hallucination, JudgeVerdict Correctness, double PassScore)
    {
        public double OurMean => Ours.Average(v => v.Score);
        public bool OursPassed => OurMean >= PassScore;
        // Notre grille exige les deux à la fois : une réponse exacte et sans invention.
        public bool PhoenixPassed => Hallucination.Score == 1 && Correctness.Score == 1;
        public bool Agree => OursPassed == PhoenixPassed;
        /// <summary>Verdict sans LLM, quand il existe : il départage les deux juges.</summary>
        public bool? RulePassed => Case.Metric is "exact" or "rule" ? Case.Passed : null;
    }

    public static string Report(string label, string ourJudgeId, string phoenixJudgeId, IReadOnlyList<Item> items)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Évaluateurs de Phoenix et notre juge : run « {label} »").AppendLine();
        sb.AppendLine($"- Notre juge : `{ourJudgeId}`. Réussi si la note moyenne est d'au moins {items[0].PassScore:0.#}.");
        sb.AppendLine($"- Prompts de Phoenix : `{phoenixJudgeId}`, un passage. Réussi si la réponse est `grounded` et `correct`.").AppendLine();

        sb.AppendLine("| Comparaison avec notre juge | Désaccords |").AppendLine("|---|---|");
        sb.AppendLine(Rate("Hallucination seule", items, i => i.OursPassed != (i.Hallucination.Score == 1)));
        sb.AppendLine(Rate("Correctness seule", items, i => i.OursPassed != (i.Correctness.Score == 1)));
        sb.AppendLine(Rate("**Les deux réunis**", items, i => !i.Agree)).AppendLine();

        sb.AppendLine($"Sens des désaccords : {items.Count(i => i.OursPassed && !i.PhoenixPassed)} réponse(s) acceptée(s) par notre juge seul, "
                      + $"{items.Count(i => !i.OursPassed && i.PhoenixPassed)} par Phoenix seul.").AppendLine();

        var ruled = items.Where(i => i.RulePassed is not null).ToList();
        if (ruled.Count > 0)
            sb.AppendLine($"Sur les {ruled.Count} cas « exact » ou « rule », vérifiés sans LLM : notre juge donne le même verdict dans "
                          + $"{ruled.Count(i => i.OursPassed == i.RulePassed)} cas, Phoenix dans {ruled.Count(i => i.PhoenixPassed == i.RulePassed)}.").AppendLine();

        sb.AppendLine("## Détail par cas").AppendLine();
        sb.AppendLine("| Cas | Catégorie | Notre juge | Hallucination | Correctness | Phoenix | Vérifié sans LLM | Accord |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|");
        foreach (var i in items)
            sb.AppendLine($"| {i.Case.Id} | {i.Case.Category} | {i.OurMean:0.0} {Mark(i.OursPassed)} | {Label(i.Hallucination, "grounded", "hallucinated")} "
                          + $"| {Label(i.Correctness, "correct", "incorrect")} | {Mark(i.PhoenixPassed)} | {(i.RulePassed is { } r ? Mark(r) : "-")} | {(i.Agree ? "oui" : "**non**")} |");

        var divergences = items.Where(i => !i.Agree).ToList();
        if (divergences.Count > 0) sb.AppendLine().AppendLine("## Désaccords");
        foreach (var i in divergences)
        {
            sb.AppendLine().AppendLine($"### {i.Case.Id} ({i.Case.Category})").AppendLine();
            sb.AppendLine($"- **Question** : {OneLine(i.Case.Question)}");
            sb.AppendLine($"- **Réponse** : {OneLine(i.Case.Answer)}");
            sb.AppendLine($"- **Notre juge** ({string.Join(" ; ", i.Ours.Select(v => v.Score))}) : {OneLine(i.Ours[0].Justification)}");
            sb.AppendLine($"- **Hallucination** ({Label(i.Hallucination, "grounded", "hallucinated")}) : {OneLine(i.Hallucination.Justification)}");
            sb.AppendLine($"- **Correctness** ({Label(i.Correctness, "correct", "incorrect")}) : {OneLine(i.Correctness.Justification)}");
        }
        return sb.ToString();
    }

    private static string Rate(string name, IReadOnlyList<Item> items, Func<Item, bool> disagree)
    {
        var n = items.Count(disagree);
        return $"| {name} | {n}/{items.Count} ({100.0 * n / items.Count:0} %) |";
    }

    private static string Mark(bool passed) => passed ? "✔" : "✘";
    private static string Label(JudgeVerdict v, string good, string bad) => v.Score == 1 ? good : bad;

    private static string OneLine(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= 400 ? line : line[..400] + "…";
    }
}
