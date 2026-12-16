namespace TpEvals.Core;

/// <summary>
/// Analyse en composantes principales : résume des vecteurs de grande dimension par deux nombres,
/// en gardant les deux directions où ils diffèrent le plus.
/// </summary>
public static class Pca
{
    /// <param name="Points">Coordonnées de chaque vecteur sur la carte, dans l'ordre d'entrée.</param>
    /// <param name="Share">Part des différences entre vecteurs conservée par chaque axe (0 à 1).</param>
    public record Result((double X, double Y)[] Points, (double X, double Y) Share);

    public static Result Project(IReadOnlyList<float[]> vectors)
    {
        if (vectors.Count < 3)
            throw new ArgumentException("Il faut au moins trois vecteurs.");

        var centered = Center(vectors.Select(Normalize).ToArray());

        // Avec 46 vecteurs de 1024 nombres, la matrice des produits scalaires (46 x 46) suffit :
        // ses vecteurs propres donnent directement les coordonnées des points.
        var n = centered.Length;
        var gram = new double[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                gram[i, j] = Dot(centered[i], centered[j]);

        double total = 0;
        for (int i = 0; i < n; i++) total += gram[i, i];
        if (total < 1e-12) return new Result(new (double, double)[n], (0, 0));

        var (valueX, axisX) = MainDirection(gram);
        // On retire la première direction : la plus forte qui reste est la deuxième.
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                gram[i, j] -= valueX * axisX[i] * axisX[j];
        var (valueY, axisY) = MainDirection(gram);

        var points = new (double, double)[n];
        for (int i = 0; i < n; i++)
            points[i] = (axisX[i] * Math.Sqrt(valueX), axisY[i] * Math.Sqrt(valueY));
        return new Result(points, (valueX / total, valueY / total));
    }

    /// <summary>Puissance itérée : multiplier sans cesse un vecteur par la matrice le fait tendre vers sa direction principale.</summary>
    private static (double Value, double[] Direction) MainDirection(double[,] matrix)
    {
        var n = matrix.GetLength(0);
        var random = new Random(42); // départ fixe : la carte est la même à chaque lancement
        var direction = Enumerable.Range(0, n).Select(_ => random.NextDouble() - 0.5).ToArray();
        double value = 0;
        for (int step = 0; step < 5000; step++)
        {
            var next = new double[n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    next[i] += matrix[i, j] * direction[j];

            value = Math.Sqrt(Dot(next, next));
            if (value < 1e-12) return (0, new double[n]);
            for (int i = 0; i < n; i++) next[i] /= value;

            var change = next.Zip(direction, (a, b) => Math.Abs(a - b)).Max();
            direction = next;
            if (change < 1e-12) break;
        }
        return (value, direction);
    }

    // Le cosinus ignore la longueur des vecteurs : la carte doit l'ignorer aussi.
    private static double[] Normalize(float[] vector)
    {
        var norm = Math.Sqrt(vector.Sum(x => (double)x * x));
        return vector.Select(x => norm == 0 ? 0 : x / norm).ToArray();
    }

    private static double[][] Center(double[][] vectors)
    {
        var mean = Enumerable.Range(0, vectors[0].Length).Select(d => vectors.Average(v => v[d])).ToArray();
        return vectors.Select(v => v.Zip(mean, (x, m) => x - m).ToArray()).ToArray();
    }

    private static double Dot(double[] a, double[] b)
    {
        double sum = 0;
        for (int i = 0; i < a.Length; i++) sum += a[i] * b[i];
        return sum;
    }
}
