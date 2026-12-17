using System.Text.Json;

namespace TpEvals.Web;

/// <summary>
/// Cherche dans Phoenix les pages à ouvrir depuis l'écran « Traces et schémas ».
/// Les identifiants changent d'une machine à l'autre : ils sont demandés à Phoenix, pas écrits dans le code.
/// Un lien introuvable vaut null.
/// </summary>
public static class LiensPhoenix
{
    private static readonly HttpClient Http = new()
    {
        // 127.0.0.1 : voir Tracage.PhoenixRepondAsync.
        BaseAddress = new Uri(Tracage.PhoenixUrl.Replace("localhost", "127.0.0.1")),
        Timeout = TimeSpan.FromSeconds(5),
    };

    public static async Task<object> LireAsync()
    {
        var projet = ProjetAsync("tp-evals");
        var comparaison = ComparaisonAsync("golden-cineo", "prompt-v1", "prompt-v2");
        var c01 = TraceAsync("tp-evals", "v1", "case.id", "c01");
        var c20 = TraceAsync("tp-evals", "v2", "case.id", "c20");
        var forfait = TraceAsync("tp-evals-essais", "v1", "input.value", "Comment résilier mon forfait ?");
        return new
        {
            projet = await projet,
            comparaison = await comparaison,
            traces = new { c01 = await c01, c20 = await c20, forfait = await forfait },
        };
    }

    private static async Task<string?> ProjetAsync(string nom) =>
        await IdAsync("/v1/projects?limit=100", nom) is { } id ? $"{Tracage.PhoenixUrl}/projects/{id}/traces" : null;

    private static async Task<string?> ComparaisonAsync(string dataset, string reference, string autre)
    {
        if (await IdAsync("/v1/datasets?limit=100", dataset) is not { } id) return null;
        var chemin = $"/v1/datasets/{id}/experiments";
        return await IdAsync(chemin, reference) is { } a && await IdAsync(chemin, autre) is { } b
            ? $"{Tracage.PhoenixUrl}/datasets/{id}/compare?experimentId={a}&experimentId={b}"
            : null;
    }

    /// <summary>
    /// La trace la plus récente dont l'attribut a cette valeur : pour un cas du golden, celle du dernier run.
    /// La valeur est comparée ici, car le filtre de Phoenix ne trouve pas les textes accentués.
    /// </summary>
    private static async Task<string?> TraceAsync(string projet, string version, string attribut, string valeur)
    {
        foreach (var span in await DonneesAsync($"/v1/projects/{projet}/spans?name=question&limit=1000&attribute=prompt_version:{version}"))
            if (span.GetProperty("attributes").TryGetProperty(attribut, out var v) && v.ValueEquals(valeur))
                return $"{Tracage.PhoenixUrl}/redirects/traces/{span.GetProperty("context").GetProperty("trace_id").GetString()}";
        return null;
    }

    private static async Task<string?> IdAsync(string chemin, string nom)
    {
        foreach (var e in await DonneesAsync(chemin))
            if (e.GetProperty("name").GetString() == nom) return e.GetProperty("id").GetString();
        return null;
    }

    private static async Task<JsonElement[]> DonneesAsync(string chemin)
    {
        try
        {
            using var json = JsonDocument.Parse(await Http.GetStringAsync(chemin));
            return [.. json.RootElement.GetProperty("data").EnumerateArray().Select(e => e.Clone())];
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return [];
        }
    }
}
