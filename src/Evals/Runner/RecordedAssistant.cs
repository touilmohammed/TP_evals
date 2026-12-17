using TpEvals.Core;

namespace TpEvals.Evals.Runner;

/// <summary>
/// Rejoue les réponses d'un run déjà enregistré (option <c>--reuse-answers</c>) : les métriques, juge compris,
/// sont recalculées sur exactement les mêmes réponses, sans rappeler l'assistant.
/// Sert à finir de noter un run interrompu par la limite de débit du juge : régénérer changerait certaines
/// réponses (la génération locale n'est pas parfaitement reproductible) et invaliderait les notes en cache.
/// </summary>
public sealed class RecordedAssistant(RunResult recorded) : IAssistant
{
    private readonly Dictionary<string, CaseResult> _byQuestion =
        recorded.Cases.ToDictionary(c => c.Question, StringComparer.Ordinal);

    public RunResult Recorded => recorded;

    public Task<Answer> AskAsync(string question)
    {
        if (!_byQuestion.TryGetValue(question, out var c))
            throw new InvalidOperationException(
                "question absente du run enregistré (elle a changé dans golden.json) : relancer sans --reuse-answers");
        if (c.Error is { } error && error.StartsWith("assistant", StringComparison.Ordinal))
            throw new InvalidOperationException($"l'assistant avait échoué sur ce cas lors du run enregistré ({error})");

        var chunks = c.Chunks.Select(ch => new RetrievedChunk(ch.DocId, ch.Text, ch.Score)).ToList();
        return Task.FromResult(new Answer(c.Answer, chunks, c.AnswerVersion));
    }

    /// <summary>Remet dans le nouveau run les latences mesurées lors de la génération d'origine.</summary>
    public void RestoreLatencies(RunResult run)
    {
        var latencies = recorded.Cases.ToDictionary(c => c.Id, c => c.LatencyMs);
        foreach (var c in run.Cases)
            if (latencies.TryGetValue(c.Id, out var ms)) c.LatencyMs = ms;
    }
}
