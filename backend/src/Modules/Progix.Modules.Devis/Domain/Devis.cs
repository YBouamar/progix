using Progix.SharedKernel;

namespace Progix.Modules.Devis.Domain;

public static class EtatsDevis
{
    public const string Brouillon = "brouillon";
    public const string Envoye = "envoye";
    public const string Expire = "expire";
    public const string Valide = "valide";
    public const string Annule = "annule";
    public const string Remplace = "remplace";

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [Brouillon] = "Brouillon",
        [Envoye] = "Envoyé",
        [Expire] = "Expiré",
        [Valide] = "Validé",
        // Le code reste « annule » (données existantes) ; l'état s'affiche « Rejeté ».
        [Annule] = "Rejeté",
        [Remplace] = "Remplacé",
    };
}

public class DevisEntete : Entity
{
    /// <summary>Numéro d'offre : DEV-XXXXX-AAAA, par an, commun à toutes les versions.</summary>
    public string Numero { get; set; } = "";

    /// <summary>Entité émettrice : chaque entité a sa propre numérotation.</summary>
    public string Entite { get; set; } = "";
    public int Version { get; set; } = 1;
    public Guid ProjetId { get; set; }
    public string Etat { get; set; } = EtatsDevis.Brouillon;
    public DateOnly DateDevis { get; set; }
    public int DureeValidite { get; set; } = 30;
    /// <summary>Commercial du projet, recopié sur le devis : il se choisit sur le projet, pas sur le devis.</summary>
    public Guid? CommercialId { get; set; }
    public string? CommercialNom { get; set; }

    /// <summary>Ingénieur qui établit le devis (chiffrage technique). L'ingénieur d'exécution est celui de l'équipe du projet.</summary>
    public Guid? IngenieurId { get; set; }
    public string? IngenieurNom { get; set; }

    /// <summary>
    /// Ratio passif moyen saisi à la main (kg/m²). Le ratio calculé reste visible sur la fiche ; quand ce ratio existe,
    /// il est le seul affiché dans les conditions de l'offre. Null : pas de saisie, le ratio calculé s'applique.
    /// </summary>
    public decimal? RatioPassifSaisi { get; set; }

    /// <summary>
    /// Devis émis avant la remise par dalle (2026-12-24) : montants et présentation figés, avec la remise unique (<see cref="RemiseType"/>)
    /// retirée à la fin. Ses lignes portent aussi cette remise en DH/m², reprise quand il est dupliqué ou mis en nouvelle version.
    /// </summary>
    public bool AncienCalcul { get; set; }

    /// <summary>Remise unique au m² d'un devis à prix libre ou à l'ancien calcul (type « m2 ») ; 0 depuis la remise par dalle (<see cref="LigneDevis.RemiseM2"/>).</summary>
    public decimal RemiseM2 { get; set; }

    /// <summary>Motif unique des remises, obligatoire dès qu'une dalle en a une.</summary>
    public string? RemiseMotif { get; set; }

    /// <summary>Forme de la remise finale (décidé le 2026-12-12) : au m², en pourcentage du montant global, ou d'un montant.</summary>
    public string RemiseType { get; set; } = TypesRemise.M2;

    /// <summary>Pourcentage (type « pourcentage ») ou montant hors taxe (type « montant ») de la remise.</summary>
    public decimal RemiseValeur { get; set; }

    public List<Echeance> Echeances { get; set; } = [];
    public string? ModalitesContrat { get; set; }

    // Résultats du calcul, figés avec le devis.
    public decimal Forfait { get; set; }
    public bool ExonereTva { get; set; }
    public decimal SurfaceTotale { get; set; }
    /// <summary>Total hors taxe avant remise : base de la comparaison avec la pré-exécution, chiffrée sans remise.</summary>
    public decimal TotalHT { get; set; }
    public decimal RemiseTotale { get; set; }
    /// <summary>Total hors taxe du devis, remises déduites : la somme des montants nets des lignes.</summary>
    public decimal NetHT { get; set; }
    public decimal Tva { get; set; }
    public decimal TotalTTC { get; set; }

