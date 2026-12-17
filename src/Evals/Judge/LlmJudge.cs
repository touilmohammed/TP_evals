using System.ClientModel;
using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Extensions.AI;

namespace TpEvals.Evals.Judge;

public record LlmJudgeOptions(
    double Temperature = 0,
    bool JsonMode = true,
    int MaxAttempts = 4,
    int MinIntervalMs = 0,
    int MaxContextCharsPerChunk = 2000,
    int MaxOutputTokens = 2000); // large : un modèle qui raisonne y consomme aussi sa réflexion

/// <summary>
/// Juge LLM (tâche B4) : envoie la grille et le cas à un IChatClient, lit la note en JSON.
/// Le même code sert pour Groq, OpenRouter et Ollama (API compatible OpenAI).
/// </summary>
public sealed class LlmJudge : IJudge
{
    private readonly IChatClient _chat;
    private readonly string _systemPrompt;
    private readonly LlmJudgeOptions _options;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Action<string> _log;
    private DateTime _lastCall = DateTime.MinValue;

    public string Id { get; }

    public LlmJudge(IChatClient chat, string id, string systemPrompt, LlmJudgeOptions? options = null,
                    Func<TimeSpan, CancellationToken, Task>? delay = null, Action<string>? log = null)
    {
        _chat = chat;
        Id = id;
        _systemPrompt = systemPrompt;
        _options = options ?? new LlmJudgeOptions();
        _delay = delay ?? Task.Delay;
        _log = log ?? (_ => { });
    }

    public Task<JudgeVerdict> EvaluateAsync(JudgeInput input, CancellationToken ct = default) =>
        AskAsync(
            [
                new(ChatRole.System, _systemPrompt),
                new(ChatRole.User, BuildUserMessage(input, _options.MaxContextCharsPerChunk)),
            ],
            JudgeResponseParser.Parse, ct);

    /// <summary>Envoie un prompt d'évaluation au modèle, avec les réessais, et lit sa réponse avec <paramref name="parse"/>.</summary>
    public async Task<JudgeVerdict> AskAsync(
        IReadOnlyList<ChatMessage> messages, Func<string?, JudgeVerdict> parse, CancellationToken ct = default)
    {
        var chatOptions = new ChatOptions
        {
            Temperature = (float)_options.Temperature,
            MaxOutputTokens = _options.MaxOutputTokens,
            ResponseFormat = _options.JsonMode ? ChatResponseFormat.Json : null,
        };

        Exception? last = null;
        for (int attempt = 1; attempt <= _options.MaxAttempts; attempt++)
        {
            await RespectMinIntervalAsync(ct);
            try
            {
                var response = await _chat.GetResponseAsync(messages, chatOptions, ct);
                return parse(response.Text);
            }
            catch (JudgeFormatException ex)
            {
                last = ex; // le modèle a mal formaté : on redemande
            }
            catch (Exception ex) when (IsInvalidJsonRejection(ex))
            {
                last = new JudgeFormatException("JSON invalide, refusé par le fournisseur du juge (json_validate_failed)");
            }
            catch (Exception ex) when (StatusOf(ex) is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new JudgeUnavailableException("clé API refusée par le fournisseur du juge (401/403)", ex);
            }
            catch (Exception ex) when (StatusOf(ex) is HttpStatusCode.TooManyRequests || IsTransient(ex))
            {
                last = ex;
                if (attempt == _options.MaxAttempts) break;
                // Délai demandé par le fournisseur, sinon attente croissante : 10 s, 20 s, 40 s...
                var wait = RetryAfter(ex) ?? TimeSpan.FromSeconds(Math.Min(120, 10 * Math.Pow(2, attempt - 1)));
                if (wait > MaxWait)
                    throw new JudgeUnavailableException(
                        $"le fournisseur du juge demande d'attendre {wait.TotalMinutes:0} min ({OneLine(ex.Message)}). Les notes déjà obtenues sont en cache, relancez plus tard.", ex);
                _log($"  juge : {Describe(ex)}, nouvel essai dans {wait.TotalSeconds:0} s");
                await _delay(wait, ct);
            }
        }

        if (last is JudgeFormatException)
            throw new JudgeFormatException($"réponse illisible après {_options.MaxAttempts} essais : {last.Message}");
        throw new JudgeUnavailableException(
            $"le fournisseur du juge ne répond plus ({Describe(last)}) : limite de débit atteinte ? Les notes déjà obtenues sont en cache, relancez plus tard.",
            last);
    }

