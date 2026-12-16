namespace TpEvals.Core;

/// <summary>Un document du corpus remonté par la recherche, avec son score de similarité.</summary>
public record RetrievedChunk(string DocId, string Text, double Score);

/// <summary>Réponse de l'assistant : le texte, les documents utilisés et la version du prompt.</summary>
public record Answer(string Text, List<RetrievedChunk> Chunks, string Version);

public interface IAssistant
{
    Task<Answer> AskAsync(string question);
}

public interface IEmbedder
{
    Task<float[]> EmbedAsync(string text);
}