    // Signature électronique par mot de passe : obligatoire avant d'imprimer ou d'envoyer le devis.
    public string? SignePar { get; set; }
    public DateTime? SigneLe { get; set; }
    public string? Jeton { get; set; }

    public string CreePar { get; set; } = "";
    public DateTime? EnvoyeLe { get; set; }
    public DateTime? ValideLe { get; set; }
    public string? ValidePar { get; set; }
    public DateTime? AnnuleLe { get; set; }
    public string? AnnuleMotif { get; set; }

    /// <summary>Nom de la variante quand un projet a plusieurs devis en parallèle (« Sans mezzanine », « Hangar seul »). Facultatif.</summary>
    public string? Variante { get; set; }
    public DateTime? RemplaceLe { get; set; }

    /// <summary>
    /// Relecture interne du brouillon par le chef de projet ou le directeur : « validee » ou « refusee » (null : pas encore relu).
    /// Un brouillon ne peut être marqué envoyé qu'une fois validé ; toute modification du brouillon remet la relecture à zéro, sauf le seul changement d'ingénieur.
    /// </summary>
    public string? RevueEtat { get; set; }
    public DateTime? RevueLe { get; set; }
    public string? RevuePar { get; set; }
    /// <summary>Remarque de la relecture : obligatoire quand le brouillon est refusé, pour dire pourquoi.</summary>
    public string? RevueRemarque { get; set; }
    public List<EvenementDevis> Evenements { get; set; } = [];
    public List<LigneDevis> Lignes { get; set; } = [];

    /// <summary>
    /// Devis d'une activité hors post-tension (lot 4 BECOMAR) : prix au m² saisi librement par zone, sans calcul ni données ADAPT.
    /// Fixé à la création d'après l'activité du projet, repris par les copies et nouvelles versions.
    /// </summary>
    public bool PrixLibre { get; set; }

    /// <summary>Activité du projet au moment du devis, pour l'objet du document (devis à prix libre).</summary>
    public string? Activite { get; set; }

    public DateOnly Echeance => DateDevis.AddDays(DureeValidite);
}

/// <summary>Échéance de paiement en pourcentage. La retenue de garantie est comprise dans les 100 %.</summary>
public class Echeance
{
    public string Label { get; set; } = "";
    public decimal Pourcentage { get; set; }
    public bool Retenue { get; set; }
}

public class LigneDevis : Entity
{
    public Guid DevisId { get; set; }
    public Guid DalleId { get; set; }
    public int Ordre { get; set; }
    public string Reference { get; set; } = "";
    public string Emplacement { get; set; } = "";
    public decimal Surface { get; set; }
    public decimal RatioActif { get; set; }

    /// <summary>Saisi et repris sur les documents, sans effet sur le prix.</summary>
    public decimal RatioPassif { get; set; }

    /// <summary>
    /// Ratio passif moyen de la dalle annoncé dans les conditions de l'offre (kg/m²), modifiable dalle par dalle.
    /// Null : la dalle prend le ratio passif moyen du devis (saisi, sinon calculé).
    /// </summary>
    public decimal? RatioPassifMoyen { get; set; }

    /// <summary>
    /// Étage commun (coché par défaut) : la dalle entre dans le ratio passif moyen du devis. Décochée, elle est annoncée à part
    /// dans les conditions de l'offre avec son propre ratio, et sort du calcul de la moyenne.
    /// </summary>
    public bool EtageCommun { get; set; } = true;
    public List<SystemeLigne> Systemes { get; set; } = [];
    /// <summary>Prix au m² hors taxe : calculé (post-tension, entier) ou saisi (devis à prix libre, alors prix unitaire de l'unité de la ligne).</summary>
    public decimal PrixM2 { get; set; }

    /// <summary>Unité de chiffrage d'une ligne à prix libre (lot 5) : m² (surface de la zone, par défaut), forfait, ml, u, h.</summary>
    public string Unite { get; set; } = UnitesLigne.M2;

    /// <summary>Quantité dans l'unité de la ligne, hors m² (le m² prend la surface de la zone).</summary>
    public decimal Quantite { get; set; }

