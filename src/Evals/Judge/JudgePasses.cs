using TpEvals.Core;

namespace TpEvals.Evals.Judge;

/// <summary>
/// Fait noter une même réponse plusieurs fois par le juge (un passage = un appel), en passant par le cache.
/// Sert au runner (note moyenne des passages) et à l'étude de fiabilité du juge (tâche B6).
/// </summary>
public sealed class JudgePasses(IJudge judge, JudgeCache cache)
{
    public string JudgeId => judge.Id;
    public int ApiCalls { get; private set; }
    public int CacheHits { get; private set; }

    public async Task<List<JudgeVerdict>> RunAsync(
        string version, string caseId, JudgeInput input, int passes, CancellationToken ct = default)
    {
        var verdicts = new List<JudgeVerdict>(passes);
        for (int pass = 1; pass <= passes; pass++)
        {
            using var span = Telemetry.StartJudge(caseId, pass, judge.Id, version);
            var key = JudgeCache.Key(version, caseId, pass, judge.Id);

            var cached = cache.TryGet(key, input.Answer, out var verdict);
            if (cached) CacheHits++;
            else
            {
                verdict = await judge.EvaluateAsync(input, ct);
                cache.Put(key, input.Answer, verdict);
                ApiCalls++;
            }

            span?.SetTag("judge.cached", cached);
            span?.SetTag("judge.score", verdict.Score);
            span?.SetTag("judge.justification", verdict.Justification);
            span?.SetTag("output.value", $"{verdict.Score}/5 : {verdict.Justification}");
            verdicts.Add(verdict);
        }
        return verdicts;
    }

    public static JudgeInput InputFor(GoldenCase c, Answer answer) =>
        new(c.Question, c.Expected, answer.Text, answer.Chunks ?? []);
}
