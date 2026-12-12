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
