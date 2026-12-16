using System.Diagnostics;
using TpEvals.Core;
using TpEvals.Pipeline;

namespace TpEvals.Exercices;

/// <summary>Affiche les documents remontés pour une ou plusieurs questions.</summary>
public static class Recherche
{
    public static async Task LancerAsync(IEmbedder embedder, PipelineConfig config, IEnumerable<string> questions)
    {
        var chrono = Stopwatch.StartNew();
        var index = await ChargerIndexAsync(embedder, config);
        Console.WriteLine($"{index.Count} documents chargés en {chrono.ElapsedMilliseconds} ms, {index.ComputedCount} vecteur(s) calculé(s)");

        foreach (var question in questions)
        {
            Console.WriteLine($"\n{question}");
            foreach (var chunk in index.Search(await embedder.EmbedAsync(question), config.TopK))
                Console.WriteLine($"  {chunk.Score:F3}  {chunk.DocId}");
        }
    }

    public static Task<CorpusIndex> ChargerIndexAsync(IEmbedder embedder, PipelineConfig config) =>
        CorpusIndex.LoadAsync("corpus", Path.Combine(".cache", "vecteurs.json"), embedder, config.EmbeddingModel);
}
