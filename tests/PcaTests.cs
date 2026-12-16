using TpEvals.Core;

namespace TpEvals.Tests;

public class PcaTests
{
    [Fact]
    public void Deux_groupes_distincts_restent_separes()
    {
        var points = Pca.Project([[1, 0.1f, 0, 0], [1, 0, 0.1f, 0], [0, 0, 0.1f, 1], [0, 0.1f, 0, 1]]).Points;

        Assert.True(Distance(points[0], points[1]) < Distance(points[0], points[2]));
        Assert.True(Distance(points[2], points[3]) < Distance(points[1], points[3]));
    }

    [Fact]
    public void Des_vecteurs_qui_tiennent_dans_un_plan_gardent_leurs_distances()
    {
        // Quatre vecteurs de longueur 1 dans un plan : deux axes suffisent à tout représenter.
        float[][] vectors = [[1, 0, 0], [0, 1, 0], [-1, 0, 0], [0.6f, 0.8f, 0]];
        var result = Pca.Project(vectors);

        Assert.Equal(1, result.Share.X + result.Share.Y, 6);
        for (int i = 0; i < vectors.Length; i++)
            for (int j = 0; j < vectors.Length; j++)
            {
                var expected = Math.Sqrt(vectors[i].Zip(vectors[j], (a, b) => Math.Pow(a - b, 2)).Sum());
                Assert.Equal(expected, Distance(result.Points[i], result.Points[j]), 5);
            }
    }

    [Fact]
    public void La_longueur_des_vecteurs_ne_change_pas_la_carte()
    {
        var points = Pca.Project([[1, 0, 0], [5, 0, 0], [0, 1, 0], [0, 0, 1]]).Points;

        Assert.Equal(0, Distance(points[0], points[1]), 6);
    }

    [Fact]
    public void Des_vecteurs_identiques_donnent_un_seul_point()
    {
        var result = Pca.Project([[1, 2], [1, 2], [1, 2]]);

        Assert.All(result.Points, p => Assert.Equal((0, 0), p));
    }

    private static double Distance((double X, double Y) a, (double X, double Y) b) =>
        Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
}