    /// <summary>Quantité chiffrée : la surface pour le m², sinon la quantité saisie.</summary>
    public decimal Base => Unite == UnitesLigne.M2 ? Surface : Quantite;

    /// <summary>Montant avant remise : prix au m² × surface.</summary>
    public decimal MontantHT { get; set; }

    /// <summary>Remise de la dalle, en DH/m² sur son prix unitaire (décidée le 2026-12-24).</summary>
    public decimal RemiseM2 { get; set; }

    /// <summary>Prix net au m² : celui du devis imprimé, de la facture et des paiements.</summary>
    public decimal PrixNet => Math.Max(0, PrixM2 - RemiseM2);

    /// <summary>Montant de la ligne, remise déduite, arrondi au centime comme la ligne de facture.</summary>
    public decimal MontantNet => Math.Round(PrixNet * Base, 2);
}

/// <summary>Un système est désigné par son nombre de torons.</summary>
public class SystemeLigne
{
    public int Torons { get; set; }
    public decimal Ancrages { get; set; }
    public decimal Gaine { get; set; }
}

/// <summary>Historique du devis : quoi, qui, quand.</summary>
public class EvenementDevis : Entity
{
    public Guid DevisId { get; set; }
    public string Quoi { get; set; } = "";
    public string Qui { get; set; } = "";
}

/// <summary>Valeurs proposées à la création d'un devis, réglables dans le Paramétrage. Une seule ligne.</summary>
public class ParametresDevis
{
    public int Id { get; set; } = 1;
    public int DureeValidite { get; set; } = 30;
    public string? Modalites { get; set; }
    public List<Echeance> Echeances { get; set; } = [];

    /// <summary>Grille unique des forfaits en DH/m², par tranche de surface totale du devis, tous types de construction confondus.</summary>
    public List<TrancheForfait> Forfaits { get; set; } = [];
    public string? ModifiePar { get; set; }
    public DateTime? ModifieLe { get; set; }

    /// <summary>Grille d'origine : la règle de l'immeuble jusqu'ici (100 DH/m², 85 DH/m² à partir de 10 000 m²), à ajuster dans le Paramétrage.</summary>
    public static List<TrancheForfait> ForfaitsParDefaut() => [new() { APartirDe = 0, Prix = 100 }, new() { APartirDe = 10000, Prix = 85 }];

    public const string ModalitesParDefaut =
        "Délais des études : plan d'exécution en 5 jours par dalle après réception du plan de coffrage, des réservations et des hypothèses de charges.\n" +
        "Modification des plans d'exécution : 10 DH par m². Béton : fck = 35 MPa.";

    public static List<Echeance> EcheancesParDefaut() =>
    [
        new() { Label = "Avance à la signature du contrat", Pourcentage = 30 },
        new() { Label = "De chaque dalle, à la livraison", Pourcentage = 60 },
        new() { Label = "Retenue de garantie, payable 6 mois après la livraison", Pourcentage = 10, Retenue = true },
    ];
}

/// <summary>Tranche de la grille des forfaits : à partir de cette surface totale (m²), le forfait vaut ce prix (DH/m²), jusqu'à la tranche suivante.</summary>
public class TrancheForfait
{
    public decimal APartirDe { get; set; }
    public decimal Prix { get; set; }
}

public class CompteurDevis
{
    public string Cle { get; set; } = "";
    public int Valeur { get; set; }
}

/// <summary>Unités de chiffrage d'une ligne de devis à prix libre (lot 5, décidé le 2026-12-12 : forfait, métré ou autre unité, choisie par ligne).</summary>
public static class UnitesLigne
{
    public const string M2 = "m2", Forfait = "forfait", Ml = "ml", Unite = "u", Heure = "h";

    public static readonly IReadOnlyDictionary<string, string> Symboles = new Dictionary<string, string>
    {
        [M2] = "m²", [Forfait] = "forfait", [Ml] = "ml", [Unite] = "u", [Heure] = "h",
    };
}

/// <summary>Formes de la remise finale d'un devis.</summary>
public static class TypesRemise
{
    public const string M2 = "m2", Pourcentage = "pourcentage", Montant = "montant";
    public static readonly string[] Tous = [M2, Pourcentage, Montant];
}
