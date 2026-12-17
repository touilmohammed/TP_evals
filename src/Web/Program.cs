using Microsoft.Extensions.FileProviders;
using TpEvals.Pipeline;
using TpEvals.Web;

Console.OutputEncoding = System.Text.Encoding.UTF8;

// Les chemins corpus/, results/ et .cache/ partent de la racine du dépôt, quel que soit le dossier de lancement.
var racine = TrouverRacine();
Directory.SetCurrentDirectory(racine);

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = Path.Combine(racine, "src", "Web"),
});
builder.Logging.SetMinimumLevel(LogLevel.Warning);

// localhost : accessible depuis cette machine seulement.
var adresse = Environment.GetEnvironmentVariable("WEB_URL") ?? "http://localhost:5080";
builder.WebHost.UseUrls(adresse);

var config = PipelineConfig.FromEnvironment();
using var http = new HttpClient { BaseAddress = new Uri(config.OllamaUrl), Timeout = TimeSpan.FromMinutes(5) };
using var traces = Tracage.Demarrer();
var service = new AssistantService(http, config);

var app = builder.Build();
app.UseDefaultFiles();
// no-cache : après une modification de la page, un simple rechargement suffit.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache",
});

// Les schémas et les captures du rapport, affichés par l'écran « Traces et schémas ».
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(Path.Combine(racine, "rapport")),
    RequestPath = "/rapport",
});

app.MapGet("/api/etat", async () => Results.Json(new
{
    generation = config.GenerationModel,
    embedding = config.EmbeddingModel,
    phoenixUrl = Tracage.PhoenixUrl,
    phoenix = traces is not null && await Tracage.PhoenixRepondAsync(),
}));

app.MapPost("/api/demander", (Demande d) => Proteger(d.Question, async q =>
    d.Version is "v1" or "v2"
        ? Results.Json(await service.DemanderAsync(q, d.Version))
        : Erreur(400, "Version de prompt inconnue : choisissez v1 ou v2.")));

// Les deux prompts système, lus dans les fichiers mêmes que l'assistant utilise.
app.MapGet("/api/prompts", async () => Results.Json(new
{
    v1 = await RagAssistant.ReadPromptAsync("v1"),
    v2 = await RagAssistant.ReadPromptAsync("v2"),
}));

app.MapPost("/api/recherche", (Demande d) =>
    Proteger(d.Question, async q => Results.Json(await service.RechercherAsync(q))));

// Lecture seule : l'interface ne relance jamais l'évaluation et n'écrit rien dans results/.
app.MapGet("/api/evaluations", () =>
{
    try { return Results.Json(Evaluations.Lire("results", "v1", "v2")); }
    catch (FileNotFoundException e) { return Erreur(404, e.Message); }
});

app.MapGet("/api/fiabilite", () =>
{
    try { return Results.Json(Fiabilite.Lire("results")); }
    catch (Exception e) when (e is FileNotFoundException or InvalidDataException) { return Erreur(404, e.Message); }
});

app.MapGet("/api/phoenix", async () => Results.Json(await LiensPhoenix.LireAsync()));

app.Lifetime.ApplicationStarted.Register(() =>
{
    Console.WriteLine($"Interface Cinéo : {adresse}\nCtrl+C pour arrêter.");
    _ = service.GarderModelesChargesAsync(app.Lifetime.ApplicationStopping);
});
app.Run();

static async Task<IResult> Proteger(string? question, Func<string, Task<IResult>> action)
{
    question = question?.Trim();
    if (string.IsNullOrEmpty(question)) return Erreur(400, "Écrivez d'abord une question.");
    if (question.Length > 1000) return Erreur(400, "La question dépasse 1000 caractères.");
    try
    {
        return await action(question);
    }
    catch (HttpRequestException e) when (e.StatusCode is null)
    {
        return Erreur(503, "Ollama ne répond pas. Lancez l'application Ollama, puis réessayez.");
    }
    catch (Exception e)
    {
        Console.Error.WriteLine(e);
        return Erreur(500, $"La demande a échoué : {e.Message}");
    }
}

static IResult Erreur(int code, string message) => Results.Json(new { erreur = message }, statusCode: code);

static string TrouverRacine()
{
    foreach (var depart in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        for (var d = new DirectoryInfo(depart); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "TpEvals.slnx"))) return d.FullName;
    throw new DirectoryNotFoundException("Dépôt introuvable : lancez la commande depuis la racine du projet.");
}

record Demande(string? Question, string? Version);
