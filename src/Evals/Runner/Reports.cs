using System.Globalization;
using System.Text;

namespace TpEvals.Evals.Runner;

/// <summary>Agrégats d'un groupe de cas : seuls les cas évalués entrent dans les moyennes.</summary>
public record Aggregate(int Cases, int Evaluated, int Passed, double? PassRate, double? MeanScore, double? MeanRaw)
{
    public static Aggregate Of(IEnumerable<CaseResult> results)
    {
        var list = results.ToList();
        var evaluated = list.Where(r => r.Evaluated).ToList();
        var passed = evaluated.Count(r => r.Passed == true);
        return new Aggregate(
            list.Count, evaluated.Count, passed,
            evaluated.Count == 0 ? null : (double)passed / evaluated.Count,
            evaluated.Count == 0 ? null : evaluated.Average(r => r.Score!.Value),
            evaluated.Count == 0 ? null : evaluated.Average(r => r.Raw!.Value));
    }
}

/// <summary>Indicateurs de recherche et de citation, calculés sur les cas qui ont un expectedDocId.</summary>
public record RetrievalStats(int WithDoc, int Hits, int Top1, double? Mrr, int Cited)
{
    public static RetrievalStats Of(IEnumerable<CaseResult> results)
    {
        var withDoc = results.Where(r => r.RetrievalRank is not null).ToList();
        return new RetrievalStats(
            withDoc.Count,
            withDoc.Count(r => r.RetrievalRank > 0),
            withDoc.Count(r => r.RetrievalRank == 1),
            withDoc.Count == 0 ? null : withDoc.Average(r => r.RetrievalRank > 0 ? 1.0 / r.RetrievalRank!.Value : 0),
            withDoc.Count(r => r.Cited == true));
    }
}

public static class Fmt
{
    public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public static string Pct(double? v) => v is null ? "—" : $"{v.Value * 100:0} %";
    public static string Ratio(int k, int n) => n == 0 ? "—" : $"{k}/{n} ({100.0 * k / n:0} %)";
    public static string Dec(double? v, string format = "0.00") => v is null || double.IsNaN(v.Value) ? "—" : v.Value.ToString(format, Inv);
    public static string DeltaPts(double? a, double? b) =>
        a is null || b is null ? "—" : $"{(b.Value - a.Value) * 100:+0;-0;0} pts";
    public static string Delta(double? a, double? b, string format = "+0.00;-0.00;0.00") =>
        a is null || b is null || double.IsNaN(a.Value) || double.IsNaN(b.Value) ? "—" : (b.Value - a.Value).ToString(format, Inv);
    public static string Cell(string s) => s.Replace("|", "\\|").Replace("\r", "").Replace("\n", " ⏎ ");
    public static string Short(string s, int max = 90) => s.Length <= max ? s : s[..max] + "…";
    /// <summary>P-valeur lisible : jamais « p = 0 », qui serait faux (« p < 0.001 » sous le seuil d'affichage).</summary>
    public static string PValue(double p) => p < 0.001 ? "p < 0.001" : "p = " + p.ToString("0.###", Inv);

    public static void Table(StringBuilder sb, string[] headers, IEnumerable<string[]> rows)
    {
        sb.AppendLine("| " + string.Join(" | ", headers) + " |");
        sb.AppendLine("|" + string.Concat(headers.Select(_ => "---|")));
        foreach (var row in rows) sb.AppendLine("| " + string.Join(" | ", row.Select(Cell)) + " |");
        sb.AppendLine();
    }
}

public static class ConsoleReport
{
    public static string CaseLine(CaseResult r, RunResult run)
    {
        var verdict = r.Passed switch { true => "OK  ", false => "RATÉ", null => "n/é " };
        var score = r.Score is null ? "  —  " : r.Score.Value.ToString("0.00", Fmt.Inv).PadLeft(5);
        var doc = r.RetrievalRank switch { null => "", 0 => " | doc absent", var k => $" | doc rang {k}" };
        var cite = r.Cited switch { true => ", cité", false => ", non cité", null => "" };
        return $"  {r.Id} {r.Category,-14} {r.Metric,-6} {verdict} {score}  {r.LatencyMs,6} ms{doc}{cite}  {Fmt.Short(r.Detail, 70)}";
    }
}

