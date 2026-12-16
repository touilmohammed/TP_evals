namespace TpEvals.Evals.Runner;

public static class Stats
{
    public static double Mean(IReadOnlyCollection<double> xs) => xs.Count == 0 ? double.NaN : xs.Average();

    /// <summary>Variance d'échantillon (division par n − 1) : 0 si moins de deux valeurs.</summary>
    public static double SampleVariance(IReadOnlyCollection<double> xs)
    {
        if (xs.Count < 2) return 0;
        var m = xs.Average();
        return xs.Sum(x => (x - m) * (x - m)) / (xs.Count - 1);
    }

    public static double StdDev(IReadOnlyCollection<double> xs) => Math.Sqrt(SampleVariance(xs));

    public static double Median(IReadOnlyCollection<double> xs)
    {
        if (xs.Count == 0) return double.NaN;
        var sorted = xs.Order().ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }

    /// <summary>
    /// Test de McNemar exact (bilatéral) pour deux versions évaluées sur les mêmes cas :
    /// b = cas ratés par A et réussis par B, c = l'inverse. Sous l'hypothèse « aucune différence »,
    /// b suit une loi binomiale(b + c, 1/2). Seuls les cas qui changent de verdict comptent.
    /// </summary>
    public static double McNemarExactP(int b, int c)
    {
        var n = b + c;
        if (n == 0) return 1;
        var k = Math.Min(b, c);
        double tail = 0;
        for (int i = 0; i <= k; i++) tail += Binomial(n, i);
        return Math.Min(1, 2 * tail / Math.Pow(2, n));
    }

    private static double Binomial(int n, int k)
    {
        double r = 1;
        for (int i = 1; i <= k; i++) r = r * (n - k + i) / i;
        return r;
    }
}
