using TpEvals.Core;

namespace TpEvals.Evals;

/// <summary>
/// Seul endroit où le runner choisit des implémentations concrètes. Le reste du projet Evals
/// ne connaît que les contrats de Core (IAssistant, IEmbedder), d'où l'absence de référence à Pipeline.
///
/// INTÉGRATION (tâche A11, avec A) :
///   1. décommenter la ProjectReference vers Pipeline dans Evals.csproj ;
///   2. décommenter les deux blocs « INTÉGRATION » ci-dessous en adaptant l'appel au constructeur de RagAssistant ;
///   3. lancer « dotnet run --project src/Evals -- run --assistant rag --version v1 », puis v2.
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
                // INTÉGRATION : vrai assistant de A (signature à confirmer avec A).
                // return new TpEvals.Pipeline.RagAssistant(version, CreateEmbedder(s)!, s.Ollama.Url, s.Ollama.ChatModel, s.Resolve(s.Paths.Corpus));
                throw new NotSupportedException(
                    "Le RagAssistant de A n'est pas encore branché : voir les étapes d'intégration en tête de Composition.cs.");

            default:
                throw new ArgumentException($"assistant « {kind} » inconnu ({string.Join(", ", AssistantKinds)})");
        }
    }

    /// <summary>Embedder pour la métrique cosinus (B7), ou null tant que celui de A n'est pas branché.</summary>
    public static IEmbedder? CreateEmbedder(EvalSettings s)
    {
        // INTÉGRATION : embedder de A (bge-m3 via Ollama).
        // return new TpEvals.Pipeline.OllamaEmbedder(
        //     new HttpClient { BaseAddress = new Uri(s.Ollama.Url), Timeout = TimeSpan.FromMinutes(5) }, s.Ollama.EmbeddingModel);
        return null;
    }
}
