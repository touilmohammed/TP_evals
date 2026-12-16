using TpEvals.Core;

namespace TpEvals.Tests;

public class VecTests
{
    [Theory]
    [InlineData(new float[] { 1, 2 }, new float[] { 2, 4 }, 1)]    // même direction
    [InlineData(new float[] { 1, 0 }, new float[] { 0, 1 }, 0)]    // perpendiculaires
    [InlineData(new float[] { 1, 0 }, new float[] { -1, 0 }, -1)]  // opposés
    [InlineData(new float[] { 0, 0 }, new float[] { 1, 0 }, 0)]    // vecteur nul
    public void Cosine_renvoie_la_valeur_attendue(float[] a, float[] b, double expected) =>
        Assert.Equal(expected, Vec.Cosine(a, b), precision: 6);

    [Fact]
    public void Cosine_refuse_des_dimensions_differentes() =>
        Assert.Throws<ArgumentException>(() => Vec.Cosine([1, 2], [1, 2, 3]));
}
