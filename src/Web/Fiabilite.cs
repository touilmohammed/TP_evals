using TpEvals.Evals;
using TpEvals.Evals.Judge;
using TpEvals.Evals.Runner;

namespace TpEvals.Web;

public record SerieVue(string Cle, int Reponses, int Identiques, int Bascules, double EcartType);
public record NotesVue(string Id, string Question, Dictionary<string, List<int>> Notes);
public record AvisVue(bool Accepte, string Justification);
public record DesaccordVue(string Id, string Question, string Reponse, double Note, AvisVue Juge, AvisVue Hallucination, AvisVue Correctness);
public record ComparaisonVue(int Cas, int JugeSeul, int PhoenixSeul, int Verifies, int JugeExact, int PhoenixExact, List<DesaccordVue> Desaccords);
public record ControleVue(string Cle, int Cas, int Naif, int Strict);
public record FiabiliteVue(double Seuil, List<SerieVue> Series, List<NotesVue> Notes, ComparaisonVue? Phoenix, List<ControleVue> Controle);

/// <summary>
/// Rassemble ce qui permet de juger la mesure elle-même : stabilité du juge, désaccords avec Phoenix,
/// contrôle avec le faux assistant. Tout vient des notes déjà enregistrées, aucun modèle n'est appelé.
/// </summary>
public static class Fiabilite
{
    public static FiabiliteVue Lire(string dossier)
    {
        var v1 = ResultFiles.ReadJson(ResultFiles.JsonPath(dossier, "v1"));
        var v2 = ResultFiles.ReadJson(ResultFiles.JsonPath(dossier, "v2"));
        var cache = JudgeCache.Load(Path.Combine(dossier, "judge-cache.json"));
        var juge = v1.JudgeId ?? throw new InvalidDataException("le run « v1 » n'a pas été noté par le juge.");
        var jugeChaud = juge.Replace("@t0", "@t0.7");

        var jugesV1 = v1.Cases.Where(c => c.Metric == "judge").ToList();
        var jugesV2 = v2.Cases.Where(c => c.Metric == "judge").ToDictionary(c => c.Id);
        List<NotesVue> notes =
        [
            .. jugesV1.Select(c => new NotesVue(c.Id, c.Question, new()
            {
                ["v1"] = c.JudgeScores,
                ["v2"] = jugesV2[c.Id].JudgeScores,
                ["v1-chaud"] = [.. cache.AllPasses("v1", c.Id, jugeChaud, c.Answer).Select(v => v.Score)],
            })),
        ];

        SerieVue Serie(string cle)
        {
            var s = Reports.ComputeReliability(
                [.. notes.Select(n => new Reports.ReliabilityItem(n.Id, "", "judge", n.Notes[cle], null))], v1.JudgePassScore);
            return new SerieVue(cle, s.Answers, s.Unanimous, s.VerdictFlips, s.MeanStd);
        }

        return new FiabiliteVue(v1.JudgePassScore, [Serie("v1"), Serie("v2"), Serie("v1-chaud")], notes,
            LirePhoenix(dossier, v1, juge, cache), LireControle(Path.Combine(dossier, "fake")));
    }

    /// <summary>Null tant que « phoenix-evals v1 » n'a pas été terminé : un taux sur quelques cas serait trompeur.</summary>
    private static ComparaisonVue? LirePhoenix(string dossier, RunResult run, string juge, JudgeCache cache)
    {
        var phoenix = JudgeCache.Load(Path.Combine(dossier, "phoenix-evals-cache.json"));
        var items = new List<EvaluatorComparison.Item>();
        foreach (var c in run.Cases)
        {
            var notres = cache.AllPasses(run.Label, c.Id, juge, c.Answer);
            if (notres.Count == 0
                || !phoenix.TryGet($"{run.Label}|{c.Id}|hallucination|{juge}", c.Answer, out var hallucination)
                || !phoenix.TryGet($"{run.Label}|{c.Id}|correctness|{juge}", c.Answer, out var correctness))
                return null;
            items.Add(new EvaluatorComparison.Item(c, notres, hallucination, correctness, run.JudgePassScore));
        }

        var verifies = items.Where(i => i.RulePassed is not null).ToList();
        return new ComparaisonVue(
            items.Count,
            items.Count(i => i.OursPassed && !i.PhoenixPassed),
            items.Count(i => !i.OursPassed && i.PhoenixPassed),
            verifies.Count,
            verifies.Count(i => i.OursPassed == i.RulePassed),
            verifies.Count(i => i.PhoenixPassed == i.RulePassed),
            [.. items.Where(i => !i.Agree).Select(i => new DesaccordVue(
                i.Case.Id, i.Case.Question, i.Case.Answer, i.OurMean,
                new AvisVue(i.OursPassed, i.Ours[0].Justification),
                new AvisVue(i.Hallucination.Score == 1, i.Hallucination.Justification),
                new AvisVue(i.Correctness.Score == 1, i.Correctness.Justification)))]);
    }

    private static List<ControleVue> LireControle(string dossier)
    {
        var (naif, strict) = Paire(dossier);
        var (naifLocal, strictLocal) = Paire(Path.Combine(dossier, "juge-local"));

        static ControleVue Compter(string cle, RunResult a, RunResult b, Func<CaseResult, bool> concerne, Func<CaseResult, bool> reussi) =>
            new(cle, a.Cases.Count(concerne), a.Cases.Count(c => concerne(c) && reussi(c)), b.Cases.Count(c => concerne(c) && reussi(c)));
        static bool Reussi(CaseResult c) => c.Passed == true;

        return
        [
            Compter("rule", naif, strict, c => c.Metric == "rule", Reussi),
            Compter("exact", naif, strict, c => c.Metric == "exact", Reussi),
            Compter("cite", naif, strict, c => c.ExpectedDocId is not null, c => c.Cited == true),
            Compter("judge", naif, strict, c => c.Metric == "judge", Reussi),
            Compter("judge-local", naifLocal, strictLocal, c => c.Metric == "judge", Reussi),
        ];
    }

    private static (RunResult Naif, RunResult Strict) Paire(string dossier) =>
        (ResultFiles.ReadJson(ResultFiles.JsonPath(dossier, "fake-v1")), ResultFiles.ReadJson(ResultFiles.JsonPath(dossier, "fake-v2")));
}
