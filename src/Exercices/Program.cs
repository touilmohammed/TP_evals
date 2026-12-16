using System.Diagnostics;
using TpEvals.Core;
using TpEvals.Exercices;
using TpEvals.Pipeline;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var config = PipelineConfig.FromEnvironment();
using var http = new HttpClient { BaseAddress = new Uri(config.OllamaUrl), Timeout = TimeSpan.FromMinutes(5) };
IEmbedder embedder = new OllamaEmbedder(http, config.EmbeddingModel);

// dotnet run --project src/Exercices -- recherche "ma question"
if (args is ["recherche", .. var questions])
{
    await Recherche.LancerAsync(embedder, config, questions);
    return;
}

// dotnet run --project src/Exercices -- demander v2 "ma question"
if (args is ["demander", var version, .. var demandes])
{
    using var envoi = Tracage.Demarrer(); // envoie les dernières traces en fin de programme
    var assistant = await RagAssistant.CreateAsync(http, config, version);
    foreach (var demande in demandes)
    {
        using var span = Tracage.Source.StartActivity("question");
        span?.SetTag("openinference.span.kind", "CHAIN");
        span?.SetTag("prompt_version", version);
        span?.SetTag("input.value", demande);
        var reponse = await assistant.AskAsync(demande);
        span?.SetTag("output.value", reponse.Text);
        Console.WriteLine($"\nQuestion  : {demande}");
        Console.WriteLine($"Documents : {string.Join(", ", reponse.Chunks.Select(c => c.DocId))}");
        Console.WriteLine($"[{reponse.Version}] {reponse.Text}");
    }
    return;
}

// dotnet run --project src/Exercices -- comparer
if (args is ["comparer"])
{
    var index = await Recherche.ChargerIndexAsync(embedder, config);
    await Comparaison.LancerAsync(embedder, index, Path.Combine("rapport", "partie1"));
    return;
}

// dotnet run --project src/Exercices -- carte
if (args is ["carte"])
{
    var index = await Recherche.ChargerIndexAsync(embedder, config);
    await Carte.LancerAsync(embedder, index, Path.Combine("rapport", "palier3"));
    return;
}

// --- Vérification de l'embedder ---
var chrono = Stopwatch.StartNew();
var vecteur = await embedder.EmbedAsync("Le chat dort sur le canapé");
Console.WriteLine($"Dimension : {vecteur.Length} (premier appel : {chrono.ElapsedMilliseconds} ms)");
Console.WriteLine($"Cosinus d'une phrase avec elle-même : {Vec.Cosine(vecteur, vecteur):F4}\n");

// --- Paires à comparer : ajouter ou modifier des lignes ici ---
Paire[] paires =
[
    // Exercice 1 : les 3 paires du sujet (dernier paramètre = cosinus annoncé)
    new("Le chat dort sur le canapé", "Le chien fait la sieste sur le sofa", Relation.MemeSens, 0.80),
    new("Le chat dort sur le canapé", "La bourse a chuté de 3% aujourd'hui", Relation.SansRapport, 0.05),
    new("J'adore ce film", "Je n'adore pas ce film", Relation.SensOppose, 0.75),

    // Exercice 2 : proches en mots, opposées en sens
    new("Le client a remboursé le vendeur", "Le vendeur a remboursé le client", Relation.SensOppose),
    new("Le paiement a été effectué avant la livraison", "Le paiement a été effectué après la livraison", Relation.SensOppose),
    new("Vous pouvez annuler votre abonnement à tout moment", "Vous ne pouvez annuler votre abonnement à aucun moment", Relation.SensOppose),
    new("Je veux activer le renouvellement automatique", "Je veux désactiver le renouvellement automatique", Relation.SensOppose),
    new("Le remboursement est accepté", "Le remboursement est refusé", Relation.SensOppose),

    // Témoins : même sens avec d'autres mots, puis aucun rapport
    new("Le remboursement est accepté", "Vous allez récupérer votre argent", Relation.MemeSens),
    new("Je veux annuler mon abonnement", "Comment résilier mon forfait ?", Relation.MemeSens),
    new("Je veux annuler mon abonnement", "La recette demande trois œufs", Relation.SansRapport),
];

var resultats = new List<Resultat>();
foreach (var paire in paires)
{
    var a = await embedder.EmbedAsync(paire.A);
    var b = await embedder.EmbedAsync(paire.B);
    resultats.Add(new Resultat(paire, Vec.Cosine(a, b)));
}
resultats = [.. resultats.OrderByDescending(r => r.Cosinus)];

foreach (var r in resultats)
    Console.WriteLine($"  {r.Cosinus:F3}  {r.Paire.Relation.Libelle(),-12}  {r.Paire.A} / {r.Paire.B}");

// --- Fichiers pour le rapport ---
var dossier = Directory.CreateDirectory(Path.Combine("rapport", "partie1")).FullName;
Sorties.EcrireTableau(resultats, Path.Combine(dossier, "similarites.md"));
Sorties.EcrireGraphique(resultats, Path.Combine(dossier, "similarites.png"));
Console.WriteLine($"\nTableau et graphique écrits dans {dossier}");
