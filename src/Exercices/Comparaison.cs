using System.Text;
using TpEvals.Core;
using TpEvals.Pipeline;

namespace TpEvals.Exercices;

/// <summary>Exercice 3 : compare la recherche par embeddings et la recherche par mots-clés.</summary>
public static class Comparaison
{
    private static readonly (string Question, string Attendu)[] Questions =
    [
        ("Je veux annuler mon abonnement", "annulation-abonnement"), // la requête du sujet
        ("Comment résilier mon forfait ?", "annulation-abonnement"),
        ("Remboursement", "remboursement"),
        ("Quel est le délai de remboursement ?", "remboursement"),
        ("Je veux faire une pause de deux mois", "suspension-abonnement"),
        ("Combien coûte l'offre Premium ?", "offres-et-tarifs"),
        ("À combien peut-on regarder en même temps avec Standard ?", "ecrans-simultanes"),
        ("Puis-je regarder un film dans l'avion ?", "telechargements"),
        ("Quelqu'un utilise mon compte sans mon accord", "compte-pirate"),
        ("Ma carte a été refusée, que se passe-t-il ?", "echec-de-paiement"),
        ("Puis-je payer par chèque ?", "moyens-de-paiement"),
        ("Comment empêcher mon enfant de voir des films violents ?", "controle-parental"),
        ("L'image se fige tout le temps", "problemes-de-lecture"),
        ("Est-ce que ça marche sur PlayStation ?", "appareils-compatibles"),
        ("Je pars en vacances en Espagne, ça marchera ?", "utilisation-etranger"),
        ("Puis-je vous appeler ?", "contact-support"),
        ("Effacer toutes mes données", "suppression-compte"),
        ("Quel débit faut-il pour la 4K ?", "qualite-video"),
    ];

    public static async Task LancerAsync(IEmbedder embedder, CorpusIndex index, string dossier)
    {
        var motsCles = new KeywordSearch(index.Documents);
        var rangsEmbeddings = new List<int>();
        var rangsMotsCles = new List<int>();

        var tableau = new StringBuilder();
        tableau.AppendLine("| Question | Document attendu | Rang embeddings | Rang mots-clés | 1er embeddings | 1er mots-clés |");
        tableau.AppendLine("|---|---|---|---|---|---|");

        foreach (var (question, attendu) in Questions)
        {
            // On classe tout le corpus pour connaître le rang exact du document attendu.
            var parSens = index.Search(await embedder.EmbedAsync(question), index.Count);
            var parMots = motsCles.Search(question, index.Count);
            rangsEmbeddings.Add(Rang(parSens, attendu));
            rangsMotsCles.Add(Rang(parMots, attendu));

            tableau.AppendLine($"| {question} | {attendu} | {Texte(rangsEmbeddings[^1])} | {Texte(rangsMotsCles[^1])} | {Premier(parSens)} | {Premier(parMots)} |");
        }

        tableau.AppendLine();
        tableau.AppendLine("| Méthode | Bon document en 1er | Bon document dans les 3 premiers |");
        tableau.AppendLine("|---|---|---|");
        tableau.AppendLine(Bilan("Embeddings (bge-m3)", rangsEmbeddings));
        tableau.AppendLine(Bilan("Mots-clés", rangsMotsCles));

        Directory.CreateDirectory(dossier);
        var chemin = Path.Combine(dossier, "recherche.md");
        File.WriteAllText(chemin, tableau.ToString());
        Console.WriteLine(tableau);
        Console.WriteLine($"Tableau écrit dans {chemin}");
    }

    // 1 = premier ; 0 = document non remonté.
    private static int Rang(List<RetrievedChunk> resultats, string docId) =>
        resultats.FindIndex(c => c.DocId == docId) + 1;

    private static string Texte(int rang) => rang == 0 ? "absent" : rang.ToString();

    private static string Premier(List<RetrievedChunk> resultats) =>
        resultats is [var premier, ..] ? $"{premier.DocId} ({premier.Score:F2})" : "aucun";

    private static string Bilan(string methode, List<int> rangs) =>
        $"| {methode} | {rangs.Count(r => r == 1)} / {rangs.Count} | {rangs.Count(r => r is >= 1 and <= 3)} / {rangs.Count} |";
}
