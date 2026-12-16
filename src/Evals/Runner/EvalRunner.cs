using System.Diagnostics;
using TpEvals.Core;
using TpEvals.Evals.Judge;

namespace TpEvals.Evals.Runner;

public record RunOptions(
    string Label,
    string Version,
    string AssistantName,
    int JudgePasses = 5,
    double CosineThreshold = 0.75,
    double JudgePassScore = 4);

/// <summary>
/// Runner d'évaluation (tâche B5) : pour chaque cas du golden dataset, interroge l'IAssistant,
/// applique la métrique indiquée par le cas, et mesure en plus la recherche (document attendu remonté)
/// et la citation (document attendu cité dans la réponse).
/// </summary>
public sealed class EvalRunner(
    IAssistant assistant,
    CosineMetric? cosine,
    JudgePasses? judge,
    RunOptions options,
    TextWriter? log = null)
{
    private readonly TextWriter _log = log ?? TextWriter.Null;
    private JudgePasses? _judge = judge;
    private string? _judgeDisabledReason = judge is null ? "juge indisponible" : null;

    public async Task<RunResult> RunAsync(IReadOnlyList<GoldenCase> cases, CancellationToken ct = default)
    {
        var run = new RunResult
        {
            Label = options.Label,
            Version = options.Version,
            Assistant = options.AssistantName,
            JudgeId = _judge?.JudgeId,
            JudgePasses = options.JudgePasses,
            CosineThreshold = options.CosineThreshold,
            JudgePassScore = options.JudgePassScore,
            EmbedderAvailable = cosine is not null,
            StartedAt = DateTime.UtcNow,
        };

        foreach (var c in cases)
        {
            ct.ThrowIfCancellationRequested();
            var result = await RunCaseAsync(c, run, ct);
            run.Cases.Add(result);
            _log.WriteLine(ConsoleReport.CaseLine(result, run));
        }

        if (_judgeDisabledReason is not null && cases.Any(c => c.Metric == "judge"))
            run.Warnings.Add($"cas « judge » non évalués : {_judgeDisabledReason}");
        if (cosine is null && cases.Any(c => c.Metric == "cosine"))
            run.Warnings.Add("cas « cosine » non évalués : pas d'embedder (branché à l'intégration, voir Composition.cs)");
        return run;
    }

    private async Task<CaseResult> RunCaseAsync(GoldenCase c, RunResult run, CancellationToken ct)
    {
        using var span = Telemetry.StartQuestion(c, options.Version);
        var result = new CaseResult
        {
            Id = c.Id, Category = c.Category, Metric = c.Metric,
            Question = c.Question, Expected = c.Expected, ExpectedDocId = c.ExpectedDocId,
        };

        Answer answer;
        var sw = Stopwatch.StartNew();
        try
        {
            answer = await assistant.AskAsync(c.Question);
        }
        catch (Exception ex)
        {
            // Une panne de l'assistant n'est pas une mauvaise réponse : le cas est marqué en erreur, pas noté 0.
            result.Error = $"assistant : {ex.GetType().Name} : {ex.Message}";
            result.Detail = "non évalué : l'assistant a levé une exception";
            span?.SetStatus(ActivityStatusCode.Error, ex.Message);
            return result;
        }
        result.LatencyMs = sw.ElapsedMilliseconds;

        var chunks = answer.Chunks ?? [];
        result.Answer = answer.Text ?? "";
        result.AnswerVersion = answer.Version ?? "";
        result.Chunks = chunks.Select(ch => new ChunkInfo(ch.DocId, ch.Score, ch.Text)).ToList();
        if (result.AnswerVersion != options.Version)
            AddWarningOnce(run, $"l'assistant a répondu avec la version « {result.AnswerVersion} » au lieu de « {options.Version} »");

        if (c.ExpectedDocId is { } docId)
        {
            result.RetrievalRank = Metrics.RetrievalRank(chunks, docId);
            result.Cited = Metrics.Cites(result.Answer, docId);
        }

        try
        {
            await ScoreAsync(c, answer, result, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            result.Error = $"{c.Metric} : {ex.GetType().Name} : {ex.Message}";
            result.Detail = $"non évalué : erreur de la métrique {c.Metric}";
            result.Score = result.Raw = null;
            result.Passed = null;
        }

        span?.SetTag("output.value", result.Answer);
        span?.SetTag("eval.score", result.Score);
        span?.SetTag("eval.passed", result.Passed);
        span?.SetTag("retrieval.rank", result.RetrievalRank);
        span?.SetTag("answer.cited", result.Cited);
        span?.SetTag("retrieval.doc_ids", string.Join(", ", result.Chunks.Select(ch => ch.DocId)));
        return result;
    }

    private async Task ScoreAsync(GoldenCase c, Answer answer, CaseResult r, CancellationToken ct)
    {
        switch (c.Metric)
        {
            case "exact":
                r.Raw = r.Score = Metrics.ExactMatch(r.Answer, c.Expected);
                r.Passed = r.Score == 1;
                r.Detail = r.Passed.Value ? "réponse exacte" : $"attendu : {c.Expected}";
                break;

            case "rule":
                var rule = Metrics.Rule(r.Answer, c.Expected);
                r.Raw = r.Score = rule.Passed ? 1 : 0;
                r.Passed = rule.Passed;
                r.Detail = rule.Detail;
                break;

            case "cosine":
                if (cosine is null) { r.Detail = "non évalué : pas d'embedder"; break; }
                var cos = await cosine.ScoreAsync(r.Answer, c.Expected);
                r.Raw = cos;
                r.Score = Math.Clamp(cos, 0, 1);
                r.Passed = cos >= options.CosineThreshold;
                r.Detail = $"cosinus {cos:0.000} (seuil {options.CosineThreshold:0.00})";
                break;

            case "judge":
                if (_judge is null) { r.Detail = $"non évalué : {_judgeDisabledReason}"; break; }
                try
                {
                    var verdicts = await _judge.RunAsync(options.Label, c.Id, JudgePasses.InputFor(c, answer), options.JudgePasses, ct);
                    r.JudgeScores = verdicts.Select(v => v.Score).ToList();
                    r.JudgeJustifications = verdicts.Select(v => v.Justification).ToList();
                    var mean = r.JudgeScores.Average();
                    r.Raw = mean;
                    r.Score = (mean - 1) / 4;          // 1 → 0, 5 → 1
                    r.Passed = mean >= options.JudgePassScore;
                    r.Detail = $"juge {mean:0.0}/5 : {r.JudgeJustifications.FirstOrDefault()}";
                }
                catch (JudgeUnavailableException ex)
                {
                    // Limite de débit ou clé refusée : on n'insiste pas pour les cas suivants.
                    _judgeDisabledReason = ex.Message;
                    _judge = null;
                    r.Detail = $"non évalué : {ex.Message}";
                    r.Error = ex.Message;
                }
                break;

            default:
                throw new InvalidOperationException($"métrique inconnue « {c.Metric} »");
        }
    }

    private static void AddWarningOnce(RunResult run, string warning)
    {
        if (!run.Warnings.Contains(warning)) run.Warnings.Add(warning);
    }
}
