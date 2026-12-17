using Microsoft.Extensions.AI;
using OllamaSharp;
using TpEvals.Core;

namespace TpEvals.Pipeline;

/// <summary>Assistant RAG : cherche les documents utiles, puis demande au modèle de rédiger la réponse.</summary>
public class RagAssistant(
    IEmbedder embedder, CorpusIndex index, IChatClient chat, string version, string systemPrompt,
    PipelineConfig config) : IAssistant
{
    // Température 0 et graine fixe : le modèle varie le moins possible d'un run à l'autre.
    // La longueur est plafonnée car le modèle peut se répéter sans fin sur certaines questions.
    private static readonly ChatOptions Options = new() { Temperature = 0, Seed = 42, MaxOutputTokens = 512 };

    /// <summary>Assemble l'assistant complet pour une version de prompt ("v1" ou "v2").</summary>
    public static async Task<RagAssistant> CreateAsync(
        HttpClient http, PipelineConfig config, string version,
        string corpusDir = "corpus", string cachePath = ".cache/vecteurs.json")
    {
        var systemPrompt = await ReadPromptAsync(version);

        var embedder = new OllamaEmbedder(http, config.EmbeddingModel);
        var index = await CorpusIndex.LoadAsync(corpusDir, cachePath, embedder, config.EmbeddingModel);
        var chat = new OllamaApiClient(http, config.GenerationModel);
        return new RagAssistant(embedder, index, chat, version, systemPrompt, config);
    }

    /// <summary>Prompt système d'une version ("v1" ou "v2"), tel que l'assistant le reçoit.</summary>
    public static async Task<string> ReadPromptAsync(string version)
    {
        var promptPath = Path.Combine(AppContext.BaseDirectory, "Prompts", $"{version}.md");
        if (!File.Exists(promptPath))
            throw new ArgumentException($"Version de prompt inconnue : {version}.", nameof(version));
        return (await File.ReadAllTextAsync(promptPath)).ReplaceLineEndings("\n").Trim();
    }

    public async Task<Answer> AskAsync(string question)
    {
        var vector = await EmbedAsync(question);
        var chunks = Retrieve(question, vector);
        var text = await GenerateAsync(question, chunks);
        return new Answer(text, chunks, version);
    }

    private async Task<float[]> EmbedAsync(string question)
    {
        using var span = PipelineTracing.Start("embed", "EMBEDDING", version, question);
        var vector = await embedder.EmbedAsync(question);
        span?.SetTag("embedding.model_name", config.EmbeddingModel);
        span?.SetTag("embedding.dimension", vector.Length);
        return vector;
    }

    private List<RetrievedChunk> Retrieve(string question, float[] vector)
    {
        using var span = PipelineTracing.Start("retrieve", "RETRIEVER", version, question);
        var chunks = index.Search(vector, config.TopK);
        span.SetChunks(chunks);
        return chunks;
    }

    private async Task<string> GenerateAsync(string question, List<RetrievedChunk> chunks)
    {
        var userMessage = BuildUserMessage(question, chunks);

        ChatMessage[] messages =
        [
            new(ChatRole.System, systemPrompt),
            new(ChatRole.User, userMessage),
        ];

        using var span = PipelineTracing.Start("generate", "LLM", version, userMessage);
        var response = await chat.GetResponseAsync(messages, Options);
        span.SetGeneration(config.GenerationModel, messages, Options, response);
        return response.Text.Trim();
    }

    // Identique en v1 et en v2 : seul le prompt système change entre les versions.
    private static string BuildUserMessage(string question, List<RetrievedChunk> chunks)
    {
        var documents = string.Join("\n\n", chunks.Select(c => $"[{c.DocId}]\n{c.Text}"));
        return $"Documents :\n\n{documents}\n\nQuestion du client : {question}";
    }
}
