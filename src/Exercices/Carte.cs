using System.Text;
using System.Text.Json;
using ScottPlot;
using TpEvals.Core;
using TpEvals.Pipeline;

namespace TpEvals.Exercices;

/// <summary>Palier 3 : place les documents et les questions sur une carte 2D, et mesure la couverture du corpus.</summary>
public static class Carte
{
    private record Question(string Id, string Texte, string? Attendu, float[] Vecteur)
    {
        public bool DansLeCorpus => Attendu is not null;
    }

    private record Serie(string Nom, string Couleur, MarkerShape Forme, List<(string Nom, double X, double Y)> Points);

    public static async Task LancerAsync(IEmbedder embedder, CorpusIndex index, string dossier)
    {
        var questions = new List<Question>();
        using (var golden = JsonDocument.Parse(File.ReadAllText(Path.Combine("src", "Evals", "golden.json"))))
            foreach (var cas in golden.RootElement.EnumerateArray())
            {
                var texte = cas.GetProperty("question").GetString()!;
                var attendu = cas.TryGetProperty("expectedDocId", out var doc) ? doc.GetString() : null;
                questions.Add(new(cas.GetProperty("id").GetString()!, texte, attendu, await embedder.EmbedAsync(texte)));
            }

        // Hors golden dataset : l'échec de recherche commenté dans le rapport.
        const string echec = "Comment résilier mon forfait ?";
        questions.Add(new("forfait", echec, "annulation-abonnement", await embedder.EmbedAsync(echec)));

        var documents = index.Vectors.ToList();
        var carte = Pca.Project([.. documents.Select(d => d.Vector), .. questions.Select(q => q.Vecteur)]);
        var placesDocuments = documents.Select((d, i) => (Nom: d.DocId, carte.Points[i].X, carte.Points[i].Y)).ToList();
        var placesQuestions = questions.Select((q, i) => (q, Point: carte.Points[documents.Count + i])).ToList();

        Directory.CreateDirectory(dossier);
        var tableau = Tableau(index, placesDocuments, placesQuestions);
        File.WriteAllText(Path.Combine(dossier, "couverture.md"), tableau);
        Console.WriteLine(tableau);
        Console.WriteLine($"Part des différences conservée par la carte : {carte.Share.X:P0} + {carte.Share.Y:P0}");

        List<(string, double, double)> Places(bool dansLeCorpus) =>
            [.. placesQuestions.Where(p => p.q.DansLeCorpus == dansLeCorpus).Select(p => (p.q.Id, p.Point.X, p.Point.Y))];
        Dessiner(
            [
                new("Document du corpus", "#257de0", MarkerShape.FilledCircle, placesDocuments),
                new("Question avec un document attendu", "#f47230", MarkerShape.FilledTriangleUp, Places(true)),
                new("Question sans document attendu", "#00b894", MarkerShape.FilledDiamond, Places(false)),
            ],
            carte.Share, Path.Combine(dossier, "carte.png"));
        Console.WriteLine($"Carte et tableau écrits dans {Path.GetFullPath(dossier)}");
    }

    private static string Tableau(
        CorpusIndex index, List<(string Nom, double X, double Y)> documents, List<(Question q, (double X, double Y) Point)> questions)
    {
        var texte = new StringBuilder();
        texte.AppendLine("| Id | Question | Document attendu | Document le plus proche | Cosinus | Plus proche sur la carte |");
        texte.AppendLine("|---|---|---|---|---|---|");
        var lignes = questions
            .Select(p => (p.q, p.Point, Proche: index.Search(p.q.Vecteur, 1)[0]))
            .OrderBy(l => l.Proche.Score); // la question la moins bien couverte en premier
        foreach (var (q, point, proche) in lignes)
        {
            var surLaCarte = documents.MinBy(d => Math.Pow(d.X - point.X, 2) + Math.Pow(d.Y - point.Y, 2)).Nom;
            var question = q.Texte.ReplaceLineEndings(" ").Replace("|", "\\|");
            texte.AppendLine($"| {q.Id} | {question} | {q.Attendu ?? "-"} | {proche.DocId} | {proche.Score:F3} | {surLaCarte} |");
        }
        return texte.ToString();
    }

