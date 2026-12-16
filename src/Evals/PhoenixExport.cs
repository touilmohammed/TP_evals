using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using TpEvals.Evals.Runner;

namespace TpEvals.Evals;

/// <summary>
/// Palier 2 du module Phoenix : envoie un run enregistré comme « expérience » sur le golden dataset.
/// Le client Python du sujet n'existe pas en C# : on appelle la même API web avec HttpClient.
/// Chaque cas reçoit l'évaluation « reussite » (verdict de sa métrique) et, si sa référence
/// est une phrase, l'évaluation « cosinus ».
/// </summary>
public sealed class PhoenixExport(HttpClient http, CosineMetric cosine)
{
    public const string DatasetName = "golden-cineo";

    public record Summary(string Version, string ExperimentId, double PassRate, IReadOnlyDictionary<string, double> Cosines);

    /// <summary>
    /// La référence d'un cas « exact » (« 30 | 30 jours ») ou « rule » (« !santiago ») suit une syntaxe :
    /// un cosinus avec elle n'aurait pas de sens.
    /// </summary>
    public static bool HasTextReference(CaseResult c) => c.Metric is "cosine" or "judge";

    /// <summary>Crée ou met à jour le dataset, et renvoie son identifiant.</summary>
    public async Task<string> UploadDatasetAsync(IReadOnlyList<CaseResult> cases, CancellationToken ct = default)
    {
        var data = await PostAsync("/v1/datasets/upload?sync=true", new
        {
            action = "update",
            name = DatasetName,
            description = "Golden dataset de l'assistant Cinéo",
            inputs = cases.Select(c => new { question = c.Question }),
            outputs = cases.Select(c => new { reponse_attendue = c.Expected }),
            metadata = cases.Select(c => new { id = c.Id, categorie = c.Category, metrique = c.Metric }),
            example_ids = cases.Select(c => c.Id),
        }, ct);
        return (string)data["dataset_id"]!;
    }

    public async Task<Summary> UploadRunAsync(string datasetId, RunResult run, CancellationToken ct = default)
    {
        if (run.Cases.FirstOrDefault(c => c.Passed is null) is { } missing)
            throw new InvalidDataException($"le cas {missing.Id} du run « {run.Label} » n'est pas évalué : relancez « run » avant l'envoi.");

        var exampleIds = await ReadExampleIdsAsync(datasetId, ct);
        var experiment = await PostAsync($"/v1/datasets/{datasetId}/experiments", new
        {
            name = $"prompt-{run.Label}",
            metadata = new { prompt_version = run.Version, juge = run.JudgeId },
        }, ct);
        var experimentId = (string)experiment["id"]!;

        var cosines = new Dictionary<string, double>();
        foreach (var c in run.Cases)
        {
            var end = run.StartedAt.AddMilliseconds(c.LatencyMs);
            var saved = await PostAsync($"/v1/experiments/{experimentId}/runs", new
            {
                dataset_example_id = exampleIds[c.Id],
                output = c.Answer,
                repetition_number = 1,
                start_time = run.StartedAt,
                end_time = end,
            }, ct);
            var runId = (string)saved["id"]!;

            await EvaluateAsync(runId, "reussite", c.Metric == "judge" ? "LLM" : "CODE", end,
                c.Passed!.Value ? 1 : 0, c.Passed.Value ? "réussi" : "raté", $"{c.Metric} : {c.Detail}", ct);

            if (!HasTextReference(c)) continue;
            cosines[c.Id] = await cosine.ScoreAsync(c.Answer, c.Expected);
            await EvaluateAsync(runId, "cosinus", "CODE", end, cosines[c.Id], null, null, ct);
        }
        return new Summary(run.Label, experimentId, run.Cases.Average(c => c.Passed!.Value ? 1.0 : 0.0), cosines);
    }

    private Task EvaluateAsync(
        string runId, string name, string kind, DateTime at, double score, string? label, string? explanation, CancellationToken ct) =>
        PostAsync("/v1/experiment_evaluations", new
        {
            experiment_run_id = runId,
            name,
            annotator_kind = kind,
            start_time = at,
            end_time = at,
            result = new { score, label, explanation },
        }, ct);

    /// <summary>Phoenix désigne chaque exemple par un identifiant interne (node_id), différent du nôtre (c01...).</summary>
    private async Task<Dictionary<string, string>> ReadExampleIdsAsync(string datasetId, CancellationToken ct)
    {
        var json = await http.GetFromJsonAsync<JsonNode>($"/v1/datasets/{datasetId}/examples", ct);
        return json!["data"]!["examples"]!.AsArray()
            .ToDictionary(e => (string)e!["metadata"]!["id"]!, e => (string)e!["node_id"]!);
    }

    private async Task<JsonNode> PostAsync(string url, object body, CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync(url, body, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"Phoenix injoignable sur {http.BaseAddress} : lancez « docker start phoenix ».", ex);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                throw new InvalidOperationException("Phoenix exige une connexion : relancez-le avec PHOENIX_ENABLE_AUTH=false (voir README).");
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"Phoenix a refusé {url} (HTTP {(int)response.StatusCode}).");
            return (await response.Content.ReadFromJsonAsync<JsonNode>(ct))!["data"]!;
        }
    }
}
