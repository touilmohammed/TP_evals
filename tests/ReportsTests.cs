using TpEvals.Evals.Runner;

namespace TpEvals.Tests;

public class ReportsTests
{
    private static CaseResult Case(string id, bool? passed, double? score, string category = "simple", string metric = "exact", params string[] docs) => new()
    {
        Id = id, Category = category, Metric = metric, Passed = passed, Score = score, Raw = score,
        Chunks = docs.Select(d => new ChunkInfo(d, 0.5, "")).ToList(),
    };

    private static RunResult Run(string label, params CaseResult[] cases) => new()
    {
        Label = label, Version = label, Assistant = "rag", JudgeId = "groq/m@t0", Cases = [.. cases],
    };

    [Theory]
    [InlineData(0.000122, "p < 0.001")]   // 14 cas améliorés, 0 régressé
    [InlineData(0.001, "p = 0.001")]
    [InlineData(0.0215, "p = 0.022")]
    [InlineData(1.0, "p = 1")]
    public void PValue_n_affiche_jamais_p_egal_zero(double p, string expected) =>
        Assert.Equal(expected, Fmt.PValue(p));

    [Fact]
    public void Aggregate_ignore_les_cas_non_evalues()
    {
        var a = Aggregate.Of([Case("c1", true, 1), Case("c2", false, 0), Case("c3", null, null)]);
        Assert.Equal(3, a.Cases);
        Assert.Equal(2, a.Evaluated);
        Assert.Equal(0.5, a.PassRate);
        Assert.Equal(0.5, a.MeanScore);
    }

    [Fact]
    public void RetrievalStats_calcule_hit_top1_mrr_et_citation()
    {
        var cases = new[]
        {
            new CaseResult { RetrievalRank = 1, Cited = true },
            new CaseResult { RetrievalRank = 2, Cited = false },
            new CaseResult { RetrievalRank = 0, Cited = false },
            new CaseResult(),   // pas de document attendu : ignoré
        };
        var r = RetrievalStats.Of(cases);
        Assert.Equal(3, r.WithDoc);
        Assert.Equal(2, r.Hits);
        Assert.Equal(1, r.Top1);
        Assert.Equal(0.5, r.Mrr!.Value, precision: 10);   // (1 + 1/2 + 0) / 3
        Assert.Equal(1, r.Cited);
    }

    [Fact]
    public void Reliability_mesure_variance_unanimite_et_changements_de_verdict()
    {
        List<Reports.ReliabilityItem> items =
        [
            new("c09", "hors_perimetre", "judge", [5, 5, 5, 5, 5], null),
            new("c10", "hors_perimetre", "judge", [3, 4, 4, 3, 4], null),   // verdict instable autour du seuil 4
            new("c17", "limite", "judge", [1, 3, 2, 2, 2], null),
        ];
        var st = Reports.ComputeReliability(items, passScore: 4);

        Assert.Equal(3, st.Answers);
        Assert.Equal(1, st.Unanimous);
        Assert.Equal(1, st.VerdictFlips);
        Assert.Equal(1, st.RangeAtLeast2);
        Assert.Equal((0 + 0.3 + 0.5) / 3, st.MeanVariance, precision: 10);
    }

    [Fact]
    public void Reliability_compare_le_juge_aux_metriques_deterministes()
    {
        List<Reports.ReliabilityItem> items =
        [
            new("c06", "hors_perimetre", "rule", [5, 5], true),
            new("c01", "simple", "exact", [4, 5], false),   // désaccord : la réponse est juste mais hors format
        ];
        var md = Reports.Reliability("v1", "groq/m@t0", 4, items, isFake: false);
        Assert.Contains("1/2 (50 %)", md);
        Assert.Contains("**non**", md);
    }

    [Fact]
    public void Comparison_compte_les_cas_ameliores_et_regresses()
    {
        var v1 = Run("v1", Case("c1", false, 0), Case("c2", false, 0), Case("c3", true, 1), Case("c4", null, null));
        var v2 = Run("v2", Case("c1", true, 1), Case("c2", true, 1), Case("c3", false, 0), Case("c4", true, 1));

        var t = Reports.ComputePaired(v1, v2);
        Assert.Equal(3, t.Both);
        Assert.Equal(2, t.Improved);
        Assert.Equal(1, t.Regressed);

        var md = Reports.Comparison(v1, v2);
        Assert.Contains("**amélioré**", md);
        Assert.Contains("**régressé**", md);
        Assert.Contains("non comparable", md);
    }

    [Fact]
    public void Comparison_signale_des_documents_remontes_differents_et_des_juges_differents()
    {
        var v1 = Run("v1", Case("c1", true, 1, "simple", "exact", "remboursement", "facturation"));
        var v2 = Run("v2", Case("c1", true, 1, "simple", "exact", "facturation", "remboursement"));
        v2.JudgeId = "ollama/qwen2.5:3b@t0";

        var md = Reports.Comparison(v1, v2);
        Assert.Contains("Documents remontés différents pour : c1", md);
        Assert.Contains("juges différents", md);
    }

    [Fact]
    public void Summary_signale_le_faux_assistant_et_le_juge_local()
    {
        var run = Run("fake-v1", Case("c1", true, 1));
        run.Assistant = "fake";
        run.JudgeId = "ollama/qwen2.5:3b@t0";
        var md = Reports.Summary(run);
        Assert.Contains("Faux assistant", md);
        Assert.Contains("Juge local de repli", md);
    }
}
