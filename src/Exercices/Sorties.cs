using System.Text;
using ScottPlot;

namespace TpEvals.Exercices;

public enum Relation { MemeSens, SensOppose, SansRapport }

public record Paire(string A, string B, Relation Relation, double? Annonce = null);

public record Resultat(Paire Paire, double Cosinus);

/// <summary>Produit le tableau Markdown et le graphique PNG du rapport.</summary>
public static class Sorties
{
    public static string Libelle(this Relation relation) => relation switch
    {
        Relation.MemeSens => "Même sens",
        Relation.SensOppose => "Sens opposé",
        _ => "Sans rapport",
    };

    public static void EcrireTableau(List<Resultat> resultats, string chemin)
    {
        var texte = new StringBuilder();
        texte.AppendLine("| Phrase A | Phrase B | Relation | Cosinus bge-m3 | Cosinus du sujet |");
        texte.AppendLine("|---|---|---|---|---|");
        foreach (var (paire, cosinus) in resultats)
            texte.AppendLine($"| {paire.A} | {paire.B} | {paire.Relation.Libelle()} | {cosinus:F3} | {paire.Annonce?.ToString("F2") ?? "-"} |");
        File.WriteAllText(chemin, texte.ToString());
    }

    public static void EcrireGraphique(List<Resultat> resultats, string chemin)
    {
        var encre = Color.FromHex("#191919");
        var plot = new Plot();

        // Une série par relation : même couleur partout, et une entrée de légende chacune.
        foreach (var relation in Enum.GetValues<Relation>())
        {
            var couleur = Color.FromHex(relation switch
            {
                Relation.MemeSens => "#257de0",
                Relation.SensOppose => "#f47230",
                _ => "#00b894",
            });
            var barres = resultats
                .Select((r, i) => (r, position: resultats.Count - 1 - i)) // le plus grand en haut
                .Where(x => x.r.Paire.Relation == relation)
                .Select(x => new Bar
                {
                    Position = x.position,
                    Value = x.r.Cosinus,
                    ValueLabel = x.r.Cosinus.ToString("F2"),
                    FillColor = couleur,
                    LineWidth = 0,
                    Size = 0.45,
                })
                .ToArray();
            if (barres.Length == 0) continue;

            var serie = plot.Add.Bars(barres);
            serie.Horizontal = true;
            serie.LegendText = relation.Libelle();
            serie.ValueLabelStyle.ForeColor = encre;
            serie.ValueLabelStyle.FontSize = 14;
        }

        var positions = resultats.Select((_, i) => (double)(resultats.Count - 1 - i)).ToArray();
        var noms = resultats.Select(r => $"{r.Paire.A}\n{r.Paire.B}").ToArray();
        plot.Axes.Left.SetTicks(positions, noms);
        plot.Axes.Left.TickLabelStyle.FontSize = 13;
        plot.Axes.Left.MajorTickStyle.Length = 0;
        plot.Axes.Bottom.SetTicks([0, 0.2, 0.4, 0.6, 0.8, 1], ["0", "0,2", "0,4", "0,6", "0,8", "1"]);
        plot.Axes.Bottom.TickLabelStyle.FontSize = 13;
        plot.Axes.SetLimits(0, 1.08, -0.6, resultats.Count - 0.4);

        plot.Title("Similarité cosinus par paire de phrases (bge-m3)", size: 18);
        plot.XLabel("Similarité cosinus", size: 14);
        plot.HideGrid();
        plot.Axes.Right.IsVisible = false;
        plot.Axes.Top.IsVisible = false;
        plot.ShowLegend(Edge.Bottom);
        plot.Legend.Orientation = Orientation.Horizontal;
        plot.Legend.FontSize = 14;
        plot.Legend.OutlineWidth = 0;
        plot.Legend.ShadowColor = Colors.Transparent;

        plot.SavePng(chemin, 1200, 820);
    }
}
