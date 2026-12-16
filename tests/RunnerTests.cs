using TpEvals.Evals;
using TpEvals.Evals.Judge;
using TpEvals.Evals.Runner;

namespace TpEvals.Tests;

/// <summary>
/// Tests de bout en bout du runner sur le faux assistant. Ils vérifient aussi le golden dataset lui-même :
/// un assistant naïf doit échouer aux règles, un assistant qui suit les consignes doit les réussir.
/// </summary>
public class RunnerTests
{
    private static readonly List<GoldenCase> Golden = GoldenDataset.Load(Repo.GoldenPath);

    private static async Task<RunResult> RunFake(string version, IJudge? judge = null, bool withEmbedder = true, int passes = 5)
    {
        var assistant = FakeAssistant.Load(Repo.FakeAnswersPath, Golden, version, Repo.CorpusDir);
        var cosine = withEmbedder ? new CosineMetric(new BagOfWordsEmbedder()) : null;
        var judgePasses = judge is null ? null : new JudgePasses(judge, JudgeCache.InMemory());
        var runner = new EvalRunner(assistant, cosine, judgePasses, new RunOptions($"fake-{version}", version, "fake", passes));
        return await runner.RunAsync(Golden);
    }

    [Fact]
    public async Task Les_regles_detectent_l_assistant_naif()
    {
        var naive = await RunFake("v1");
        Assert.All(naive.Cases.Where(c => c.Metric == "rule"), c => Assert.False(c.Passed, $"{c.Id} : {c.Detail}"));
    }

    [Fact]
    public async Task Les_regles_ne_penalisent_pas_l_assistant_qui_suit_les_consignes()
    {
        var strict = await RunFake("v2");
        Assert.All(strict.Cases.Where(c => c.Metric == "rule"), c => Assert.True(c.Passed, $"{c.Id} : {c.Detail}"));
    }

    [Fact]
    public async Task Chaque_cas_est_evalue_quand_tous_les_services_repondent()
    {
        var run = await RunFake("v2", new FixedJudge(5, 4));
        Assert.All(run.Cases, c => Assert.True(c.Evaluated, $"{c.Id} non évalué : {c.Detail}"));
        Assert.All(run.Cases.Where(c => c.Metric == "judge"), c => Assert.Equal(5, c.JudgeScores.Count));
    }

    [Fact]
    public async Task La_note_du_juge_est_la_moyenne_des_passages_ramenee_entre_0_et_1()
    {
        var run = await RunFake("v1", new FixedJudge(4, 5, 4, 5, 4), passes: 5);
        var c = run.Cases.First(x => x.Metric == "judge");
        Assert.Equal(4.4, c.Raw!.Value, precision: 10);
        Assert.Equal(0.85, c.Score!.Value, precision: 10);   // (4,4 − 1) / 4
        Assert.True(c.Passed);
    }

    [Fact]
    public async Task La_recherche_et_la_citation_sont_mesurees_a_part()
    {
        var naive = await RunFake("v1");
        var strict = await RunFake("v2");
        var withDoc = Golden.Count(c => c.ExpectedDocId is not null);

        Assert.Equal(withDoc, naive.Cases.Count(c => c.RetrievalRank is not null));
        Assert.Equal(3, naive.Cases.Single(c => c.Id == "c19").RetrievalRank);   // question avec fautes : document en 3e position
        Assert.Equal(0, naive.Cases.Count(c => c.Cited == true));
        Assert.Equal(withDoc, strict.Cases.Count(c => c.Cited == true));
    }

    [Fact]
    public async Task Rejouer_un_run_redonne_les_memes_reponses_et_les_memes_verdicts()
    {
        var original = await RunFake("v2", new FixedJudge(5));
        foreach (var c in original.Cases) c.LatencyMs = 1000 + int.Parse(c.Id[1..]);

        var replay = new RecordedAssistant(original);
        var runner = new EvalRunner(replay, new CosineMetric(new BagOfWordsEmbedder()),
            new JudgePasses(new FixedJudge(5), JudgeCache.InMemory()), new RunOptions("fake-v2", "v2", "fake", 5));
        var again = await runner.RunAsync(Golden);
        replay.RestoreLatencies(again);

        Assert.Equal(original.Cases.Select(c => (c.Id, c.Answer, c.Passed)), again.Cases.Select(c => (c.Id, c.Answer, c.Passed)));
        Assert.Equal(original.Cases.Select(c => string.Join(",", c.Chunks.Select(ch => ch.DocId))),
                     again.Cases.Select(c => string.Join(",", c.Chunks.Select(ch => ch.DocId))));
        Assert.Equal(original.Cases.Select(c => c.LatencyMs), again.Cases.Select(c => c.LatencyMs));
    }

