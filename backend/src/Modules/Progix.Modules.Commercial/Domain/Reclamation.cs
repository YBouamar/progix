using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Domain;

/// <summary>
/// Réclamation d'un client, circuit en quatre étapes : traitement par le responsable désigné, vérification puis analyse par la Qualité, clôture.
/// Échéance = enregistrement plus le délai (décision D11), recalculée au renvoi en traitement et à la réaffectation.
/// </summary>
public class Reclamation : Entity
{
    public string Numero { get; set; } = "";
    public string Entite { get; set; } = "";
    public DateOnly DateReception { get; set; }
    public Guid FicheId { get; set; }
    public Guid? AffaireId { get; set; }
    public Guid? ProjetId { get; set; }
    /// <summary>Pièce concernée, facultative : bl ou facture, et son identifiant.</summary>
    public string? PieceType { get; set; }
    public Guid? PieceId { get; set; }
    public string? Projet { get; set; }
    public string? Ville { get; set; }
    public string Description { get; set; } = "";
    public string Support { get; set; } = SupportsReclamation.Telephone;
    public string Origine { get; set; } = OriginesReclamation.Decideur;
    public List<string> NatureProduits { get; set; } = [];
    public List<string> NatureServices { get; set; } = [];
    public string? NatureAutre { get; set; }
    public string Etape { get; set; } = EtapesReclamation.Traitement;
    public Guid EnregistreeParId { get; set; }
    public string EnregistreeParNom { get; set; } = "";
    // Traitement.
    public string? ServiceCode { get; set; }
    public Guid? ResponsableId { get; set; }
    public string? ResponsableNom { get; set; }
    public string Delai { get; set; } = DelaisReclamation.H48;
    public DateTime? Echeance { get; set; }
    public string? TypeTraitement { get; set; }
    public string? TypeTraitementAutre { get; set; }
    public string? ActionMenee { get; set; }
    public DateTime? TraitementViseLe { get; set; }
    public Guid? TraitementViseParId { get; set; }
    public int NombreRelances { get; set; }
    /// <summary>Escalade au directeur commercial, une seule fois par échéance dépassée (remise à nul à chaque nouvelle échéance).</summary>
    public DateTime? EscaladeLe { get; set; }
    // Vérification (Qualité).
    public DateOnly? VerificationPrevueLe { get; set; }
    public string? VerificationResultat { get; set; }
    public string? VerificationCommentaire { get; set; }
    public DateTime? VerificationViseeLe { get; set; }
    public Guid? VerificationViseeParId { get; set; }
    // Analyse (Qualité).
    public string? AnalyseCommentaire { get; set; }
    public bool? ActionCorrective { get; set; }
    public string? FicheProgresNumero { get; set; }
    public DateTime? AnalyseLe { get; set; }
    public Guid? AnalyseParId { get; set; }
    public DateTime? ClotureeLe { get; set; }
}
