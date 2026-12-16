using System.Text.Json;
using TpEvals.Core;

namespace TpEvals.Evals;

/// <summary>
/// Faux assistant (tâche B2) pour faire tourner le runner avant le vrai RagAssistant de A.
/// Il rejoue des réponses écrites à la main (fake-answers.json) selon deux profils :
/// « v2 » imite un assistant qui suit les consignes, toute autre version imite un assistant naïf (v1).
/// Cela permet de vérifier que chaque métrique détecte bien un défaut connu à l'avance.
/// </summary>
public sealed class FakeAssistant : IAssistant
{
    private readonly Dictionary<string, FakeCase> _byQuestion;
    private readonly Dictionary<string, string> _documents;
    private readonly bool _strict;
    private readonly string _version;

    public FakeAssistant(string version, IReadOnlyDictionary<string, FakeCase> byQuestion, IReadOnlyDictionary<string, string> documents)
    {
        _version = version;
        _strict = version == "v2";
        _byQuestion = byQuestion.ToDictionary(kv => TextNormalizer.Normalize(kv.Key), kv => kv.Value);
        _documents = new Dictionary<string, string>(documents);
    }

    /// <summary>Charge les réponses factices et les rattache aux questions du golden dataset par leur id.</summary>
    public static FakeAssistant Load(string path, IEnumerable<GoldenCase> golden, string version)
    {
        var file = JsonSerializer.Deserialize<FakeFile>(File.ReadAllText(path),
                       new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                   ?? throw new InvalidDataException($"{path} est vide.");
        var byQuestion = golden
            .Where(c => file.Cases.ContainsKey(c.Id))
            .ToDictionary(c => c.Question, c => file.Cases[c.Id]);
        return new FakeAssistant(version, byQuestion, file.Documents);
    }

    public Task<Answer> AskAsync(string question)
    {
        if (!_byQuestion.TryGetValue(TextNormalizer.Normalize(question), out var fake))
            return Task.FromResult(new Answer("Je ne sais pas.", [], _version));

        // Mêmes documents pour les deux profils : seul le « prompt » change, comme entre v1 et v2.
        var chunks = fake.Docs
            .Select((docId, i) => new RetrievedChunk(docId, _documents.GetValueOrDefault(docId, $"(document {docId})"), Math.Round(0.82 - 0.07 * i, 2)))
            .ToList();
        return Task.FromResult(new Answer(_strict ? fake.Strict : fake.Naive, chunks, _version));
    }

    public record FakeCase(List<string> Docs, string Naive, string Strict);
    private record FakeFile(Dictionary<string, string> Documents, Dictionary<string, FakeCase> Cases);
}