public static class Reports
{
    // ---------------------------------------------------------------- Résumé d'un run (B5)

    public static string Summary(RunResult run)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Résumé du run « {run.Label} »").AppendLine();
        if (run.IsFake)
            sb.AppendLine("> ⚠ **Faux assistant** : ces chiffres valident le runner et les métriques, ils ne mesurent pas le système.").AppendLine();
        if (run.JudgeId is { } j && Judge.JudgeFactory.IsLocal(j))
            sb.AppendLine("> ⚠ **Juge local de repli** : notes moins fiables qu'avec un grand modèle, à ne pas mélanger avec celles d'un autre juge.").AppendLine();

        sb.AppendLine($"- Assistant : `{run.Assistant}`, version du prompt : `{run.Version}`");
        sb.AppendLine($"- Date (UTC) : {run.StartedAt:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- Juge : {(run.JudgeId is null ? "aucun" : $"`{run.JudgeId}`, {run.JudgePasses} passage(s) par réponse, réussite si note moyenne ≥ {run.JudgePassScore}")}");
        sb.AppendLine($"- Cosinus : {(run.EmbedderAvailable ? $"réussite si similarité ≥ {run.CosineThreshold.ToString(Fmt.Inv)}" : "non évalué (pas d'embedder)")}");
        foreach (var w in run.Warnings) sb.AppendLine($"- ⚠ {w}");
        sb.AppendLine();

        var all = Aggregate.Of(run.Cases);
        sb.AppendLine("## Score global").AppendLine();
        Fmt.Table(sb, ["Cas", "Évalués", "Réussis", "Taux de réussite", "Score moyen (0 à 1)"],
            [[all.Cases.ToString(), all.Evaluated.ToString(), all.Passed.ToString(), Fmt.Pct(all.PassRate), Fmt.Dec(all.MeanScore)]]);

        sb.AppendLine("## Par catégorie").AppendLine();
        Fmt.Table(sb, ["Catégorie", "Cas", "Évalués", "Réussis", "Taux de réussite", "Score moyen"],
            GoldenDataset.Categories.Select(cat =>
            {
                var a = Aggregate.Of(run.Cases.Where(r => r.Category == cat));
                return new[] { cat, a.Cases.ToString(), a.Evaluated.ToString(), a.Passed.ToString(), Fmt.Pct(a.PassRate), Fmt.Dec(a.MeanScore) };
            }));

        sb.AppendLine("## Par métrique").AppendLine();
        Fmt.Table(sb, ["Métrique", "Cas", "Évalués", "Taux de réussite", "Score moyen", "Valeur native moyenne"],
            GoldenDataset.MetricNames.Select(m =>
            {
                var a = Aggregate.Of(run.Cases.Where(r => r.Metric == m));
                return new[] { m, a.Cases.ToString(), a.Evaluated.ToString(), Fmt.Pct(a.PassRate), Fmt.Dec(a.MeanScore), NativeLabel(m, a.MeanRaw) };
            }));

        var rs = RetrievalStats.Of(run.Cases);
        sb.AppendLine("## Recherche et citation").AppendLine();
        sb.AppendLine($"Calculé sur les {rs.WithDoc} cas qui attendent un document (`expectedDocId`).").AppendLine();
        Fmt.Table(sb, ["Indicateur", "Valeur"],
        [
            ["Document attendu parmi les chunks remontés (hit@k)", Fmt.Ratio(rs.Hits, rs.WithDoc)],
            ["Document attendu en première position", Fmt.Ratio(rs.Top1, rs.WithDoc)],
            ["MRR (rang réciproque moyen)", Fmt.Dec(rs.Mrr)],
            ["Réponses qui citent le document attendu", Fmt.Ratio(rs.Cited, rs.WithDoc)],
        ]);

        var latencies = run.Cases.Where(r => r.Error is null || r.LatencyMs > 0).Select(r => (double)r.LatencyMs).ToList();
        sb.AppendLine($"Latence de l'assistant : moyenne {Fmt.Dec(Stats.Mean(latencies), "0")} ms, médiane {Fmt.Dec(Stats.Median(latencies), "0")} ms, max {Fmt.Dec(latencies.Count == 0 ? null : latencies.Max(), "0")} ms.").AppendLine();

        sb.AppendLine("## Détail par cas").AppendLine();
        Fmt.Table(sb, ["Cas", "Catégorie", "Métrique", "Score", "Réussi", "Doc attendu", "Cité", "Détail"],
            run.Cases.Select(r => new[]
            {
                r.Id, r.Category, r.Metric, Fmt.Dec(r.Score),
                r.Passed switch { true => "✔", false => "✘", null => "n/é" },
                r.RetrievalRank switch { null => "", 0 => "absent", var k => $"rang {k}" },
                r.Cited switch { true => "oui", false => "non", null => "" },
                Fmt.Short(r.Error ?? r.Detail, 120),
            }));
        return sb.ToString();
    }

    private static string NativeLabel(string metric, double? raw) => metric switch
    {
        "cosine" => raw is null ? "—" : $"cosinus {Fmt.Dec(raw, "0.000")}",
        "judge" => raw is null ? "—" : $"{Fmt.Dec(raw, "0.0")}/5",
        _ => raw is null ? "—" : $"{Fmt.Dec(raw)} (0/1)",
    };

    // ---------------------------------------------------------------- Fiabilité du juge (B6)

    public record ReliabilityItem(string Id, string Category, string Metric, IReadOnlyList<int> Scores, bool? MetricPassed);

    public record ReliabilityStats(
        int Answers, double MeanVariance, double MeanStd, double MaxStd,
        int Unanimous, int RangeAtLeast2, int VerdictFlips);

    public static ReliabilityStats ComputeReliability(IReadOnlyList<ReliabilityItem> items, double passScore)
    {
        var multi = items.Where(i => i.Scores.Count >= 2).ToList();
        if (multi.Count == 0) return new ReliabilityStats(0, 0, 0, 0, 0, 0, 0);
        var variances = multi.Select(i => Stats.SampleVariance(i.Scores.Select(s => (double)s).ToList())).ToList();
        return new ReliabilityStats(
            multi.Count,
            variances.Average(),
            variances.Average(Math.Sqrt),
            variances.Max(Math.Sqrt),
            multi.Count(i => i.Scores.Distinct().Count() == 1),
            multi.Count(i => i.Scores.Max() - i.Scores.Min() >= 2),
            multi.Count(i => i.Scores.Any(s => s >= passScore) && i.Scores.Any(s => s < passScore)));
    }

    public static string Reliability(string label, string judgeId, double passScore, IReadOnlyList<ReliabilityItem> items, bool isFake)
    {
        var st = ComputeReliability(items, passScore);
        var passes = items.Count == 0 ? 0 : items.Max(i => i.Scores.Count);
        var sb = new StringBuilder();
        sb.AppendLine($"# Fiabilité du juge — run « {label} »").AppendLine();
        if (isFake) sb.AppendLine("> ⚠ Réponses du **faux assistant** : seule la stabilité du juge est mesurée ici.").AppendLine();
        sb.AppendLine($"- Juge : `{judgeId}`");
        sb.AppendLine($"- Protocole : chaque réponse est notée {passes} fois par le même prompt-juge, sur exactement la même réponse ; un passage = un appel indépendant.");
        sb.AppendLine($"- Verdict « réussi » : note ≥ {passScore.ToString(Fmt.Inv)}.").AppendLine();

        Fmt.Table(sb, ["Indicateur", "Valeur"],
        [
            ["Réponses notées plusieurs fois", st.Answers.ToString()],
            ["Variance moyenne des notes (échantillon, n − 1)", Fmt.Dec(st.MeanVariance, "0.000")],
            ["Écart-type moyen", Fmt.Dec(st.MeanStd, "0.000")],
            ["Écart-type maximal", Fmt.Dec(st.MaxStd, "0.000")],
            ["Réponses notées à l'identique à chaque passage", Fmt.Ratio(st.Unanimous, st.Answers)],
            ["Réponses dont l'écart max − min est d'au moins 2 points", Fmt.Ratio(st.RangeAtLeast2, st.Answers)],
            ["Réponses dont le verdict réussi / raté change selon le passage", Fmt.Ratio(st.VerdictFlips, st.Answers)],
        ]);

        sb.AppendLine("## Détail par réponse").AppendLine();
        Fmt.Table(sb, ["Cas", "Catégorie", "Métrique du cas", "Notes", "Moyenne", "Variance", "Écart-type", "Verdict stable"],
            items.Select(i =>
            {
                var xs = i.Scores.Select(s => (double)s).ToList();
                var flips = i.Scores.Any(s => s >= passScore) && i.Scores.Any(s => s < passScore);
                return new[]
                {
                    i.Id, i.Category, i.Metric, string.Join(" ; ", i.Scores), Fmt.Dec(Stats.Mean(xs)),
                    Fmt.Dec(Stats.SampleVariance(xs), "0.000"), Fmt.Dec(Stats.StdDev(xs), "0.000"), flips ? "non" : "oui",
                };
            }));

        // Accord juge / métrique déterministe : seulement quand le juge a aussi noté des cas exact ou rule.
        var comparable = items.Where(i => i.MetricPassed is not null && i.Metric is "exact" or "rule" && i.Scores.Count > 0).ToList();
        if (comparable.Count > 0)
        {
            var agree = comparable.Count(i => (i.Scores.Average() >= passScore) == i.MetricPassed);
            sb.AppendLine("## Accord entre le juge et les métriques déterministes").AppendLine();
            sb.AppendLine($"Sur les {comparable.Count} cas « exact » ou « rule » notés aussi par le juge, le verdict du juge (moyenne ≥ {passScore.ToString(Fmt.Inv)}) coïncide avec celui de la métrique dans {Fmt.Ratio(agree, comparable.Count)} des cas.").AppendLine();
            Fmt.Table(sb, ["Cas", "Métrique", "Verdict métrique", "Moyenne du juge", "Accord"],
                comparable.Select(i => new[]
                {
                    i.Id, i.Metric, i.MetricPassed == true ? "réussi" : "raté", Fmt.Dec(i.Scores.Average()),
                    (i.Scores.Average() >= passScore) == i.MetricPassed ? "oui" : "**non**",
                }));
        }
        return sb.ToString();
    }

    public static string ReliabilityCsv(IReadOnlyList<ReliabilityItem> items)
    {
        var sb = new StringBuilder("id,category,metric,scores,mean,variance,std,min,max\n");
        foreach (var i in items)
        {
            var xs = i.Scores.Select(s => (double)s).ToList();
            sb.AppendLine(string.Join(',', i.Id, i.Category, i.Metric, string.Join(';', i.Scores),
                Fmt.Dec(Stats.Mean(xs), "0.###"), Fmt.Dec(Stats.SampleVariance(xs), "0.###"), Fmt.Dec(Stats.StdDev(xs), "0.###"),
                i.Scores.Count == 0 ? "" : i.Scores.Min().ToString(Fmt.Inv), i.Scores.Count == 0 ? "" : i.Scores.Max().ToString(Fmt.Inv)));
        }
        return sb.ToString();
    }

    // ---------------------------------------------------------------- Comparaison v1 / v2 (B8)

    public record PairedTest(int Both, int Improved, int Regressed, double PValue);

    public static PairedTest ComputePaired(RunResult a, RunResult b)
    {
        var bById = b.Cases.ToDictionary(c => c.Id);
        var pairs = a.Cases
            .Where(c => c.Passed is not null && bById.TryGetValue(c.Id, out var other) && other.Passed is not null)
            .Select(c => (A: c.Passed!.Value, B: bById[c.Id].Passed!.Value))
            .ToList();
        var improved = pairs.Count(p => !p.A && p.B);
        var regressed = pairs.Count(p => p.A && !p.B);
        return new PairedTest(pairs.Count, improved, regressed, Stats.McNemarExactP(improved, regressed));
    }

    public static string Comparison(RunResult a, RunResult b)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Comparaison « {a.Label} » → « {b.Label} »").AppendLine();

        var warnings = new List<string>();
        if (a.IsFake || b.IsFake) warnings.Add("au moins un run utilise le **faux assistant** : comparaison de démonstration, pas un résultat du système");
        if (a.JudgeId != b.JudgeId) warnings.Add($"juges différents (`{a.JudgeId ?? "aucun"}` / `{b.JudgeId ?? "aucun"}`) : les notes du juge ne sont pas comparables");
        if (a.CosineThreshold != b.CosineThreshold) warnings.Add("seuils cosinus différents entre les deux runs");
        if (a.Assistant != b.Assistant) warnings.Add($"assistants différents ({a.Assistant} / {b.Assistant})");
        var evaluatedA = a.Cases.Where(c => c.Evaluated).Select(c => c.Id).ToHashSet();
        var evaluatedB = b.Cases.Where(c => c.Evaluated).Select(c => c.Id).ToHashSet();
        if (!evaluatedA.SetEquals(evaluatedB))
            warnings.Add($"cas évalués dans un seul des deux runs ({string.Join(", ", evaluatedA.Except(evaluatedB).Concat(evaluatedB.Except(evaluatedA)).Order())}) : les taux globaux ne portent pas sur les mêmes cas, se fier au détail par cas");
        foreach (var w in warnings) sb.AppendLine($"> ⚠ {w}").AppendLine();

        sb.AppendLine($"- {a.Label} : assistant `{a.Assistant}`, juge `{a.JudgeId ?? "aucun"}`, run du {a.StartedAt:yyyy-MM-dd HH:mm} UTC");
        sb.AppendLine($"- {b.Label} : assistant `{b.Assistant}`, juge `{b.JudgeId ?? "aucun"}`, run du {b.StartedAt:yyyy-MM-dd HH:mm} UTC");
        sb.AppendLine($"- Seule différence attendue entre les deux runs : le prompt système.").AppendLine();

        var ga = Aggregate.Of(a.Cases);
        var gb = Aggregate.Of(b.Cases);
        var ra = RetrievalStats.Of(a.Cases);
        var rb = RetrievalStats.Of(b.Cases);
        var la = a.Cases.Select(c => (double)c.LatencyMs).ToList();
        var lb = b.Cases.Select(c => (double)c.LatencyMs).ToList();

        sb.AppendLine("## Tableau avant / après").AppendLine();
        Fmt.Table(sb, ["Indicateur", a.Label, b.Label, "Écart"],
        [
            ["Taux de réussite (cas évalués)", $"{Fmt.Pct(ga.PassRate)} ({ga.Passed}/{ga.Evaluated})", $"{Fmt.Pct(gb.PassRate)} ({gb.Passed}/{gb.Evaluated})", Fmt.DeltaPts(ga.PassRate, gb.PassRate)],
            ["Score moyen (0 à 1)", Fmt.Dec(ga.MeanScore), Fmt.Dec(gb.MeanScore), Fmt.Delta(ga.MeanScore, gb.MeanScore)],
            ["Document attendu remonté (hit@k)", Fmt.Ratio(ra.Hits, ra.WithDoc), Fmt.Ratio(rb.Hits, rb.WithDoc), Fmt.DeltaPts(Rate(ra.Hits, ra.WithDoc), Rate(rb.Hits, rb.WithDoc))],
            ["MRR", Fmt.Dec(ra.Mrr), Fmt.Dec(rb.Mrr), Fmt.Delta(ra.Mrr, rb.Mrr)],
            ["Citation du document attendu", Fmt.Ratio(ra.Cited, ra.WithDoc), Fmt.Ratio(rb.Cited, rb.WithDoc), Fmt.DeltaPts(Rate(ra.Cited, ra.WithDoc), Rate(rb.Cited, rb.WithDoc))],
            ["Latence moyenne (ms)", Fmt.Dec(Stats.Mean(la), "0"), Fmt.Dec(Stats.Mean(lb), "0"), Fmt.Delta(Stats.Mean(la), Stats.Mean(lb), "+0;-0;0")],
        ]);

        sb.AppendLine("## Par catégorie").AppendLine();
        Fmt.Table(sb, ["Catégorie", $"Réussite {a.Label}", $"Réussite {b.Label}", "Écart", $"Score {a.Label}", $"Score {b.Label}", "Écart"],
            GoldenDataset.Categories.Select(cat => Row(cat, Aggregate.Of(a.Cases.Where(c => c.Category == cat)), Aggregate.Of(b.Cases.Where(c => c.Category == cat)))));

        sb.AppendLine("## Par métrique").AppendLine();
        Fmt.Table(sb, ["Métrique", $"Réussite {a.Label}", $"Réussite {b.Label}", "Écart", $"Score {a.Label}", $"Score {b.Label}", "Écart", $"Valeur native {a.Label}", $"Valeur native {b.Label}"],
            GoldenDataset.MetricNames.Select(m =>
            {
                var x = Aggregate.Of(a.Cases.Where(c => c.Metric == m));
                var y = Aggregate.Of(b.Cases.Where(c => c.Metric == m));
                return Row(m, x, y).Concat([NativeLabel(m, x.MeanRaw), NativeLabel(m, y.MeanRaw)]).ToArray();
            }));

        var bById = b.Cases.ToDictionary(c => c.Id);
        sb.AppendLine("## Détail par cas").AppendLine();
        Fmt.Table(sb, ["Cas", "Catégorie", "Métrique", a.Label, b.Label, "Écart", "Évolution"],
            a.Cases.Where(c => bById.ContainsKey(c.Id)).Select(ca =>
            {
                var cb = bById[ca.Id];
                return new[]
                {
                    ca.Id, ca.Category, ca.Metric, Verdict(ca), Verdict(cb), Fmt.Delta(ca.Score, cb.Score),
                    (ca.Passed, cb.Passed) switch
                    {
                        (false, true) => "**amélioré**",
                        (true, false) => "**régressé**",
                        (null, _) or (_, null) => "non comparable",
                        _ => "stable",
                    },
                };
            }));

        var t = ComputePaired(a, b);
        sb.AppendLine("## Le changement est-il significatif ?").AppendLine();
        sb.AppendLine($"Sur {t.Both} cas évalués dans les deux runs : {t.Improved} passent de raté à réussi, {t.Regressed} de réussi à raté.");
        sb.AppendLine($"Test de McNemar exact (bilatéral) sur ces cas discordants : {Fmt.PValue(t.PValue)}.");
        sb.AppendLine(t.PValue < 0.05
            ? "Avec p < 0,05, l'écart global a peu de chances d'être dû au hasard, mais 20 cas restent un petit échantillon : on interprète catégorie par catégorie."
            : "Avec p ≥ 0,05, l'écart global n'est pas statistiquement établi sur 20 cas : on s'appuie sur les cas qui changent de verdict et sur leur explication.").AppendLine();

        var changedRetrieval = a.Cases
            .Where(ca => bById.TryGetValue(ca.Id, out var cb) && !ca.Chunks.Select(x => x.DocId).SequenceEqual(cb.Chunks.Select(x => x.DocId)))
            .Select(ca => ca.Id).ToList();
        sb.AppendLine("## Contrôle de l'expérience").AppendLine();
        sb.AppendLine(changedRetrieval.Count == 0
            ? "Les documents remontés sont identiques dans les deux runs pour tous les cas : seule la génération a changé, la comparaison isole bien l'effet du prompt."
            : $"⚠ Documents remontés différents pour : {string.Join(", ", changedRetrieval)}. La recherche ne dépend pas du prompt : vérifier que l'index et la config sont identiques entre les runs.");
        return sb.ToString();
    }

    private static double? Rate(int k, int n) => n == 0 ? null : (double)k / n;

    private static string[] Row(string name, Aggregate x, Aggregate y) =>
    [
        name, $"{Fmt.Pct(x.PassRate)} ({x.Passed}/{x.Evaluated})", $"{Fmt.Pct(y.PassRate)} ({y.Passed}/{y.Evaluated})",
        Fmt.DeltaPts(x.PassRate, y.PassRate), Fmt.Dec(x.MeanScore), Fmt.Dec(y.MeanScore), Fmt.Delta(x.MeanScore, y.MeanScore),
    ];

    private static string Verdict(CaseResult c) =>
        c.Passed is null ? "n/é" : $"{(c.Passed.Value ? "✔" : "✘")} {Fmt.Dec(c.Score)}";
}
