using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Domain;

/// <summary>Ligne ou atelier de production de l'usine, choisi sur chaque déclaration.</summary>
public class LigneProduction : Entity
{
    public string Nom { get; set; } = "";
    public bool Actif { get; set; } = true;
}

/// <summary>
/// Déclaration de production (lot 3 BECOMAR) : une par jour, par ligne et par article produit. La quantité bonne entre dans le stock
/// de l'usine au coût moyen de l'article ; le rebut reste hors stock et sert au taux de rebut. Elle s'annule avec un motif.
/// </summary>
public class DeclarationProduction : Entity
{
    public string Numero { get; set; } = "";
    public string Entite { get; set; } = Production.Entite;
    public DateOnly DateProduction { get; set; }
    public Guid LigneId { get; set; }
    public string LigneNom { get; set; } = "";
    public Guid ArticleId { get; set; }
    public string Code { get; set; } = "";
    public string Designation { get; set; } = "";
    public string Unite { get; set; } = "";
    public decimal QuantiteBonne { get; set; }
    public decimal QuantiteRebut { get; set; }
    public string NumeroLot { get; set; } = "";

    /// <summary>Coût unitaire de l'entrée en stock (coût moyen de l'article au moment de la déclaration).</summary>
    public decimal CoutUnitaire { get; set; }
    public string? Notes { get; set; }
    public string Par { get; set; } = "";
    public bool Annule { get; set; }
    public string? MotifAnnulation { get; set; }
    public string? AnnulePar { get; set; }
    public DateTime? AnnuleLe { get; set; }
}

public record TauxRebut(Guid ArticleId, string Code, string Designation, string Unite, int Annee, int Mois, decimal Bonne, decimal Rebut, decimal? Taux);

/// <summary>Règles de la production, testables sans base.</summary>
public static class Production
{
    /// <summary>La production se fait à l'usine de BECOMAR : ses entrées vont dans le stock de BECOMAR.</summary>
    public const string Entite = Entites.Bbr;

    /// <summary>Motif de refus des quantités d'une déclaration, ou null.</summary>
    public static string? Refus(decimal bonne, decimal rebut) =>
        bonne < 0 || rebut < 0 ? "Les quantités ne peuvent pas être négatives."
        : bonne + rebut <= 0 ? "Indiquez la quantité produite (bonne ou rebutée)."
        : null;

    /// <summary>
    /// Numéro de lot attribué automatiquement (décidé le 2026-12-12) : code de l'article, date de production (AAMMJJ) et rang de la déclaration
    /// de cet article ce jour-là, annulées comprises, pour qu'un numéro ne serve jamais deux fois. Exemple : HOU-16-261211-1.
    /// </summary>
    public static string PrefixeLot(string codeArticle, DateOnly date) => $"{codeArticle}-{date:yyMMdd}";

    public static string NumeroLot(string codeArticle, DateOnly date, int rang) => $"{PrefixeLot(codeArticle, date)}-{rang}";

    /// <summary>Part du rebut dans la production totale, en pour cent à une décimale ; null sans production.</summary>
    public static decimal? Taux(decimal bonne, decimal rebut) =>
        bonne + rebut <= 0 ? null : Math.Round(rebut / (bonne + rebut) * 100, 1, MidpointRounding.AwayFromZero);

    /// <summary>Taux de rebut par article et par mois, sur les déclarations non annulées.</summary>
    public static List<TauxRebut> TauxParMois(IEnumerable<DeclarationProduction> declarations) =>
        declarations.Where(d => !d.Annule)
            .GroupBy(d => (d.ArticleId, d.DateProduction.Year, d.DateProduction.Month))
            .Select(g =>
            {
                var a = g.First();
                var bonne = g.Sum(d => d.QuantiteBonne);
                var rebut = g.Sum(d => d.QuantiteRebut);
                return new TauxRebut(a.ArticleId, a.Code, a.Designation, a.Unite, g.Key.Year, g.Key.Month, bonne, rebut, Taux(bonne, rebut));
            })
            .OrderBy(t => t.Designation).ThenBy(t => t.Annee).ThenBy(t => t.Mois).ToList();
}

