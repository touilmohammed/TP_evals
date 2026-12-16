using System.Text.Json;
using TpEvals.Core;

namespace TpEvals.Evals;

/// <summary>
/// Faux assistant (tâche B2) pour faire tourner le runner avant le vrai RagAssistant de A.
/// Il rejoue des réponses écrites à la main (fake-answers.json) selon deux profils :
/// « v2 » imite un assistant qui suit les consignes, toute autre version imite un assistant naïf (v1).
/// Les documents remontés sont ceux qu'a donnés l'index de A, et leur texte est lu dans corpus/ :
/// le juge voit donc le même contexte qu'avec le vrai pipeline.
/// </summary>
public sealed class FakeAssistant : IAssistant
{
    private readonly Dictionary<string, FakeCase> _byQuestion;
    private readonly IReadOnlyDictionary<string, string> _documents;
    private readonly bool _strict;
    private readonly string _version;

    public FakeAssistant(string version, IReadOnlyDictionary<string, FakeCase> byQuestion, IReadOnlyDictionary<string, string> documents)
    {
        _version = version;
        _strict = version == "v2";
        _byQuestion = byQuestion.ToDictionary(kv => TextNormalizer.Normalize(kv.Key), kv => kv.Value);
        _documents = documents;
    }

    /// <summary>Charge les réponses factices, les rattache aux questions du golden dataset et lit le corpus.</summary>
    public static FakeAssistant Load(string path, IEnumerable<GoldenCase> golden, string version, string corpusDir)
    {
        var file = JsonSerializer.Deserialize<FakeFile>(File.ReadAllText(path),
                       new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                   ?? throw new InvalidDataException($"{path} est vide.");
        var byQuestion = golden
            .Where(c => file.Cases.ContainsKey(c.Id))
            .ToDictionary(c => c.Question, c => file.Cases[c.Id]);
        return new FakeAssistant(version, byQuestion, ReadCorpus(corpusDir));
    }

    /// <summary>Texte des documents du corpus par docId (vide si le dossier n'existe pas).</summary>
    public static Dictionary<string, string> ReadCorpus(string corpusDir) =>
        Directory.Exists(corpusDir)
            ? Directory.EnumerateFiles(corpusDir, "*.md").ToDictionary(
                f => Path.GetFileNameWithoutExtension(f),
                f => File.ReadAllText(f).ReplaceLineEndings("\n").Trim())
            : [];

    public Task<Answer> AskAsync(string question)
    {
        if (!_byQuestion.TryGetValue(TextNormalizer.Normalize(question), out var fake))
            return Task.FromResult(new Answer("Je ne sais pas.", [], _version));

        // Mêmes documents pour les deux profils : seul le « prompt » change, comme entre v1 et v2.
        var chunks = fake.Chunks
            .Select(c => new RetrievedChunk(c.DocId, _documents.GetValueOrDefault(c.DocId, $"(document {c.DocId} absent du corpus)"), c.Score))
            .ToList();
        return Task.FromResult(new Answer(_strict ? fake.Strict : fake.Naive, chunks, _version));
    }

    public record FakeChunk(string DocId, double Score);
    public record FakeCase(List<FakeChunk> Chunks, string Naive, string Strict);
    private record FakeFile(Dictionary<string, FakeCase> Cases);
}
