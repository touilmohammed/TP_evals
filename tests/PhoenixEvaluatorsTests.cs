using TpEvals.Evals.Judge;
using TpEvals.Evals.Runner;

namespace TpEvals.Tests;

public class PhoenixEvaluatorsTests
{
    private static Task<PhoenixEvaluator[]> LoadAsync() =>
        PhoenixEvaluator.LoadAsync(Path.Combine(Repo.Root, "src", "Evals", "prompts", "phoenix"));

    private static CaseResult Case(string metric = "judge", bool passed = true, string question = "Quel délai ?") => new()
    {
        Id = "c01", Category = "simple", Metric = metric, Passed = passed, Question = question, Expected = "REFERENCE-SECRETE", Answer = "30 jours",
        Chunks = [new ChunkInfo("remboursement", 0.7, "Le délai est de 30 jours.")],
    };

    [Fact]
    public async Task Le_prompt_contient_le_contexte_et_la_reponse_mais_pas_la_reference()
    {
        foreach (var evaluator in await LoadAsync())
        {
            var text = string.Join("\n", evaluator.BuildMessages(Case()).Select(m => m.Text));

            Assert.Contains("Le délai est de 30 jours.", text);
            Assert.Contains("Question du client : Quel délai ?", text);
            Assert.Contains("<output>\n30 jours\n</output>", text.ReplaceLineEndings("\n"));
            Assert.DoesNotContain("REFERENCE-SECRETE", text);
            Assert.DoesNotContain("{{", text);
        }
    }

    [Fact]
    public async Task Une_balise_ecrite_par_le_client_n_est_pas_remplacee()
    {
        var evaluator = (await LoadAsync())[0];

        Assert.Contains("client : {{output}}", evaluator.BuildMessages(Case(question: "{{output}}"))[0].Text);
    }

    [Theory]
    [InlineData("""{"explanation": "ok", "label": "grounded"}""", 1)]
    [InlineData("""Voici : {"explanation": "ko", "label": "Hallucinated"}""", 0)]
    public async Task Lit_l_etiquette(string raw, int expected) =>
        Assert.Equal(expected, (await LoadAsync())[0].Parse(raw).Score);

    [Theory]
    [InlineData(null)]
    [InlineData("grounded")]
    [InlineData("""{"label": "peut-être"}""")]
    [InlineData("""{"label": }""")]
    public async Task Refuse_une_reponse_illisible(string? raw)
    {
        var evaluator = (await LoadAsync())[0];

        Assert.Throws<JudgeFormatException>(() => evaluator.Parse(raw));
    }

    [Fact]
    public async Task Redemande_quand_l_etiquette_est_inconnue()
    {
        var chat = new ScriptedChatClient(() => """{"label": "bof"}""", () => """{"explanation": "ok", "label": "grounded"}""");
        var evaluator = (await LoadAsync())[0];

        var verdict = await new LlmJudge(chat, "test", "").AskAsync(evaluator.BuildMessages(Case()), evaluator.Parse);

        Assert.Equal(1, verdict.Score);
        Assert.Equal(2, chat.Calls);
    }

    [Fact]
    public void Le_rapport_compte_les_desaccords_et_les_detaille()
    {
        JudgeVerdict good = new(1, "fidèle"), bad = new(0, "inventé");
        EvaluatorComparison.Item[] items =
        [
            new(Case(), [new(5, "parfait")], good, good, 4),                 // accord, réussi
            new(Case(), [new(1, "faux")], bad, good, 4),                     // accord, raté
            new(Case("rule", passed: false), [new(2, "faux")], good, good, 4), // désaccord, la règle donne raison à notre juge
            new(Case(), [new(5, "parfait")], good, bad, 4),                  // désaccord
        ];

        var report = EvaluatorComparison.Report("v1", "a", "b", items);

        Assert.Contains("**Les deux réunis** | 2/4 (50 %)", report);
        Assert.Contains("1 réponse(s) acceptée(s) par notre juge seul, 1 par Phoenix seul", report);
        Assert.Contains("notre juge donne le même verdict dans 1 cas, Phoenix dans 0", report);
        Assert.Equal(2, report.Split("### c01").Length - 1);
    }

    [Fact]
    public void Le_cache_rend_tous_les_passages_d_une_meme_reponse()
    {
        var cache = JudgeCache.InMemory();
        cache.Put(JudgeCache.Key("v1", "c01", 1, "j"), "30 jours", new(5, ""));
        cache.Put(JudgeCache.Key("v1", "c01", 2, "j"), "30 jours", new(3, ""));

        Assert.Equal([5, 3], cache.AllPasses("v1", "c01", "j", "30 jours").Select(v => v.Score));
        Assert.Empty(cache.AllPasses("v1", "c01", "j", "autre réponse"));
    }
}