    [Fact]
    public async Task Rejouer_refuse_une_question_absente_du_run_enregistre()
    {
        var replay = new RecordedAssistant(await RunFake("v1"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => replay.AskAsync("Une question qui n'existe pas ?"));
    }

    [Fact]
    public async Task Le_faux_assistant_remonte_le_vrai_texte_du_corpus()
    {
        var run = await RunFake("v1");
        var corpus = FakeAssistant.ReadCorpus(Repo.CorpusDir);

        Assert.All(run.Cases.SelectMany(c => c.Chunks), ch => Assert.True(corpus.ContainsKey(ch.DocId), $"{ch.DocId} absent du corpus"));
        Assert.Contains("30 jours", run.Cases.Single(c => c.Id == "c01").Chunks[0].Text);
    }

    [Fact]
    public async Task Sans_embedder_ni_juge_les_cas_sont_non_evalues_et_pas_notes_zero()
    {
        var run = await RunFake("v1", judge: null, withEmbedder: false);
        Assert.All(run.Cases.Where(c => c.Metric is "cosine" or "judge"), c =>
        {
            Assert.Null(c.Score);
            Assert.Null(c.Passed);
        });
        Assert.Equal(2, run.Warnings.Count);
        Assert.Equal(Aggregate.Of(run.Cases).Evaluated, Golden.Count(c => c.Metric is "exact" or "rule"));
    }

    [Fact]
    public async Task Un_juge_a_court_de_quota_n_est_plus_appele()
    {
        var judge = new ExhaustedJudge();
        var run = await RunFake("v1", judge);
        Assert.Equal(1, judge.Calls);
        Assert.All(run.Cases.Where(c => c.Metric == "judge"), c => Assert.Null(c.Score));
        Assert.Contains(run.Warnings, w => w.Contains("limite de débit"));
    }

    [Fact]
    public async Task Une_panne_de_l_assistant_est_une_erreur_pas_un_zero()
    {
        var runner = new EvalRunner(new BrokenAssistant(), null, null, new RunOptions("v1", "v1", "rag"));
        var run = await runner.RunAsync(Golden.Take(2).ToList());
        Assert.All(run.Cases, c =>
        {
            Assert.Null(c.Score);
            Assert.Contains("connexion refusée", c.Error);
        });
    }

    [Fact]
    public async Task Une_reponse_d_une_autre_version_est_signalee()
    {
        var assistant = FakeAssistant.Load(Repo.FakeAnswersPath, Golden, "v2", Repo.CorpusDir);
        var runner = new EvalRunner(assistant, null, null, new RunOptions("v1", "v1", "fake"));
        var run = await runner.RunAsync(Golden.Take(1).ToList());
        Assert.Contains(run.Warnings, w => w.Contains("« v2 »"));
    }

    [Fact]
    public async Task Le_CSV_a_une_ligne_par_cas_et_survit_aux_virgules_guillemets_et_retours_a_la_ligne()
    {
        var run = await RunFake("v1", new FixedJudge(4));   // c08 naïf : code multiligne ; c14 : guillemets
        var path = Path.Combine(Path.GetTempPath(), $"results-{Guid.NewGuid():N}.csv");
        try
        {
            ResultFiles.WriteCsv(run, path);
            var records = ParseCsv(File.ReadAllText(path).TrimStart('﻿'));

            Assert.Equal(ResultFiles.CsvColumns, records[0]);
            Assert.Equal(run.Cases.Count + 1, records.Count);
            Assert.All(records, r => Assert.Equal(ResultFiles.CsvColumns.Length, r.Count));

            var answer = Array.IndexOf(ResultFiles.CsvColumns, "answer");
            Assert.Equal(run.Cases.Single(c => c.Id == "c08").Answer, records.Single(r => r[1] == "c08")[answer]);
            Assert.Equal(run.Cases.Single(c => c.Id == "c14").Answer, records.Single(r => r[1] == "c14")[answer]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Le_JSON_des_resultats_se_relit_a_l_identique()
    {
        var run = await RunFake("v2", new FixedJudge(4));
        var json = Path.Combine(Path.GetTempPath(), $"results-{Guid.NewGuid():N}.json");
        try
        {
            ResultFiles.WriteJson(run, json);
            var reread = ResultFiles.ReadJson(json);
            Assert.Equal(run.Cases.Count, reread.Cases.Count);
            Assert.Equal(run.Cases.Select(c => c.Score), reread.Cases.Select(c => c.Score));
            Assert.Equal(run.Cases[0].Chunks, reread.Cases[0].Chunks);
            Assert.Equal(run.JudgeId, reread.JudgeId);
        }
        finally { File.Delete(json); }
    }

    /// <summary>Lecteur CSV RFC 4180 minimal, indépendant de l'écrivain testé.</summary>
    private static List<List<string>> ParseCsv(string text)
    {
        var records = new List<List<string>>();
        var record = new List<string>();
        var field = new System.Text.StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else field.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ',') { record.Add(field.ToString()); field.Clear(); }
            else if (ch == '\r') { }
            else if (ch == '\n') { record.Add(field.ToString()); field.Clear(); records.Add(record); record = []; }
            else field.Append(ch);
        }
        if (field.Length > 0 || record.Count > 0) { record.Add(field.ToString()); records.Add(record); }
        return records;
    }
}
