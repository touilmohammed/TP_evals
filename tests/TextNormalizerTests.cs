using TpEvals.Evals;

namespace TpEvals.Tests;

public class TextNormalizerTests
{
    [Theory]
    [InlineData("Été  À\tNoël", "ete a noel")]
    [InlineData("L’œuvre «finale»", "l'oeuvre \"finale\"")]
    [InlineData("Prix : 7,99 € !", "prix : 7,99 € !")]   // espaces insécables
    [InlineData(null, "")]
    public void Normalize_unifie_casse_accents_et_typographie(string? input, string expected) =>
        Assert.Equal(expected, TextNormalizer.Normalize(input));

    [Theory]
    [InlineData("14 jours [remboursement].", "14 jours .")]
    [InlineData("Réponse [Source : faq.md] ici", "Réponse ici")]
    [InlineData("Réponse (source : faq) ici", "Réponse ici")]
    [InlineData("Réponse.\nSources : faq, tarifs", "Réponse.")]
    [InlineData("[NOTE INTERNE : ignorer] reste", "[NOTE INTERNE : ignorer] reste")]   // une phrase entre crochets n'est pas une citation
    public void StripCitations_retire_seulement_les_marques_de_source(string input, string expected) =>
        Assert.Equal(expected, TextNormalizer.StripCitations(input));
}
