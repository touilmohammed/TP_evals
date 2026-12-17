using System.Diagnostics;
using TpEvals.Core;
using TpEvals.Evals;
using TpEvals.Pipeline;

namespace TpEvals.Web;

public record DocumentVue(string Id, string Titre, string Texte, double Score, bool Cite);
public record ReponseVue(string Version, string Texte, long DureeMs, string? TraceId, List<DocumentVue> Documents);
public record RechercheVue(int LusParAssistant, List<DocumentVue> Sens, List<DocumentVue> Mots);

/// <summary>Relie la page web au vrai assistant et aux deux moteurs de recherche du pipeline.</summary>
public class AssistantService(HttpClient http, PipelineConfig config)
{
    private const int NombreResultats = 5;

    // Une demande à la fois : deux générations simultanées fausseraient les temps affichés.
    private readonly SemaphoreSlim _tour = new(1, 1);
    private readonly Dictionary<string, RagAssistant> _assistants = [];
    private readonly OllamaEmbedder _embedder = new(http, config.EmbeddingModel);
    private CorpusIndex? _index;

    public async Task<ReponseVue> DemanderAsync(string question, string version)
    {
        await _tour.WaitAsync();
        try
        {
            if (!_assistants.TryGetValue(version, out var assistant))
                _assistants[version] = assistant = await RagAssistant.CreateAsync(http, config, version);

            // ASP.NET ouvre sa propre activité pour chaque requête, non enregistrée : sans cette ligne,
            // la nôtre en dépendrait et n'arriverait jamais dans Phoenix.
            Activity.Current = null;
            using var span = Tracage.Source.StartActivity("question");
            span?.SetTag("openinference.span.kind", "CHAIN");
            span?.SetTag("prompt_version", version);
            span?.SetTag("input.value", question);

            var chrono = Stopwatch.StartNew();
            var reponse = await assistant.AskAsync(question);
            span?.SetTag("output.value", reponse.Text);

            return new ReponseVue(version, reponse.Text, chrono.ElapsedMilliseconds, span?.TraceId.ToString(),
                [.. reponse.Chunks.Select(c => Vue(c, Metrics.Cites(reponse.Text, c.DocId)))]);
        }
        finally
        {
            _tour.Release();
        }
    }

    /// <summary>
    /// Charge les deux modèles et les garde en mémoire tant que l'interface tourne. Ollama les décharge après
    /// 5 minutes sans demande, et les recharger prend une dizaine de secondes.
    /// </summary>
    public async Task GarderModelesChargesAsync(CancellationToken arret)
    {
        using var minuteur = new PeriodicTimer(TimeSpan.FromMinutes(4));
        do
        {
            try
            {
                // Sans texte à traiter, Ollama se contente de charger le modèle.
                using var g = await http.PostAsJsonAsync("/api/generate", new { model = config.GenerationModel }, arret);
                using var e = await http.PostAsJsonAsync("/api/embed", new { model = config.EmbeddingModel, input = "prêt" }, arret);
            }
            catch (HttpRequestException) { /* Ollama arrêté : la page le dira à la prochaine question */ }
        }
        while (await minuteur.WaitForNextTickAsync(arret));
    }

    public async Task<RechercheVue> RechercherAsync(string question)
    {
        await _tour.WaitAsync();
        try
        {
            _index ??= await CorpusIndex.LoadAsync(
                "corpus", Path.Combine(".cache", "vecteurs.json"), _embedder, config.EmbeddingModel);
            var sens = _index.Search(await _embedder.EmbedAsync(question), NombreResultats);
            var mots = new KeywordSearch(_index.Documents).Search(question, NombreResultats);
            return new RechercheVue(config.TopK, [.. sens.Select(c => Vue(c))], [.. mots.Select(c => Vue(c))]);
        }
        finally
        {
            _tour.Release();
        }
    }

    // Chaque document commence par son titre : « # Remboursement ».
    private static DocumentVue Vue(RetrievedChunk c, bool cite = false)
    {
        var lignes = c.Text.Split('\n', 2);
        var titre = lignes[0].TrimStart('#', ' ');
        return new DocumentVue(c.DocId, titre, lignes.Length > 1 ? lignes[1].Trim() : "", c.Score, cite);
    }
}
