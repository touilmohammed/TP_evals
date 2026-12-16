using System.Net.Http.Json;
using TpEvals.Core;

namespace TpEvals.Pipeline;

/// <summary>Transforme un texte en vecteur grâce à l'API HTTP d'Ollama.</summary>
public class OllamaEmbedder(HttpClient http, string model = "bge-m3") : IEmbedder
{
    public async Task<float[]> EmbedAsync(string text)
    {
        using var response = await http.PostAsJsonAsync("/api/embed", new { model, input = text });
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<EmbedResponse>();
        if (body?.Embeddings is not [{ Length: > 0 } vector, ..])
            throw new InvalidOperationException("Ollama n'a renvoyé aucun vecteur.");
        return vector;
    }

    // Ollama renvoie une liste de vecteurs, un par texte envoyé.
    private record EmbedResponse(float[][] Embeddings);
}
