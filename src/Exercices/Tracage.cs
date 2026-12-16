using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace TpEvals.Exercices;

/// <summary>
/// Envoi des traces à Phoenix pour la commande « demander » (le runner de B a son propre envoi).
/// TRACING=off désactive le traçage, pour travailler sans Docker.
/// </summary>
public static class Tracage
{
    public static readonly ActivitySource Source = new("TpEvals.Exercices");

    public static TracerProvider? Demarrer()
    {
        if (Environment.GetEnvironmentVariable("TRACING") == "off") return null;

        var adresse = Environment.GetEnvironmentVariable("PHOENIX_OTLP") ?? "http://localhost:4317";
        return Sdk.CreateTracerProviderBuilder()
            .SetResourceBuilder(ResourceBuilder.CreateDefault()
                .AddService("tp-evals-exercices")
                .AddAttributes([new("openinference.project.name", "tp-evals-essais")]))
            .AddSource("TpEvals.*")
            .AddOtlpExporter(o => o.Endpoint = new Uri(adresse))
            .Build();
    }
}
