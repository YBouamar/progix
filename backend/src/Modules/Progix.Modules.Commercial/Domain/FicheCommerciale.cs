using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Domain;

/// <summary>
/// Fiche commerciale d'un prospect ou d'un client, commune aux deux sociétés. Tant qu'elle n'est pas rattachée à un partenaire, elle porte
/// l'identité et le contact du prospect ; après le rattachement, la fiche partenaire fait foi pour l'identité légale et les contacts.
/// </summary>
public class FicheCommerciale : Entity
{
    /// <summary>Partenaire de PROGIX, nul tant que le prospect n'est pas rattaché. Unique.</summary>
    public Guid? PartenaireId { get; set; }
    public string RaisonSociale { get; set; } = "";
    /// <summary>Nom normalisé (sans accents, casse ni ponctuation) : contrôle des doublons entre prospects.</summary>
    public string CleDoublon { get; set; } = "";
    public string Statut { get; set; } = StatutsTiers.Prospect;
    public string StatutProspect { get; set; } = StatutsProspect.Nouveau;
    public string Source { get; set; } = "terrain";
    public string? SourceDetail { get; set; }
    public string? Segment { get; set; }
    public string? Ville { get; set; }
    public string? Zone { get; set; }
    public string? Adresse { get; set; }
    // Contact et identité du prospect, vidés au rattachement (la fiche partenaire prend le relais).
    public string? ContactNom { get; set; }
    public string? ContactFonction { get; set; }
    public string? Telephone { get; set; }
    public string? Email { get; set; }
    /// <summary>morale, physique ou autre (un nom suffit).</summary>
    public string Nature { get; set; } = "autre";
    public string? Ice { get; set; }
    public string? Rc { get; set; }
    public string? IdentifiantFiscal { get; set; }
    public string? Patente { get; set; }
    public string? Cin { get; set; }
    // Identité complémentaire, absente de la fiche partenaire.
    public string? FormeJuridique { get; set; }
    public decimal? Capital { get; set; }
    public string? RepresentantLegal { get; set; }
    public string? ObjetSocial { get; set; }
    public string? Banque { get; set; }
    public List<string> ProduitsInteret { get; set; } = [];
    /// <summary>Identifiant d'origine d'un import (application salon : « salon:REF »).</summary>
    public string? ImportRef { get; set; }
    public DateTime? DevenuClientLe { get; set; }
    public bool Archive { get; set; }
}

/// <summary>
/// Conditions commerciales d'un client chez une société (décision D13) : commercial titulaire, région, code client, plafond, assurance crédit,
/// conditions de paiement. Une ligne par fiche et par société.
/// </summary>
public class ConditionsSociete : Entity
{
    public Guid FicheId { get; set; }
    public string Entite { get; set; } = "";
    public Guid? CommercialId { get; set; }
    public string? CommercialNom { get; set; }
    public Guid? RegionId { get; set; }
    /// <summary>Code client attribué par la comptabilité client à l'ouverture de compte ; unique par société.</summary>
    public string? CodeClient { get; set; }
    public string? CodeTarifaire { get; set; }
    public string? ModePaiement { get; set; }
    public string? DelaiPaiement { get; set; }
    public decimal? PlafondCredit { get; set; }
    public string? PlafondModalite { get; set; }
    public decimal? AssuranceCredit { get; set; }
    public DateTime? CompteOuvertLe { get; set; }
}

/// <summary>Historique du commercial titulaire d'une fiche chez une société : attribue le CA d'une facture au titulaire de sa date (décision D2).</summary>
public class HistoriquePortefeuille : Entity
{
    public Guid FicheId { get; set; }
    public string Entite { get; set; } = "";
    public Guid CommercialId { get; set; }
    public string CommercialNom { get; set; } = "";
    public DateOnly Du { get; set; }
    /// <summary>Dernier jour inclus ; nul pour le titulaire actuel.</summary>
    public DateOnly? Au { get; set; }
}
