using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace TpEvals.Evals;

/// <summary>
/// Traces OpenTelemetry vers Phoenix (OTLP, port 4317). Le runner crée le span racine « question »
/// et les spans « judge » ; les spans embed / retrieve / generate de A s'y rattachent tout seuls
/// car RagAssistant est appelé à l'intérieur du span « question ».
/// Les attributs openinference.* sont ceux que l'interface de Phoenix sait afficher.
/// </summary>
public static class Telemetry
{
    public const string SourceName = "TpEvals.Evals";
    public const string JudgeSourceName = "TpEvals.Evals.Judge";
    public static readonly ActivitySource Source = new(SourceName);

    /// <summary>Démarre l'export, ou ne fait rien si le traçage est désactivé (pour tourner sans Docker).</summary>
    public static TracerProvider? Start(TracingSettings s)
    {
        if (!s.Enabled) return null;

        return Sdk.CreateTracerProviderBuilder()
            .SetResourceBuilder(ResourceBuilder.CreateDefault()
                .AddService("tp-evals-runner")
                .AddAttributes([new("openinference.project.name", s.ProjectName)]))
            .AddSource("TpEvals.*")                                   // runner, juge, et pipeline de A
            .AddSource("Experimental.Microsoft.Extensions.AI*")       // nom par défaut des spans Microsoft.Extensions.AI
            .AddOtlpExporter(o =>
            {
                o.Endpoint = new Uri(s.OtlpEndpoint);
                o.Protocol = OtlpExportProtocol.Grpc;
            })
            .Build();
    }

    public static Activity? StartQuestion(GoldenCase c, string version)
    {
        var a = Source.StartActivity("question", ActivityKind.Internal);
        a?.SetTag("openinference.span.kind", "CHAIN");
        a?.SetTag("input.value", c.Question);
        a?.SetTag("case.id", c.Id);
        a?.SetTag("case.category", c.Category);
        a?.SetTag("case.metric", c.Metric);
        a?.SetTag("case.expected_doc_id", c.ExpectedDocId);
        a?.SetTag("prompt_version", version);
        return a;
    }

    public static Activity? StartJudge(string caseId, int pass, string judgeId, string version)
    {
        var a = Source.StartActivity("judge", ActivityKind.Internal);
        a?.SetTag("openinference.span.kind", "EVALUATOR");
        a?.SetTag("case.id", caseId);
        a?.SetTag("judge.pass", pass);
        a?.SetTag("judge.model", judgeId);
        a?.SetTag("prompt_version", version);
        return a;
    }
}
