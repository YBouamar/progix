using System.Globalization;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Domain;

/// <summary>
/// Remise par dalle, en DH/m² sur le prix unitaire (décidée le 2026-12-24) : ni négative, ni supérieure au prix de la dalle.
/// Une dalle encore sans prix (surface à renseigner) garde sa remise : elle se contrôle dès que son prix est connu.
/// </summary>
public static class Remises
{
    /// <summary>Borne de saisie pour une dalle encore sans prix.</summary>
    public const decimal Maximum = 100_000m;

    /// <summary>Longueur d'un événement de l'historique du devis.</summary>
    private const int LongueurJournal = 600;

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    private static string Nb(decimal v) => v.ToString("N2", Fr).Replace('\u202f', ' ').Replace('\u00a0', ' ');

    private static string Dalle(LigneDevis l) => NomDalle.Citer(l.Reference, l.Emplacement);

    /// <summary>Borne de saisie d'une remise en DH sur une dalle de poutres encore sans prix.</summary>
    public const decimal MaximumPoutres = 100_000_000m;

    private static string Unite(LigneDevis l) => l.ParPoutres ? "DH" : "DH/m²";

    private static decimal Borne(LigneDevis l) => l.ParPoutres ? MaximumPoutres : Maximum;

    private static string PrixDe(LigneDevis l) => l.ParPoutres ? Nb(l.MontantHT) : l.PrixM2.ToString();

    private static bool Depasse(LigneDevis l) => l.PrixUnitaire > 0 && l.RemiseM2 > l.PrixUnitaire;

    /// <summary>Motifs de refus d'un devis calculé, une phrase par dalle fautive ; vide si toutes les remises sont possibles.</summary>
    public static List<string> Refus(DevisEntete d) => d.Lignes.OrderBy(l => l.Ordre).Where(l => l.RemiseM2 < 0 || l.RemiseM2 > Borne(l) || Depasse(l))
        .Select(l => l.RemiseM2 < 0
            ? $"Dalle {Dalle(l)} : la remise ne peut pas être négative."
            : l.PrixUnitaire <= 0 ? $"Dalle {Dalle(l)} : la remise dépasse {Nb(Borne(l))} {Unite(l)}."
            : $"Dalle {Dalle(l)} : la remise de {Nb(l.RemiseM2)} {Unite(l)} dépasse son prix de {PrixDe(l)} {Unite(l)}.").ToList();

    /// <summary>
    /// Recalcul automatique (dalle modifiée ou supprimée dans le projet, copie, reprise ADAPT) : une remise passée au-dessus du prix de sa dalle
    /// y est ramenée, et les totaux suivent. Renvoie ce qui a changé, pour l'historique.
    /// </summary>
    public static List<string> Ramener(DevisEntete d)
    {
        var ramenees = new List<string>();
        foreach (var l in d.Lignes.OrderBy(l => l.Ordre).Where(Depasse))
        {
            ramenees.Add($"{Dalle(l)}, de {Nb(l.RemiseM2)} à {Nb(l.PrixUnitaire)} {Unite(l)}");
            l.RemiseM2 = l.PrixUnitaire;
        }
        if (ramenees.Count > 0) Calcul.Totaliser(d);
        return ramenees;
    }

    /// <summary>Événement de l'historique pour les remises ramenées ; null s'il n'y en a pas.</summary>
    public static string? Journal(IReadOnlyList<string> ramenees)
    {
        if (ramenees.Count == 0) return null;
        const string debut = "Remise ramenée au prix de la dalle : ";
        for (var n = ramenees.Count; ; n--)
        {
            var reste = ramenees.Count - n;
            var texte = debut + string.Join(" ; ", ramenees.Take(n)) + (reste > 0 ? $" ; et {reste} autre(s) dalle(s)" : "");
            if (texte.Length <= LongueurJournal || n == 1) return texte;
        }
    }
}
