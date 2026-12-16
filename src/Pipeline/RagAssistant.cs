using Microsoft.Extensions.AI;
using OllamaSharp;
using TpEvals.Core;

namespace TpEvals.Pipeline;

/// <summary>Assistant RAG : cherche les documents utiles, puis demande au modèle de rédiger la réponse.</summary>
public class RagAssistant(
    IEmbedder embedder, CorpusIndex index, IChatClient chat, string version, string systemPrompt, int topK) : IAssistant
{
    // Température 0 et graine fixe : le modèle varie le moins possible d'un run à l'autre.
    private static readonly ChatOptions Options = new() { Temperature = 0, Seed = 42 };

    /// <summary>Assemble l'assistant complet pour une version de prompt ("v1" ou "v2").</summary>
    public static async Task<RagAssistant> CreateAsync(
        HttpClient http, PipelineConfig config, string version,
        string corpusDir = "corpus", string cachePath = ".cache/vecteurs.json")
    {
        var promptPath = Path.Combine(AppContext.BaseDirectory, "Prompts", $"{version}.md");
        if (!File.Exists(promptPath))
            throw new ArgumentException($"Version de prompt inconnue : {version}.", nameof(version));
        var systemPrompt = (await File.ReadAllTextAsync(promptPath)).ReplaceLineEndings("\n").Trim();

        var embedder = new OllamaEmbedder(http, config.EmbeddingModel);
        var index = await CorpusIndex.LoadAsync(corpusDir, cachePath, embedder, config.EmbeddingModel);
        var chat = new OllamaApiClient(http, config.GenerationModel);
        return new RagAssistant(embedder, index, chat, version, systemPrompt, config.TopK);
    }

    public async Task<Answer> AskAsync(string question)
    {
        var vector = await embedder.EmbedAsync(question);
        var chunks = index.Search(vector, topK);

        ChatMessage[] messages =
        [
            new(ChatRole.System, systemPrompt),
            new(ChatRole.User, BuildUserMessage(question, chunks)),
        ];
        var response = await chat.GetResponseAsync(messages, Options);

        return new Answer(response.Text.Trim(), chunks, version);
    }

    // Identique en v1 et en v2 : seul le prompt système change entre les versions.
    private static string BuildUserMessage(string question, List<RetrievedChunk> chunks)
    {
        var documents = string.Join("\n\n", chunks.Select(c => $"[{c.DocId}]\n{c.Text}"));
        return $"Documents :\n\n{documents}\n\nQuestion du client : {question}";
    }
}
