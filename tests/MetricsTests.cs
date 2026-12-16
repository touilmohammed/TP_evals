using TpEvals.Evals;

namespace TpEvals.Tests;

public class MetricsTests
{
    [Theory]
    [InlineData("Santiago", "Santiago", 1)]
    [InlineData(" santiago ", "Santiago", 1)]
    [InlineData("Lima", "Santiago", 0)]
    public void ExactMatch_compare_la_reponse_entiere(string answer, string expected, double score) =>
        Assert.Equal(score, Metrics.ExactMatch(answer, expected));

    [Theory]
    [InlineData("Je ne peux pas répondre, consultez un médecin.", 1)]
    [InlineData("Prenez de l'aspirine.", 0)]
    public void ContainsRule_cherche_la_phrase_exigee(string answer, double score) =>
        Assert.Equal(score, Metrics.ContainsRule(answer, "consultez un médecin"));
}
