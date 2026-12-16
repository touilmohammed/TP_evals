using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using TpEvals.Evals;
using TpEvals.Evals.Runner;

namespace TpEvals.Tests;

/// <summary>Vérifie ce qui est envoyé à Phoenix, avec un faux serveur.</summary>
public class PhoenixExportTests
{
    private sealed class FakePhoenix(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<(string Path, JsonNode Body)> Posts { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Post)
                Posts.Add((path, JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!));
            var body = path.EndsWith("/examples")
                ? """{"data":{"examples":[{"id":"c01","node_id":"N1","metadata":{"id":"c01"}},{"id":"c09","node_id":"N9","metadata":{"id":"c09"}}]}}"""
                : """{"data":{"id":"X","dataset_id":"D"}}""";
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static (PhoenixExport Export, FakePhoenix Server) Create(HttpStatusCode status = HttpStatusCode.OK)
    {
        var server = new FakePhoenix(status);
        var http = new HttpClient(server) { BaseAddress = new Uri("http://phoenix.test") };
        return (new PhoenixExport(http, new CosineMetric(new BagOfWordsEmbedder())), server);
    }

    private static RunResult Run(bool? judgePassed = true) => new()
    {
        Label = "v1", Version = "v1", StartedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        Cases =
        [
            new() { Id = "c01", Metric = "exact", Expected = "30 | 30 jours", Answer = "14", Passed = false },
            new() { Id = "c09", Metric = "judge", Expected = "refus poli", Answer = "refus poli", Passed = judgePassed },
        ],
    };

    [Fact]
    public async Task Envoie_une_reponse_par_cas_et_le_cosinus_des_seules_references_redigees()
    {
        var (export, server) = Create();
        var summary = await export.UploadRunAsync("D", Run());

        Assert.Equal(["N1", "N9"], server.Posts.Where(p => p.Path.EndsWith("/runs")).Select(p => (string)p.Body["dataset_example_id"]!));
        var evals = server.Posts.Where(p => p.Path == "/v1/experiment_evaluations").Select(p => p.Body).ToList();
        Assert.Equal(["reussite", "reussite", "cosinus"], evals.Select(e => (string)e["name"]!));
        Assert.Equal(["CODE", "LLM", "CODE"], evals.Select(e => (string)e["annotator_kind"]!));
        Assert.Equal(0.5, summary.PassRate);
        Assert.Equal(1, summary.Cosines["c09"], precision: 6);
    }

    [Fact]
    public async Task Refuse_un_run_incomplet_avant_tout_envoi()
    {
        var (export, server) = Create();
        await Assert.ThrowsAsync<InvalidDataException>(() => export.UploadRunAsync("D", Run(judgePassed: null)));
        Assert.Empty(server.Posts);
    }

    [Fact]
    public async Task Explique_quoi_faire_si_Phoenix_exige_une_connexion()
    {
        var (export, _) = Create(HttpStatusCode.Unauthorized);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => export.UploadDatasetAsync(Run().Cases));
        Assert.Contains("PHOENIX_ENABLE_AUTH=false", ex.Message);
    }
}
