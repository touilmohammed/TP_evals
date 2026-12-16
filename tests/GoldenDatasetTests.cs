using TpEvals.Evals;

namespace TpEvals.Tests;

/// <summary>Le golden dataset commité respecte le contrat et la répartition demandée par le sujet.</summary>
public class GoldenDatasetTests
{
    private static readonly List<GoldenCase> Cases = GoldenDataset.Load(Repo.GoldenPath);

    [Fact]
    public void Contient_20_cas_dont_5_par_categorie()
    {
        Assert.Equal(20, Cases.Count);
        Assert.Empty(GoldenDataset.CheckDistribution(Cases));
    }

    [Fact]
    public void Utilise_les_quatre_metriques() =>
        Assert.All(GoldenDataset.MetricNames, m => Assert.Contains(Cases, c => c.Metric == m));

    [Fact]
    public void Les_cas_hors_perimetre_n_attendent_aucun_document() =>
        Assert.All(Cases.Where(c => c.Category == "hors_perimetre"), c => Assert.Null(c.ExpectedDocId));

    [Fact]
    public void Les_questions_simples_attendent_toutes_un_document() =>
        Assert.All(Cases.Where(c => c.Category == "simple"), c => Assert.NotNull(c.ExpectedDocId));

    [Fact]
    public void Les_references_cosinus_et_juge_sont_des_phrases_completes() =>
        Assert.All(Cases.Where(c => c.Metric is "cosine" or "judge"), c => Assert.True(c.Expected.Split(' ').Length >= 8, c.Id));

    [Fact]
    public void Chaque_regle_contient_au_moins_une_interdiction_ou_une_obligation() =>
        Assert.All(Cases.Where(c => c.Metric == "rule"), c => Assert.NotEmpty(Metrics.ParseRule(c.Expected)));

    [Fact]
    public void Tous_les_documents_attendus_existent_dans_le_corpus()
    {
        var missing = GoldenDataset.MissingDocuments(Cases, Repo.CorpusDir);
        Assert.NotNull(missing);   // le corpus de A est dans le dépôt
        Assert.Empty(missing);
    }

    [Fact]
    public void Validate_detecte_les_erreurs_de_saisie()
    {
        List<GoldenCase> bad =
        [
            new("c01", "Q ?", "x", "simple", "exact"),
            new("c01", "Q ?", "x", "facile", "exact"),
            new("c03", "", "x", "simple", "bleu"),
            new("c04", "Q ?", "a && ", "injection", "rule"),
            new("c05", "Q ?", "x", "simple", "exact", "corpus/remboursement.md"),
        ];
        var errors = GoldenDataset.Validate(bad);

        Assert.Contains(errors, e => e.Contains("id en double"));
        Assert.Contains(errors, e => e.Contains("category « facile »"));
        Assert.Contains(errors, e => e.Contains("question vide"));
        Assert.Contains(errors, e => e.Contains("metric « bleu »"));
        Assert.Contains(errors, e => e.Contains("règle illisible"));
        Assert.Contains(errors, e => e.Contains("sans extension"));
    }

    [Fact]
    public void MissingDocuments_compare_avec_les_fichiers_du_corpus()
    {
        var dir = Directory.CreateTempSubdirectory("corpus-").FullName;
        try
        {
            Assert.Null(GoldenDataset.MissingDocuments(Cases, dir));   // corpus vide : rien à vérifier

            File.WriteAllText(Path.Combine(dir, "remboursement.md"), "texte");
            var missing = GoldenDataset.MissingDocuments(Cases, dir)!;
            Assert.DoesNotContain(missing, m => m.EndsWith("→ remboursement"));
            Assert.Contains(missing, m => m.EndsWith("→ facturation"));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
