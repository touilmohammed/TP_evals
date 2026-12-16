using Microsoft.Extensions.Configuration;

namespace TpEvals.Evals;

/// <summary>
/// Tout ce qui varie d'une machine ou d'un run se règle ici, jamais en dur dans le code.
/// Sources, de la plus faible à la plus forte : src/Evals/appsettings.json, fichier .env à la racine
/// (jamais commité), variables d'environnement préfixées TPEVALS_ (ex. TPEVALS_Judge__Provider=ollama).
/// </summary>
public sealed class EvalSettings
{
    public OllamaSettings Ollama { get; set; } = new();
    public JudgeSettings Judge { get; set; } = new();
    public MetricSettings Metrics { get; set; } = new();
    public TracingSettings Tracing { get; set; } = new();
    public PathSettings Paths { get; set; } = new();

    /// <summary>Racine du dépôt (dossier qui contient TpEvals.slnx).</summary>
    public string RepoRoot { get; set; } = "";

    public string Resolve(string relativePath) => Path.GetFullPath(Path.Combine(RepoRoot, relativePath));

    public static EvalSettings Load()
    {
        var root = FindRepoRoot();
        DotEnv.Load(Path.Combine(root, ".env"));

        var config = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(root, "src", "Evals", "appsettings.json"), optional: true)
            .AddEnvironmentVariables("TPEVALS_")
            .Build();

        var settings = config.Get<EvalSettings>() ?? new EvalSettings();
        settings.RepoRoot = root;
        return settings;
    }

    public static string FindRepoRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "TpEvals.slnx"))) return dir.FullName;
        }
        throw new DirectoryNotFoundException("Racine du dépôt introuvable (TpEvals.slnx) : lancez le runner depuis le dépôt.");
    }
}

public sealed class OllamaSettings
{
    public string Url { get; set; } = "http://localhost:11434";
    public string EmbeddingModel { get; set; } = "bge-m3";
    public string ChatModel { get; set; } = "qwen2.5:3b";
}

public sealed class JudgeSettings
{
    /// <summary>auto (Groq si GROQ_API_KEY, sinon OpenRouter si OPENROUTER_API_KEY, sinon Ollama local), groq, openrouter, ollama ou none.</summary>
    public string Provider { get; set; } = "auto";
    /// <summary>Nombre de passages du juge sur chaque réponse ; la note retenue est la moyenne.</summary>
    public int Passes { get; set; } = 5;
    public double Temperature { get; set; } = 0;
    public bool JsonMode { get; set; } = true;
    public int MaxAttempts { get; set; } = 4;

    public JudgeProviderSettings Groq { get; set; } = new()
    {
        Url = "https://api.groq.com/openai/v1", Model = "openai/gpt-oss-120b", ApiKeyEnv = "GROQ_API_KEY", MinIntervalMs = 5000,
    };
    public JudgeProviderSettings OpenRouter { get; set; } = new()
    {
        Url = "https://openrouter.ai/api/v1", Model = "meta-llama/llama-3.3-70b-instruct:free", ApiKeyEnv = "OPENROUTER_API_KEY", MinIntervalMs = 4000,
    };
    public JudgeProviderSettings Ollama { get; set; } = new()
    {
        Url = "http://localhost:11434/v1", Model = "qwen2.5:3b", ApiKeyEnv = "", MinIntervalMs = 0,
    };
}

public sealed class JudgeProviderSettings
{
    public string Url { get; set; } = "";
    public string Model { get; set; } = "";
    /// <summary>Nom de la variable d'environnement qui contient la clé (la clé elle-même n'est jamais dans un fichier commité).</summary>
    public string ApiKeyEnv { get; set; } = "";
    /// <summary>Délai minimal entre deux appels, pour rester sous la limite de débit de l'offre gratuite.</summary>
    public int MinIntervalMs { get; set; }
}

public sealed class MetricSettings
{
    /// <summary>Seuil de réussite de la similarité cosinus (à calibrer avec les valeurs de l'exercice de la Partie 1).</summary>
    public double CosineThreshold { get; set; } = 0.75;
    /// <summary>Note moyenne minimale du juge pour qu'un cas soit réussi.</summary>
    public double JudgePassScore { get; set; } = 4;
}

public sealed class TracingSettings
{
    public bool Enabled { get; set; } = true;
    public string OtlpEndpoint { get; set; } = "http://localhost:4317";
    public string ProjectName { get; set; } = "tp-evals";
    /// <summary>Interface et API web de Phoenix (datasets et expériences).</summary>
    public string PhoenixUrl { get; set; } = "http://localhost:6006";
}

public sealed class PathSettings
{
    public string Golden { get; set; } = "src/Evals/golden.json";
    public string JudgePrompt { get; set; } = "src/Evals/prompts/judge.md";
    public string FakeAnswers { get; set; } = "src/Evals/fake-answers.json";
    public string Corpus { get; set; } = "corpus";
    public string Results { get; set; } = "results";
}

/// <summary>Lit un fichier .env (CLE=valeur) sans écraser les variables déjà définies.</summary>
public static class DotEnv
{
    public static void Load(string path)
    {
        if (!File.Exists(path)) return;
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith("export ")) line = line[7..];
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim().Trim('"', '\'');
            if (Environment.GetEnvironmentVariable(key) is null)
                Environment.SetEnvironmentVariable(key, value);
        }
    }
}
