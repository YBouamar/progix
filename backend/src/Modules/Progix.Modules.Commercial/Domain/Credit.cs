using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Domain;

/// <summary>Demande de plafond de crédit chez une société (décision D13) : avis du directeur commercial, puis décision de la direction générale.</summary>
public class DemandePlafond : Entity
{
    public Guid FicheId { get; set; }
    public string Entite { get; set; } = "";
    public Guid DemandeurId { get; set; }
    public string DemandeurNom { get; set; } = "";
    public decimal? PlafondActuel { get; set; }
    public decimal MontantDemande { get; set; }
    public string? ModaliteDemandee { get; set; }
    public string Garantie { get; set; } = Garanties.Aucune;
    public string? GarantieDetail { get; set; }
    public string? Motif { get; set; }
    public string Statut { get; set; } = StatutsPlafond.AttenteDirecteurCommercial;
    public string? AvisDC { get; set; }
    public bool? AvisDCFavorable { get; set; }
    public Guid? AvisDCParId { get; set; }
    public string? AvisDCParNom { get; set; }
    public DateTime? AvisDCLe { get; set; }
    public decimal? MontantAccorde { get; set; }
    public string? ModaliteAccordee { get; set; }
    public string? Conditions { get; set; }
    public Guid? DecisionParId { get; set; }
    public string? DecisionParNom { get; set; }
    public DateTime? DecisionLe { get; set; }
}

/// <summary>Ouverture de compte chez une société : une par fiche et par société, refaite après un refus.</summary>
public class OuvertureCompte : Entity
{
    public Guid FicheId { get; set; }
    public string Entite { get; set; } = "";
    public string Etape { get; set; } = EtapesOuverture.ValidationManager;
    public Guid DemandeParId { get; set; }
    public string DemandeParNom { get; set; } = "";
    public DateTime DemandeLe { get; set; } = DateTime.UtcNow;
    public Guid? ValidationParId { get; set; }
    public string? ValidationParNom { get; set; }
    public DateTime? ValidationLe { get; set; }
    public Guid? RevueParId { get; set; }
    public string? RevueParNom { get; set; }
    public DateTime? RevueLe { get; set; }
    public Guid? SaisieParId { get; set; }
    public string? SaisieParNom { get; set; }
    public DateTime? SaisieLe { get; set; }
    public string? Commentaire { get; set; }
}
