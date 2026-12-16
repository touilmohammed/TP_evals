using Microsoft.Extensions.AI;
using TpEvals.Core;
using TpEvals.Evals;
using TpEvals.Evals.Judge;

namespace TpEvals.Tests;

/// <summary>Client de chat qui rejoue un script : une réponse texte ou une exception par appel.</summary>
internal sealed class ScriptedChatClient(params Func<string>[] steps) : IChatClient
{
    public int Calls { get; private set; }
    public List<List<ChatMessage>> Requests { get; } = [];
    public List<ChatOptions?> Options { get; } = [];

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Requests.Add(messages.ToList());
        Options.Add(options);
        var step = steps[Math.Min(Calls, steps.Length - 1)];
        Calls++;
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, step())));
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}

/// <summary>Juge qui rend des notes fixées à l'avance, en boucle.</summary>
internal sealed class FixedJudge(params int[] scores) : IJudge
{
    public int Calls { get; private set; }
    public string Id => "test/fixed@t0";

    public Task<JudgeVerdict> EvaluateAsync(JudgeInput input, CancellationToken ct = default) =>
        Task.FromResult(new JudgeVerdict(scores[Calls++ % scores.Length], "justification de test"));
}

/// <summary>Juge qui simule une limite de débit atteinte.</summary>
internal sealed class ExhaustedJudge : IJudge
{
    public int Calls { get; private set; }
    public string Id => "test/exhausted@t0";

    public Task<JudgeVerdict> EvaluateAsync(JudgeInput input, CancellationToken ct = default)
    {
        Calls++;
        throw new JudgeUnavailableException("limite de débit atteinte");
    }
}

/// <summary>Embedder déterministe « sac de mots » : deux textes aux mêmes mots ont un cosinus de 1.</summary>
internal sealed class BagOfWordsEmbedder : IEmbedder
{
    public List<string> Calls { get; } = [];

    public Task<float[]> EmbedAsync(string text)
    {
        Calls.Add(text);
        var v = new float[64];
        foreach (var word in TextNormalizer.ForExactMatch(text).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            v[(int)((uint)StableHash(word) % 64)] += 1;
        return Task.FromResult(v);
    }

    private static int StableHash(string s)
    {
        unchecked
        {
            int h = 23;
            foreach (var c in s) h = h * 31 + c;
            return h;
        }
    }
}

/// <summary>Assistant qui lève toujours une exception (Ollama arrêté, par exemple).</summary>
internal sealed class BrokenAssistant : IAssistant
{
    public Task<Answer> AskAsync(string question) => throw new HttpRequestException("connexion refusée");
}

internal static class Repo
{
    public static string Root => EvalSettings.FindRepoRoot();
    public static string GoldenPath => Path.Combine(Root, "src", "Evals", "golden.json");
    public static string FakeAnswersPath => Path.Combine(Root, "src", "Evals", "fake-answers.json");
    public static string CorpusDir => Path.Combine(Root, "corpus");
    public static string JudgePromptPath => Path.Combine(Root, "src", "Evals", "prompts", "judge.md");
}