/// <summary>
/// Type d'essai du laboratoire, réglable dans la configuration (lot 3, étape 2) : unité, âge habituel, bornes de conformité facultatives
/// et catégories d'articles concernées (aucune : toutes). Sans borne, le laboratoire dit lui-même si le résultat est conforme.
/// </summary>
public class TypeEssai : Entity
{
    public string Nom { get; set; } = "";
    public string? Unite { get; set; }
    public int? AgeJours { get; set; }
    public decimal? Minimum { get; set; }
    public decimal? Maximum { get; set; }
    public List<Guid> CategorieIds { get; set; } = [];
    public int Ordre { get; set; }
    public bool Actif { get; set; } = true;
}

/// <summary>Essai du laboratoire sur un lot : il garde le type, l'unité et les bornes du moment. Il s'annule avec un motif.</summary>
public class EssaiLot : Entity
{
    public Guid DeclarationId { get; set; }
    public Guid TypeEssaiId { get; set; }
    public string TypeNom { get; set; } = "";
    public string? Unite { get; set; }
    public decimal? Minimum { get; set; }
    public decimal? Maximum { get; set; }
    public DateOnly DateEssai { get; set; }
    public int AgeJours { get; set; }
    public decimal? Valeur { get; set; }
    public bool Conforme { get; set; }
    public string? Notes { get; set; }
    public string Par { get; set; } = "";
    public bool Annule { get; set; }
    public string? MotifAnnulation { get; set; }
    public string? AnnulePar { get; set; }
    public DateTime? AnnuleLe { get; set; }
}

/// <summary>Règles des essais du laboratoire, testables sans base.</summary>
public static class Essais
{
    public const string SansEssai = "sans_essai", Conforme = "conforme", NonConforme = "non_conforme";

    public static string LabelStatut(string statut) => statut switch { Conforme => "Conforme", NonConforme => "Non conforme", _ => "Sans essai" };

    public static bool AvecBornes(TypeEssai t) => t.Minimum is not null || t.Maximum is not null;

    /// <summary>
    /// Conformité d'un résultat : avec des bornes, la valeur est obligatoire et la conformité se calcule ; sans borne, le laboratoire la saisit.
    /// Renvoie le motif de refus, ou la conformité.
    /// </summary>
    public static (bool? Conforme, string? Refus) Evaluer(TypeEssai type, decimal? valeur, bool? conformeSaisi)
    {
        if (AvecBornes(type))
        {
            if (valeur is not { } v) return (null, $"La valeur mesurée de « {type.Nom} » est obligatoire.");
            return ((type.Minimum is null || v >= type.Minimum) && (type.Maximum is null || v <= type.Maximum), null);
        }
        return conformeSaisi is { } c ? (c, null) : (null, $"Indiquez si le résultat de « {type.Nom} » est conforme.");
    }

    /// <summary>Le type s'applique à l'article si aucune catégorie n'est fixée, ou si l'article est d'une de ses catégories.</summary>
    public static bool SAppliqueA(TypeEssai type, Guid categorieArticle) => type.CategorieIds.Count == 0 || type.CategorieIds.Contains(categorieArticle);

    /// <summary>Statut d'un lot : non conforme dès qu'un essai actif l'est, conforme s'il a des essais actifs tous conformes.</summary>
    public static string Statut(IEnumerable<EssaiLot> essais)
    {
        var actifs = essais.Where(e => !e.Annule).ToList();
        return actifs.Count == 0 ? SansEssai : actifs.Any(e => !e.Conforme) ? NonConforme : Conforme;
    }

    /// <summary>
    /// Liste de départ (inventée le 2026-12-12 faute de liste de l'usine, à ajuster dans la configuration) : bornes indicatives,
    /// catégories d'articles concernées par leur libellé.
    /// </summary>
    public static readonly (string Nom, string? Unite, int? Age, decimal? Min, decimal? Max, string[] Categories)[] Depart =
    [
        ("Compression sur éprouvette à 7 jours", "MPa", 7, 25m, null, []),
        ("Compression sur éprouvette à 28 jours", "MPa", 28, 35m, null, []),
        ("Charge de rupture en flexion", "kN", 28, 2.5m, null, ["Hourdis", "Poutrelles"]),
        ("Écart de longueur", "mm", 0, -5m, 5m, ["Poutrelles"]),
        ("Absorption d'eau", "%", 28, null, 10m, ["Hourdis", "Agglos"]),
        ("Aspect visuel (fissures, épaufrures)", null, 0, null, null, []),
    ];
}