    private static void Dessiner(List<Serie> series, (double X, double Y) part, string chemin)
    {
        // Zone de tracé de taille fixe : on sait ainsi combien vaut un pixel, pour placer les étiquettes.
        const int largeur = 1400, hauteur = 900;
        var encre = Color.FromHex("#191919");
        var gris = Color.FromHex("#666666");
        var plot = new Plot();

        foreach (var serie in series)
        {
            var points = plot.Add.ScatterPoints(
                serie.Points.Select(p => p.X).ToArray(), serie.Points.Select(p => p.Y).ToArray(), Color.FromHex(serie.Couleur));
            points.MarkerShape = serie.Forme;
            points.MarkerSize = 13;
            points.MarkerLineColor = Colors.White;
            points.MarkerLineWidth = 2;
            points.LegendText = serie.Nom;
        }

        // Même échelle sur les deux axes : sinon les distances de la carte seraient déformées.
        var tous = series.SelectMany(s => s.Points).ToList();
        var echelle = Math.Max((tous.Max(p => p.X) - tous.Min(p => p.X)) / (largeur - 380), (tous.Max(p => p.Y) - tous.Min(p => p.Y)) / (hauteur - 80));
        double centreX = (tous.Max(p => p.X) + tous.Min(p => p.X)) / 2, centreY = (tous.Max(p => p.Y) + tous.Min(p => p.Y)) / 2;
        plot.Axes.SetLimits(
            centreX - echelle * largeur / 2, centreX + echelle * largeur / 2, centreY - echelle * hauteur / 2, centreY + echelle * hauteur / 2);

        foreach (var (nom, x, y) in PlacerEtiquettes(tous, echelle))
        {
            var etiquette = plot.Add.Text(nom, x, y);
            etiquette.LabelFontSize = 14;
            etiquette.LabelFontColor = encre;
            etiquette.LabelAlignment = Alignment.MiddleCenter;
        }

        plot.Title("Documents de Cinéo et questions, projetés en 2D (bge-m3, ACP)", size: 20);
        plot.XLabel($"Axe 1 ({part.X:P0} des différences)", size: 14);
        plot.YLabel($"Axe 2 ({part.Y:P0} des différences)", size: 14);
        plot.HideGrid();
        // Les valeurs des axes n'ont pas d'unité : seules les distances comptent.
        plot.Axes.Bottom.SetTicks([], []);
        plot.Axes.Left.SetTicks([], []);
        foreach (var axe in new[] { plot.Axes.Bottom.FrameLineStyle, plot.Axes.Left.FrameLineStyle }) axe.Color = gris;
        plot.Axes.Right.IsVisible = false;
        plot.Axes.Top.IsVisible = false;
        plot.ShowLegend(Edge.Bottom);
        plot.Legend.Orientation = Orientation.Horizontal;
        plot.Legend.FontSize = 15;
        plot.Legend.OutlineWidth = 0;
        plot.Legend.ShadowColor = Colors.Transparent;
        plot.Layout.Fixed(new PixelPadding(50, 20, 110, 50));
        plot.SavePng(chemin, largeur + 70, hauteur + 160);
    }

    /// <summary>Pose chaque étiquette du côté du point où elle recouvre le moins les autres.</summary>
    private static IEnumerable<(string Nom, double X, double Y)> PlacerEtiquettes(
        List<(string Nom, double X, double Y)> points, double echelle)
    {
        const double haut = 18, marge = 11;
        var occupe = points.Select(p => (X: p.X / echelle, Y: p.Y / echelle, L: 16.0, H: 16.0)).ToList();
        foreach (var (nom, px, py) in points)
        {
            double x = px / echelle, y = py / echelle, large = nom.Length * 7.6 + 4;
            double cote = marge + large / 2, dessus = marge + haut / 2;
            var choix = new[]
                {
                    (cote, 0.0), (-cote, 0.0), (0.0, dessus), (0.0, -dessus),
                    (cote, 12), (cote, -12), (-cote, 12), (-cote, -12), (0.0, dessus + 16), (0.0, -dessus - 16),
                }
                .Select(d => (X: x + d.Item1, Y: y + d.Item2, L: large, H: haut))
                .MinBy(b => occupe.Sum(o => Recouvrement(b, o)));
            occupe.Add(choix);
            yield return (nom, choix.X * echelle, choix.Y * echelle);
        }
    }

    private static double Recouvrement((double X, double Y, double L, double H) a, (double X, double Y, double L, double H) b) =>
        Math.Max(0, (a.L + b.L) / 2 - Math.Abs(a.X - b.X)) * Math.Max(0, (a.H + b.H) / 2 - Math.Abs(a.Y - b.Y));
}
