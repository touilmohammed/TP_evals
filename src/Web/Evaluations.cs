using TpEvals.Evals.Runner;

namespace TpEvals.Web;

public record Part(string Cle, int Cas, int V1, int V2);
public record CoteVue(bool Reussi, string Reponse, string Detail, List<int> Notes, long DureeMs);
public record CasVue(string Id, string Categorie, string Metrique, string Question, string Attendu, CoteVue V1, CoteVue V2);
public record EvaluationsVue(
    int Cas, int ReussisV1, int ReussisV2, int Ameliores, int Regresses, double P, DateTime Date, string? Juge,
    List<Part> Metriques, List<Part> Diagnostics, List<Part> Categories, List<CasVue> Liste);

/// <summary>Prépare la comparaison v1 / v2 à partir des fichiers de results/ : des totaux, aucune nouvelle note.</summary>
public static class Evaluations
{
    public static EvaluationsVue Lire(string dossier, string labelA, string labelB)
    {
        var a = ResultFiles.ReadJson(ResultFiles.JsonPath(dossier, labelA));
        var b = ResultFiles.ReadJson(ResultFiles.JsonPath(dossier, labelB));
        var parId = b.Cases.ToDictionary(c => c.Id);
        var paires = a.Cases.Where(c => parId.ContainsKey(c.Id)).Select(c => (A: c, B: parId[c.Id])).ToList();
        var test = Reports.ComputePaired(a, b);

        List<Part> Grouper(Func<CaseResult, string> cle) =>
            [.. paires.GroupBy(p => cle(p.A)).Select(g =>
                new Part(g.Key, g.Count(), g.Count(p => p.A.Passed == true), g.Count(p => p.B.Passed == true)))];

        var avecDocument = paires.Where(p => p.A.ExpectedDocId is not null).ToList();
        List<Part> diagnostics =
        [
            new("trouve", avecDocument.Count,
                avecDocument.Count(p => p.A.RetrievalRank > 0), avecDocument.Count(p => p.B.RetrievalRank > 0)),
            new("cite", avecDocument.Count,
                avecDocument.Count(p => p.A.Cited == true), avecDocument.Count(p => p.B.Cited == true)),
        ];

        return new EvaluationsVue(
            paires.Count, paires.Count(p => p.A.Passed == true), paires.Count(p => p.B.Passed == true),
            test.Improved, test.Regressed, test.PValue, b.StartedAt, b.JudgeId,
            Grouper(c => c.Metric), diagnostics, Grouper(c => c.Category),
            [.. paires.Select(p => new CasVue(
                p.A.Id, p.A.Category, p.A.Metric, p.A.Question, p.A.Expected, Cote(p.A), Cote(p.B)))]);
    }

    private static CoteVue Cote(CaseResult c) =>
        new(c.Passed == true, c.Answer, c.Detail, c.JudgeScores, c.LatencyMs);
}
