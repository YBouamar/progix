using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Domain;

/// <summary>Objectif annuel de CA commercial HT d'un commercial chez une société (décision D7).</summary>
public class Objectif : Entity
{
    public Guid CommercialId { get; set; }
    public string Entite { get; set; } = "";
    public int Annee { get; set; }
    public decimal Montant { get; set; }
}

/// <summary>CA prévu d'une région commerciale, chez une société, par mois et décade (1 : jours 1 à 10 ; 2 : 11 à 20 ; 3 : 21 à la fin).</summary>
public class CaPrevu : Entity
{
    public Guid RegionId { get; set; }
    public string Entite { get; set; } = "";
    public int Annee { get; set; }
    public int Mois { get; set; }
    public int Decade { get; set; }
    public decimal Montant { get; set; }
}

/// <summary>CA annuel HT d'avant PROGIX, importé une fois et marqué « historique » (décision D9). Clé : le partenaire, la fiche pouvant manquer.</summary>
public class CaHistorique : Entity
{
    public Guid PartenaireId { get; set; }
    public string Entite { get; set; } = "";
    public int Annee { get; set; }
    public decimal Montant { get; set; }
    public string ImportePar { get; set; } = "";
}

/// <summary>
/// Photo hebdomadaire de la balance âgée d'un client chez une société (décision D14), enregistrée par la tâche de fond pour comparer dans le temps.
/// Âge depuis la date de facture. « Dont impayés » et « dont effets » sont compris dans les tranches, jamais ajoutés au total (décision D15).
/// </summary>
public class PhotoBalance : Entity
{
    public DateOnly DateSituation { get; set; }
    public string Entite { get; set; } = "";
    public Guid PartenaireId { get; set; }
    public Guid? CommercialId { get; set; }
    public decimal Moins20j { get; set; }
    public decimal De20a40j { get; set; }
    public decimal De40a60j { get; set; }
    public decimal De60a90j { get; set; }
    public decimal De90a120j { get; set; }
    public decimal De120a180j { get; set; }
    public decimal Plus180j { get; set; }
    public decimal Echu { get; set; }
    public decimal DontImpayes { get; set; }
    public decimal DontEffets { get; set; }
    public decimal BlNonFactures { get; set; }
    /// <summary>Somme des tranches plus les bons non facturés.</summary>
    public decimal Total { get; set; }
}

/// <summary>Commentaire de suivi d'un chèque ou effet retourné impayé ; la régularisation, elle, se constate (décision D15).</summary>
public class SuiviImpaye : Entity
{
    /// <summary>projets ou negoce (<see cref="SharedKernel.SourcesPieces"/>).</summary>
    public string Source { get; set; } = "";
    public Guid EncaissementId { get; set; }
    public string Entite { get; set; } = "";
    public string Commentaire { get; set; } = "";
    public Guid ParId { get; set; }
    public string ParNom { get; set; } = "";
}

/// <summary>Avis de la cloche pour une personne (validations, affectations, alertes du module). Vidé au-delà de quelques mois.</summary>
public class AvisCommercial : Entity
{
    public Guid UserId { get; set; }
    public string Genre { get; set; } = GenresAvis.AValider;
    public string Titre { get; set; } = "";
    public string Texte { get; set; } = "";
    public string Lien { get; set; } = "";
    public string? Par { get; set; }
    public bool Lu { get; set; }
}
