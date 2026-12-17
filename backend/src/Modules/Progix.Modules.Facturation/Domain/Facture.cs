using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Domain;

public static class TypesFacture
{
    public const string Livraison = "livraison";
    public const string Acompte = "acompte";
}

/// <summary>Facture. Une fois émise, elle ne se modifie pas et ne se supprime pas : une erreur se corrige par un avoir.</summary>
public class Facture : Entity
{
    /// <summary>
    /// Numéro FAC-XXXXX-AAAA, par entité et par an, ou numéro saisi à la main (société à numérotation manuelle). Facture émise sans numéro
    /// (<see cref="SansNumero"/>) : porte sa référence interne SN-XXXXX-AAAA jusqu'à la saisie du numéro définitif.
    /// </summary>
    public string Numero { get; set; } = "";

    /// <summary>
    /// Facture d'une société réglée sur « Factures émises sans numéro, à numéroter ensuite » (BECOMAR, 2026-12-17) : pièce émise, imprimée sans
    /// information juridique, en attente de son numéro définitif.
    /// </summary>
    public bool SansNumero { get; set; }

    /// <summary>Référence interne SN-XXXXX-AAAA donnée à l'émission sans numéro ; gardée après l'attribution du numéro.</summary>
    public string? ReferenceInterne { get; set; }
    public DateTime? NumeroteLe { get; set; }
    public string? NumerotePar { get; set; }
    public string Entite { get; set; } = "";
    public string? AncienNumero { get; set; }
    public string Type { get; set; } = TypesFacture.Livraison;

    public Guid ProjetId { get; set; }
    public string ProjetCode { get; set; } = "";
    public string ProjetLibelle { get; set; } = "";

    // Identité du client figée à l'émission.
    public Guid ClientId { get; set; }
    public string ClientNom { get; set; } = "";
    public string? ClientIdentifiants { get; set; }
    public string? ClientAdresse { get; set; }

    public DateOnly DateFacture { get; set; }
    public DateOnly Echeance { get; set; }
    /// <summary>Mode de règlement convenu, imprimé sur la facture.</summary>
    public string? ModeReglement { get; set; }

    /// <summary>Bons de livraison (BL) ou d'intervention (BI) facturés, ou « Acompte ».</summary>
    public string Origine { get; set; } = "";

    /// <summary>Libellé des bons facturés : « Bon(s) d'intervention » pour une facture issue de bons d'intervention (AN-13), sinon « Bon(s) de livraison ».</summary>
    public static string LibelleBons(string? origine) =>
        origine is not null && origine.Contains("BI-") && !origine.Contains("BL-") ? "Bon(s) d'intervention" : "Bon(s) de livraison";

    // Facture d'acompte : pourcentage du devis validé.
    public Guid? DevisId { get; set; }
    public string? DevisNumero { get; set; }
    public decimal? AcomptePct { get; set; }

    public decimal TotalHT { get; set; }
    /// <summary>Acompte déjà facturé, déduit au prorata du montant de la facture.</summary>
    public decimal AcompteDeduit { get; set; }
    public decimal NetHT { get; set; }
    public decimal TauxTva { get; set; }
    public decimal Tva { get; set; }
    public decimal TotalTTC { get; set; }

    public string EmisPar { get; set; } = "";

    // Signature électronique par mot de passe : obligatoire avant d'imprimer ou d'envoyer le document.
    public string? SignePar { get; set; }
    public DateTime? SigneLe { get; set; }
    /// <summary>Jeton aléatoire porté par le QR code de vérification.</summary>
    public string? Jeton { get; set; }
    public List<LigneFacture> Lignes { get; set; } = [];

    /// <summary>Montant TTC facturé par dalle : c'est sur ces parts que s'imputent les paiements des dalles.</summary>
    public List<PartFacture> Parts { get; set; } = [];

    /// <summary>Réajustements de la surface facturée, saisis à l'émission (2026-12-17).</summary>
    public List<ReajustementSurface> Reajustements { get; set; } = [];

    /// <summary>Réglé à ce jour, imputé depuis les paiements des dalles (<see cref="Imputation"/>) : non enregistré.</summary>
    public decimal Regle { get; set; }
    /// <summary>Effets reçus sur les dalles de la facture dont l'échéance n'est pas encore arrivée, imputés de même.</summary>
    public decimal EffetsEnAttente { get; set; }
    /// <summary>Ce qu'il reste à couvrir par un nouveau règlement, effets en attente déduits.</summary>
    public decimal ACouvrir => Reste - EffetsEnAttente;
    public List<Avoir> Avoirs { get; set; } = [];

    public decimal Avoirs_TTC => Avoirs.Where(a => !a.Annule).Sum(a => a.TotalTTC);
    /// <summary>Montant dû après avoirs.</summary>
    public decimal Du => TotalTTC - Avoirs_TTC;
    public bool Annulee => Avoirs.Any(a => a.Total && !a.Annule);
    /// <summary>Négatif quand le client a payé plus que le montant dû après avoir : trop-perçu à rembourser.</summary>
    public decimal Reste => Du - Regle;
}

public class PartFacture
{
    public Guid DalleId { get; set; }
    public string Reference { get; set; } = "";
    public decimal MontantTTC { get; set; }
}

public class LigneFacture : Entity
{
    public Guid FactureId { get; set; }
    public int Ordre { get; set; }
    public string Libelle { get; set; } = "";
    public Guid? DalleId { get; set; }
    public decimal? Surface { get; set; }
    public decimal? PrixM2 { get; set; }
    public decimal MontantHT { get; set; }

    /// <summary>Unité de la quantité (champ Surface) quand ce n'est pas le m² : forfait, ml, u, h (devis à prix libre, lot 5). Null : m².</summary>
    public string? Unite { get; set; }

    /// <summary>Surface du bon de livraison avant un réajustement à la facturation ; null si la surface n'a pas été réajustée.</summary>
    public decimal? SurfaceOrigine { get; set; }
}

/// <summary>Types d'un réajustement de la surface à la facturation.</summary>
public static class TypesReajustement
{
    public const string DemandeClient = "demande_client";
    public const string Interne = "reajustement_interne";
    public const string Autre = "autre";

    public static readonly IReadOnlyDictionary<string, string> Libelles = new Dictionary<string, string>
    {
        [DemandeClient] = "Demande client", [Interne] = "Réajustement interne", [Autre] = "Autre",
    };
}

/// <summary>
/// Réajustement de la surface facturée d'une dalle, en plus ou en moins, saisi à l'émission de la facture : type, motif obligatoire,
/// surface d'origine (celle du bon) et surface réajustée, qui donne le montant. Tracé (qui, quand) et figé avec la facture.
/// </summary>
public class ReajustementSurface : Entity
{
    public Guid FactureId { get; set; }
    public Guid DalleId { get; set; }
    public string Reference { get; set; } = "";
    public decimal SurfaceOrigine { get; set; }
    public decimal SurfaceReajustee { get; set; }
    public string Type { get; set; } = TypesReajustement.DemandeClient;
    public string Motif { get; set; } = "";
    public string Par { get; set; } = "";
    public DateTime Le { get; set; }

    public decimal Ecart => SurfaceReajustee - SurfaceOrigine;
}
