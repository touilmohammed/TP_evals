using System.Collections.Concurrent;
using System.Diagnostics;
using TpEvals.Evals;
using TpEvals.Evals.Judge;
using TpEvals.Evals.Runner;

namespace TpEvals.Tests;

/// <summary>Le runner produit les spans attendus par Phoenix, sans avoir besoin de Docker pour le vérifier.</summary>
public class TelemetryTests
{
    [Fact]
    public async Task Chaque_cas_produit_un_span_question_et_ses_spans_judge_enfants()
    {
        var version = $"trace-{Guid.NewGuid():N}";   // isole ce test des autres runs parallèles
        var spans = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == Telemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a => { if ((a.GetTagItem("prompt_version") as string) == version) spans.Add(a); },
        };
        ActivitySource.AddActivityListener(listener);

        var golden = GoldenDataset.Load(Repo.GoldenPath).Where(c => c.Id is "c01" or "c09").ToList();
        var assistant = FakeAssistant.Load(Repo.FakeAnswersPath, golden, version, Repo.CorpusDir);
        var runner = new EvalRunner(assistant, null, new JudgePasses(new FixedJudge(4), JudgeCache.InMemory()),
            new RunOptions(version, version, "fake", JudgePasses: 2));
        await runner.RunAsync(golden);

        var questions = spans.Where(s => s.OperationName == "question").ToList();
        var judges = spans.Where(s => s.OperationName == "judge").ToList();

        Assert.Equal(2, questions.Count);
        Assert.Equal(2, judges.Count);   // c09 seulement, 2 passages
        var c09 = questions.Single(q => (string?)q.GetTagItem("case.id") == "c09");
        Assert.Equal("hors_perimetre", c09.GetTagItem("case.category"));
        Assert.Equal("CHAIN", c09.GetTagItem("openinference.span.kind"));
        Assert.NotNull(c09.GetTagItem("output.value"));
        Assert.All(judges, j =>
        {
            Assert.Equal(c09.SpanId, j.ParentSpanId);
            Assert.Equal(4, j.GetTagItem("judge.score"));
            Assert.Equal("EVALUATOR", j.GetTagItem("openinference.span.kind"));
        });
    }
}