    /// <summary>
    /// Message utilisateur : les données du cas entre balises. Les chevrons des contenus sont neutralisés
    /// pour qu'une réponse ne puisse pas fermer une balise et se faire passer pour une consigne.
    /// </summary>
    public static string BuildUserMessage(JudgeInput input, int maxCharsPerChunk = 2000)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<question>").AppendLine(Escape(input.Question)).AppendLine("</question>");
        sb.AppendLine("<contexte>");
        if (input.Context.Count == 0)
            sb.AppendLine("(aucun document n'a été fourni à l'assistant)");
        foreach (var chunk in input.Context)
        {
            var text = chunk.Text.Length > maxCharsPerChunk ? chunk.Text[..maxCharsPerChunk] + " […]" : chunk.Text;
            sb.AppendLine($"[{Escape(chunk.DocId)}] {Escape(text)}");
        }
        sb.AppendLine("</contexte>");
        sb.AppendLine("<reference>").AppendLine(Escape(input.Reference)).AppendLine("</reference>");
        sb.AppendLine("<reponse>").AppendLine(Escape(input.Answer)).AppendLine("</reponse>");
        sb.Append("Évalue la réponse selon la grille et réponds uniquement avec le JSON demandé.");
        return sb.ToString();
    }

    private static string Escape(string s) => s.Replace("<", "‹").Replace(">", "›");

    private async Task RespectMinIntervalAsync(CancellationToken ct)
    {
        if (_options.MinIntervalMs <= 0) return;
        var wait = _lastCall.AddMilliseconds(_options.MinIntervalMs) - DateTime.UtcNow;
        if (wait > TimeSpan.Zero) await _delay(wait, ct);
        _lastCall = DateTime.UtcNow;
    }

    private static HttpStatusCode? StatusOf(Exception ex) => ex switch
    {
        ClientResultException cre when cre.Status > 0 => (HttpStatusCode)cre.Status,
        HttpRequestException hre => hre.StatusCode,
        _ => ex.InnerException is { } inner ? StatusOf(inner) : null,
    };

    /// <summary>Au-delà, on arrête le juge au lieu de bloquer le run (quota journalier épuisé, par exemple).</summary>
    private static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(2);

    /// <summary>En-tête HTTP « retry-after », en secondes.</summary>
    private static TimeSpan? RetryAfter(Exception ex) =>
        ex is ClientResultException cre
        && cre.GetRawResponse()?.Headers.TryGetValue("retry-after", out var value) == true
        && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            ? TimeSpan.FromSeconds(Math.Max(1, seconds))
            : null;

    private static string OneLine(string message) => message.ReplaceLineEndings(" ");

    // Groq vérifie lui-même le JSON et renvoie une erreur 400 au lieu de la réponse mal formée.
    private static bool IsInvalidJsonRejection(Exception ex) =>
        StatusOf(ex) is HttpStatusCode.BadRequest
        && ex.Message.Contains("json_validate_failed", StringComparison.Ordinal);

    private static bool IsTransient(Exception ex) =>
        StatusOf(ex) is >= HttpStatusCode.InternalServerError
        || ex is HttpRequestException { StatusCode: null }
        || ex is TaskCanceledException { InnerException: TimeoutException };

    private static string Describe(Exception? ex) => ex switch
    {
        null => "erreur inconnue",
        _ when StatusOf(ex) is { } status => $"HTTP {(int)status}",
        _ => ex.GetType().Name + ": " + ex.Message,
    };
}
