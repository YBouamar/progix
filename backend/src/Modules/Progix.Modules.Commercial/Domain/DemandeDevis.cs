using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Domain;

/// <summary>Statuts d'une demande de devis (décidée le 2026-12-14) : en attente de la décision du chef de projet, validée ou annulée.</summary>
public static class StatutsDemandeDevis
{
    public const string EnAttente = "en_attente", Validee = "validee", Annulee = "annulee";

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [EnAttente] = "En attente", [Validee] = "Validée", [Annulee] = "Annulée",
    };
}

/// <summary>
/// Demande de devis (décidée le 2026-12-14) : le commercial décrit le besoin d'un prospect ou d'un client (type de construction, surface estimée,
/// prestations, plans, note), éventuellement pour une affaire ; le chef de projet la valide (projet, ingénieurs et devis brouillon créés) ou l'annule
/// avec un motif. Elle remplace la « demande d'étude » d'une affaire (D8), qui n'était qu'une date et un avis.
/// </summary>
public class DemandeDevis : Entity
{
    /// <summary>DDV-00001-2026, par société et par an.</summary>
    public string Code { get; set; } = "";
    public string Entite { get; set; } = "";
    public Guid FicheId { get; set; }
    public Guid? AffaireId { get; set; }
    /// <summary>Commercial de la demande : celui de l'affaire, sinon la personne qui la crée si elle est commerciale, sinon le titulaire du client.</summary>
    public Guid CommercialId { get; set; }
    public string CommercialNom { get; set; } = "";
    public Guid CreeParId { get; set; }
    public string CreeParNom { get; set; } = "";
    /// <summary>Libellé du futur projet.</summary>
    public string Libelle { get; set; } = "";
    public string? Ville { get; set; }
    /// <summary>Code du type de construction (Paramétrage).</summary>
    public string TypeConstruction { get; set; } = "";
    /// <summary>Surface estimée en m².</summary>
    public decimal Surface { get; set; }
    /// <summary>Types de prestation : codes des activités du paramétrage, au moins un.</summary>
    public List<string> Activites { get; set; } = [];
    public string? Note { get; set; }

    public string Statut { get; set; } = StatutsDemandeDevis.EnAttente;
    public DateTime? DecideLe { get; set; }
    public Guid? DecideParId { get; set; }
    public string? DecideParNom { get; set; }
    public string? MotifAnnulation { get; set; }

    // Validation : ce que le chef de projet a choisi et ce qui a été créé. Le projet est noté dès sa création, pour qu'une validation
    // interrompue reprenne sans créer un second projet.
    /// <summary>Activité du projet créé (une des prestations de la demande).</summary>
    public string? ActiviteProjet { get; set; }
    public Guid? IngenieurDevisId { get; set; }
    public string? IngenieurDevisNom { get; set; }
    public Guid? IngenieurExecutionId { get; set; }
    public string? IngenieurExecutionNom { get; set; }
    public Guid? ProjetId { get; set; }
    public string? ProjetCode { get; set; }
    public Guid? DevisId { get; set; }
    public string? DevisNumero { get; set; }
    public bool PlansCopies { get; set; }

    // Estimation indicative calculée à la création (voir EstimationDevis).
    public decimal? EstimationHT { get; set; }
    public decimal? EstimationTTC { get; set; }
    public int EstimationDevis { get; set; }
    public List<EstimationActiviteDemande> Estimations { get; set; } = [];

    /// <summary>Avis de retard envoyé au chef de projet (une seule fois par demande).</summary>
    public DateTime? AlerteRetardLe { get; set; }
}

/// <summary>Estimation d'une prestation, gardée avec la demande.</summary>
public class EstimationActiviteDemande
{
    public string Activite { get; set; } = "";
    /// <summary>type (même activité et même type de construction), activite (activité seule) ou aucune (pas assez d'historique).</summary>
    public string Base { get; set; } = "";
    public int Devis { get; set; }
    public decimal? PrixM2 { get; set; }
    public decimal? MontantHT { get; set; }
}
