using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.AI;
using TpEvals.Core;

namespace TpEvals.Pipeline;

/// <summary>
/// Spans du pipeline : embed, retrieve et generate. Le pipeline ne fait que les décrire ;
/// c'est le programme appelant qui les envoie à Phoenix. Si personne n'écoute, StartActivity
/// renvoie null et rien n'est tracé. Les noms d'attributs suivent la convention OpenInference de Phoenix.
/// </summary>
internal static class PipelineTracing
{
    private static readonly ActivitySource Source = new("TpEvals.Pipeline");

    public static Activity? Start(string name, string kind, string promptVersion, string input)
    {
        var span = Source.StartActivity(name);
        span?.SetTag("openinference.span.kind", kind);
        span?.SetTag("prompt_version", promptVersion);
        span?.SetTag("input.value", input);
        return span;
    }

    public static void SetChunks(this Activity? span, List<RetrievedChunk> chunks)
    {
        if (span is null) return;
        for (int i = 0; i < chunks.Count; i++)
        {
            var prefix = $"retrieval.documents.{i}.document";
            span.SetTag($"{prefix}.id", chunks[i].DocId);
            span.SetTag($"{prefix}.content", chunks[i].Text);
            span.SetTag($"{prefix}.score", chunks[i].Score);
        }
        span.SetTag("output.value", string.Join(", ", chunks.Select(c => c.DocId)));
    }

    public static void SetGeneration(
        this Activity? span, string model, ChatMessage[] messages, ChatOptions options, ChatResponse response)
    {
        if (span is null) return;
        span.SetTag("llm.model_name", model);
        span.SetTag("llm.invocation_parameters",
            JsonSerializer.Serialize(new { temperature = options.Temperature, seed = options.Seed }));
        for (int i = 0; i < messages.Length; i++)
        {
            span.SetTag($"llm.input_messages.{i}.message.role", messages[i].Role.Value);
            span.SetTag($"llm.input_messages.{i}.message.content", messages[i].Text);
        }
        span.SetTag("llm.output_messages.0.message.role", "assistant");
        span.SetTag("llm.output_messages.0.message.content", response.Text);
        span.SetTag("output.value", response.Text);
        span.SetTag("llm.token_count.prompt", response.Usage?.InputTokenCount);
        span.SetTag("llm.token_count.completion", response.Usage?.OutputTokenCount);
        span.SetTag("llm.token_count.total", response.Usage?.TotalTokenCount);
    }
}
