namespace TpEvals.Pipeline;

/// <summary>Réglages du pipeline. Chacun peut être changé par une variable d'environnement.</summary>
public record PipelineConfig(string OllamaUrl, string EmbeddingModel, string GenerationModel, int TopK)
{
    public static PipelineConfig FromEnvironment() => new(
        Read("OLLAMA_URL", "http://localhost:11434"),
        Read("EMBEDDING_MODEL", "bge-m3"),
        Read("GENERATION_MODEL", "qwen2.5:3b"),
        int.Parse(Read("TOP_K", "3")));

    private static string Read(string name, string defaultValue) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : defaultValue;
}
