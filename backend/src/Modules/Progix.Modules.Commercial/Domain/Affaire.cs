using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Domain;

/// <summary>
/// Affaire commerciale : un marché suivi du premier contact à la commande. Elle porte une société et se lie aux pièces de PROGIX
/// (projet, devis et commande de vente). Après le lien, le projet fait foi pour ville, adresse, surface et intervenants (réserve L12).
/// </summary>
public class Affaire : Entity
{
    public string Code { get; set; } = "";
    public string Entite { get; set; } = "";
    public Guid FicheId { get; set; }
    public Guid CommercialId { get; set; }
    public string CommercialNom { get; set; } = "";
    /// <summary>Libellé du projet du client.</summary>
    public string Projet { get; set; } = "";
    public string? TypeProjet { get; set; }
    public string? Ville { get; set; }
    public string? Adresse { get; set; }
    public decimal? Surface { get; set; }
    /// <summary>CA estimé HT : compte au carnet tant qu'aucune pièce n'est liée (« estimé, à relier », décision D16).</summary>
    public decimal? CaEstime { get; set; }
    public List<string> Produits { get; set; } = [];
    public string Source { get; set; } = "terrain";
    public string Statut { get; set; } = StatutsAffaire.Contact;
    public DateOnly? DateAppelOffre { get; set; }
    public DateOnly? DateDebutLivraison { get; set; }
    public string? ObservationsMarche { get; set; }
    // Prescripteurs : partenaires de PROGIX, quel que soit leur type (décision D12).
    public Guid? MaitreOuvrageId { get; set; }
    public Guid? ArchitecteId { get; set; }
    public Guid? BetId { get; set; }
    public Guid? BctId { get; set; }
    public string? DecideurNom { get; set; }
    public string? DecideurFonction { get; set; }
    public string? DecideurTelephone { get; set; }
    public string? DecideurEmail { get; set; }
    // Étude et offre.
    public bool PlanArchiRecu { get; set; }
    public string? PlanArchiFormat { get; set; }
    public bool PlanBARecu { get; set; }
    public string? PlanBAFormat { get; set; }
    public bool OptimisationEtude { get; set; }
    public bool EtudeComparative { get; set; }
    public bool EtudeParasismique { get; set; }
    public bool PlanDePose { get; set; }
    public bool PriseDeCotes { get; set; }
    /// <summary>ml ou m2.</summary>
    public string? DevisUnite { get; set; }
    /// <summary>Technicien d'étude : une personne de qualité ingénieur (décision D8).</summary>
    public Guid? TechnicienId { get; set; }
    public string? TechnicienNom { get; set; }
    public DateOnly? DebutEtude { get; set; }
    public DateOnly? DateOffre { get; set; }
    /// <summary>Étude demandée aux ingénieurs (action « Demander l'étude »).</summary>
    public DateTime? EtudeDemandeeLe { get; set; }
    public string? ProchaineAction { get; set; }
    public DateOnly? ProchaineActionDate { get; set; }
    // Résultat.
    public DateOnly? DateAccroche { get; set; }
    public DateOnly? DateCloture { get; set; }
    public string? MotifPerte { get; set; }
    public string? MotifPerteDetail { get; set; }
    public string? ProduitPerdu { get; set; }
    public string? JustificatifPerte { get; set; }
    public Guid? ConcurrentId { get; set; }
    public string? ObservationsTC { get; set; }
    /// <summary>Dernier recalcul d'après les pièces liées (lecture, source de vérité).</summary>
    public DateTime? RecalculeLe { get; set; }
}

/// <summary>Lien d'une affaire vers une pièce de PROGIX ; une pièce n'est liée qu'à une seule affaire.</summary>
public class LienAffaire : Entity
{
    public Guid AffaireId { get; set; }
    /// <summary>projet, devis_vente ou commande_vente (<see cref="SharedKernel.TypesPiece"/>).</summary>
    public string Type { get; set; } = "";
    public Guid CibleId { get; set; }
    public string? Numero { get; set; }
    public string? Libelle { get; set; }
    public string LiePar { get; set; } = "";
}

/// <summary>Compte rendu ou trace dans la chronologie d'une affaire ou d'une fiche.</summary>
public class ActiviteCommerciale : Entity
{
    public string Type { get; set; } = TypesActivite.Note;
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public string Contenu { get; set; } = "";
    public Guid? AffaireId { get; set; }
    public Guid? FicheId { get; set; }
    /// <summary>Nul pour une trace écrite par l'application (« PROGIX »).</summary>
    public Guid? AuteurId { get; set; }
    public string AuteurNom { get; set; } = "";
}

/// <summary>Prévision de livraison d'une affaire pour un mois, en HT.</summary>
public class LivraisonPrevue : Entity
{
    public Guid AffaireId { get; set; }
    public int Annee { get; set; }
    public int Mois { get; set; }
    public decimal Montant { get; set; }
}
