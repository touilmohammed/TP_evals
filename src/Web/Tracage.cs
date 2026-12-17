using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace TpEvals.Web;

/// <summary>
/// Envoie à Phoenix les questions posées dans l'interface (projet « tp-evals-essais », comme la commande « demander »).
/// TRACING=off désactive le traçage. Si Phoenix est arrêté, l'interface fonctionne sans trace.
/// </summary>
public static class Tracage
{
    public static readonly ActivitySource Source = new("TpEvals.Web");

    public static string PhoenixUrl { get; } =
        Environment.GetEnvironmentVariable("PHOENIX_URL")?.TrimEnd('/') ?? "http://localhost:6006";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(2) };

    public static TracerProvider? Demarrer()
    {
        if (Environment.GetEnvironmentVariable("TRACING") == "off") return null;

        var adresse = Environment.GetEnvironmentVariable("PHOENIX_OTLP") ?? "http://127.0.0.1:4317";
        return Sdk.CreateTracerProviderBuilder()
            .SetResourceBuilder(ResourceBuilder.CreateDefault()
                .AddService("tp-evals-web")
                .AddAttributes([new("openinference.project.name", "tp-evals-essais")]))
            .AddSource("TpEvals.*")
            .AddOtlpExporter(o =>
            {
                o.Endpoint = new Uri(adresse);
                // Envoi rapide : la trace est consultable juste après la réponse.
                o.BatchExportProcessorOptions.ScheduledDelayMilliseconds = 500;
            })
            .Build();
    }

    public static async Task<bool> PhoenixRepondAsync()
    {
        try
        {
            // 127.0.0.1 plutôt que localhost : Windows essaie d'abord l'adresse IPv6, ce qui peut prendre 2 secondes.
            using var r = await Http.GetAsync(PhoenixUrl.Replace("localhost", "127.0.0.1"));
            return r.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }
}
