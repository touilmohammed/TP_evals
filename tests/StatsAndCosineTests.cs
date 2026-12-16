using TpEvals.Evals;
using TpEvals.Evals.Runner;

namespace TpEvals.Tests;

public class StatsTests
{
    [Fact]
    public void Variance_d_echantillon()
    {
        Assert.Equal(0, Stats.SampleVariance([4, 4, 4, 4, 4]));
        Assert.Equal(1.0 / 3, Stats.SampleVariance([4, 5, 4, 5]), precision: 10);   // moyenne 4,5 ; somme des carrés 1 ; divisée par n − 1 = 3
        Assert.Equal(2.5, Stats.SampleVariance([1, 2, 3, 4, 5]), precision: 10);
        Assert.Equal(0, Stats.SampleVariance([3]));
    }

    [Theory]
    [InlineData(0, 0, 1.0)]
    [InlineData(7, 0, 0.015625)]      // 2 × (1/2)^7
    [InlineData(3, 3, 1.0)]
    [InlineData(5, 1, 0.21875)]       // 2 × (1 + 6) / 64
    [InlineData(1, 5, 0.21875)]       // test symétrique
    public void McNemar_exact(int b, int c, double p) =>
        Assert.Equal(p, Stats.McNemarExactP(b, c), precision: 10);

    [Fact]
    public void Mediane() => Assert.Equal(2.5, Stats.Median([4, 1, 3, 2]));
}

public class CosineMetricTests
{
    [Fact]
    public async Task Cosinus_vaut_1_pour_les_memes_mots()
    {
        var metric = new CosineMetric(new BagOfWordsEmbedder());
        Assert.Equal(1, await metric.ScoreAsync("Résiliez depuis Mon compte.", "résiliez depuis mon compte"), precision: 6);
    }

    [Fact]
    public async Task Les_citations_ne_changent_pas_le_cosinus()
    {
        var metric = new CosineMetric(new BagOfWordsEmbedder());
        var without = await metric.ScoreAsync("Résiliez depuis Mon compte.", "Résiliez à tout moment depuis Mon compte.");
        var with = await metric.ScoreAsync("Résiliez depuis Mon compte. [annulation-abonnement]", "Résiliez à tout moment depuis Mon compte.");
        Assert.Equal(without, with, precision: 10);
    }

    [Fact]
    public async Task Une_reponse_vide_vaut_0_sans_appeler_l_embedder()
    {
        var embedder = new BagOfWordsEmbedder();
        Assert.Equal(0, await new CosineMetric(embedder).ScoreAsync("  [remboursement] ", "référence"));
        Assert.Empty(embedder.Calls);
    }

    [Fact]
    public async Task La_reference_n_est_vectorisee_qu_une_fois()
    {
        var embedder = new BagOfWordsEmbedder();
        var metric = new CosineMetric(embedder);
        await metric.ScoreAsync("réponse un", "référence");
        await metric.ScoreAsync("réponse deux", "référence");
        Assert.Equal(1, embedder.Calls.Count(c => c == "référence"));
    }
}
