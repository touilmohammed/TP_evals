using System.ClientModel;
using System.ClientModel.Primitives;
using System.Globalization;
using System.Net.Http.Json;
using Microsoft.Extensions.AI;
using OpenAI;

namespace TpEvals.Evals.Judge;

/// <summary>Choisit le fournisseur du juge selon la config et les clés disponibles.</summary>
public static class JudgeFactory
{
    /// <summary>Renvoie le juge, ou null avec la raison si aucun juge n'est utilisable.</summary>
    public static async Task<(LlmJudge? Judge, string Message)> CreateAsync(EvalSettings s, double? temperature = null)
    {
        var requested = s.Judge.Provider.Trim().ToLowerInvariant();
        if (requested == "none") return (null, "juge désactivé (Judge:Provider = none)");

        string provider = requested switch
        {
            "auto" when HasKey(s.Judge.Groq) => "groq",
            "auto" when HasKey(s.Judge.OpenRouter) => "openrouter",
            "auto" => "ollama",
            "groq" or "openrouter" or "ollama" => requested,
            _ => throw new InvalidOperationException($"Judge:Provider « {s.Judge.Provider} » inconnu (auto, groq, openrouter, ollama, none)."),
        };
        var p = provider switch { "groq" => s.Judge.Groq, "openrouter" => s.Judge.OpenRouter, _ => s.Judge.Ollama };

        string apiKey;
        if (provider == "ollama")
        {
            var (reachable, hasModel) = await ProbeOllamaAsync(s.Ollama.Url, p.Model);
            if (!reachable) return (null, $"aucune clé GROQ_API_KEY / OPENROUTER_API_KEY et Ollama injoignable sur {s.Ollama.Url} : juge indisponible");
            if (!hasModel) return (null, $"Ollama ne connaît pas le modèle {p.Model} : lancez « ollama pull {p.Model} »");
            apiKey = "ollama"; // Ollama ignore la clé mais le client OpenAI en exige une
        }
        else
        {
            apiKey = Environment.GetEnvironmentVariable(p.ApiKeyEnv) ?? "";
            if (apiKey.Length == 0) return (null, $"variable d'environnement {p.ApiKeyEnv} absente : juge {provider} indisponible");
        }

        var client = new OpenAIClient(new ApiKeyCredential(apiKey),
            new OpenAIClientOptions
            {
                Endpoint = new Uri(p.Url),
                NetworkTimeout = TimeSpan.FromMinutes(5),
                // Pas de réessai caché : le SDK attendrait en silence le délai demandé par le fournisseur.
                RetryPolicy = new ClientRetryPolicy(maxRetries: 0),
            });

        IChatClient chat = client.GetChatClient(p.Model).AsIChatClient()
            .AsBuilder()
            .UseOpenTelemetry(sourceName: Telemetry.JudgeSourceName, configure: o => o.EnableSensitiveData = true)
            .Build();

        var t = temperature ?? s.Judge.Temperature;
        var id = $"{provider}/{p.Model}@t{t.ToString(CultureInfo.InvariantCulture)}";
        var prompt = await File.ReadAllTextAsync(s.Resolve(s.Paths.JudgePrompt));
        var judge = new LlmJudge(chat, id, prompt,
            new LlmJudgeOptions(t, s.Judge.JsonMode, Math.Max(1, s.Judge.MaxAttempts), p.MinIntervalMs),
            log: Console.Error.WriteLine);

        var note = provider == "ollama" && requested == "auto"
            ? " (REPLI LOCAL : aucune clé API trouvée ; juge moins fiable, à signaler dans le rapport)"
            : "";
        return (judge, $"{id}{note}");
    }

    /// <summary>Vrai si le juge est le repli local (ses notes ne se mélangent pas avec celles d'un juge distant).</summary>
    public static bool IsLocal(string judgeId) => judgeId.StartsWith("ollama/", StringComparison.Ordinal);

    private static bool HasKey(JudgeProviderSettings p) =>
        p.ApiKeyEnv.Length > 0 && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(p.ApiKeyEnv));

    private static async Task<(bool Reachable, bool HasModel)> ProbeOllamaAsync(string baseUrl, string model)
    {
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(3) };
            var tags = await http.GetFromJsonAsync<OllamaTags>("/api/tags");
            var names = tags?.Models?.Select(m => m.Name) ?? [];
            var hasModel = names.Any(n => n == model || n == model + ":latest");
            return (true, hasModel);
        }
        catch
        {
            return (false, false);
        }
    }

    private record OllamaTags(List<OllamaModel>? Models);
    private record OllamaModel(string Name);
}
