using TpEvals.Core;
using TpEvals.Pipeline;

namespace TpEvals.Evals;

/// <summary>
/// Seul endroit où le runner choisit des implémentations concrètes. Le reste du projet Evals
/// ne connaît que les contrats de Core (IAssistant, IEmbedder).
/// Vrai assistant : « dotnet run --project src/Evals -- run --assistant rag --version v1 », puis v2.
/// </summary>
public static class Composition
{
    public static readonly string[] AssistantKinds = ["fake", "rag"];

    public static IAssistant CreateAssistant(string kind, string version, EvalSettings s, IReadOnlyList<GoldenCase> golden)
    {
        switch (kind)
        {
            case "fake":
                return FakeAssistant.Load(s.Resolve(s.Paths.FakeAnswers), golden, version, s.Resolve(s.Paths.Corpus));

            case "rag":
                // Modèles et adresse viennent d'appsettings.json ; TOP_K reste réglé par le pipeline.
                var config = PipelineConfig.FromEnvironment() with
                {
                    OllamaUrl = s.Ollama.Url,
                    EmbeddingModel = s.Ollama.EmbeddingModel,
                    GenerationModel = s.Ollama.ChatModel,
                };
                return RagAssistant.CreateAsync(
                    CreateOllamaClient(s), config, version,
                    s.Resolve(s.Paths.Corpus), s.Resolve(".cache/vecteurs.json")).GetAwaiter().GetResult();

            default:
                throw new ArgumentException($"assistant « {kind} » inconnu ({string.Join(", ", AssistantKinds)})");
        }
    }

    /// <summary>Embedder pour la métrique cosinus (B7) : bge-m3 via Ollama.</summary>
    public static IEmbedder? CreateEmbedder(EvalSettings s) =>
        new OllamaEmbedder(CreateOllamaClient(s), s.Ollama.EmbeddingModel);

    private static HttpClient CreateOllamaClient(EvalSettings s) =>
        new() { BaseAddress = new Uri(s.Ollama.Url), Timeout = TimeSpan.FromMinutes(5) };
}
