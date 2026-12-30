using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>États d'une demande du planning.</summary>
public static class EtatsDemande
{
    public const string AAffecter = "a_affecter";
    public const string Affectee = "affectee";
    public const string EnCours = "en_cours";
    public const string Envoyee = "envoyee";
    public const string Validee = "validee";
    public const string Annulee = "annulee";

    /// <summary>Ni envoyée ni annulée : ces demandes sont surveillées.</summary>
    public static readonly string[] Ouvertes = [AAffecter, Affectee, EnCours];

    /// <summary>Restent dans le planning (décidé le 2026-12-30) : devenue un projet ou envoyée, une demande n'en sort que validée ou annulée.</summary>
    public static readonly string[] AuPlanning = [.. Ouvertes, Envoyee];

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [AAffecter] = "À affecter", [Affectee] = "Affectée", [EnCours] = "En cours", [Envoyee] = "Envoyée", [Validee] = "Validée", [Annulee] = "Annulée",
    };
}

/// <summary>Alerte sur la date limite d'envoi. La date n'a pas d'heure : « dans les 24 h » veut dire aujourd'hui ou demain.</summary>
public static class AlerteDemande
{
    public const string Aucune = "aucune";
    public const string Proche = "proche";
    public const string Retard = "retard";

    public static string Pour(DateOnly? limite, string etat, DateOnly aujourdhui) =>
        limite is not { } l || !EtatsDemande.Ouvertes.Contains(etat) ? Aucune
        : l < aujourdhui ? Retard
        : l <= aujourdhui.AddDays(1) ? Proche
        : Aucune;
}

/// <summary>
/// Demande reçue avant d'être un projet (décidé le 2026-12-23) : un libellé suffit. Elle s'affecte à des ingénieurs avec une date limite d'envoi,
/// puis devient un projet sans ressaisie. Rien ne s'efface : une demande s'annule avec son motif.
/// </summary>
public class DemandePlanning : Entity
{
    /// <summary>Contexte de dépôt des fichiers de la demande ; ils passent dans le contexte du projet à la transformation.</summary>
    public const string Contexte = "demande_planning";
    public const int LibelleMax = 200;
    public const int TexteMax = 2000;
    public const int MotifMax = 500;

    public string Libelle { get; set; } = "";
    public string? Description { get; set; }
    public string? Ville { get; set; }
    /// <summary>Nom du client en texte libre : jamais associé seul à une fiche client.</summary>
    public string? Client { get; set; }
    public Guid? CommercialId { get; set; }
    public string? CommercialNom { get; set; }
    public string? Entite { get; set; }
    public DateOnly DateEntree { get; set; }
    public string? Remarque { get; set; }
    public string Etat { get; set; } = EtatsDemande.AAffecter;
    public Guid CreeParId { get; set; }
    public string CreePar { get; set; } = "";

    /// <summary>Date limite d'envoi au client.</summary>
    public DateOnly? DateLimite { get; set; }
    /// <summary>Moment où cette date limite a été fixée : un avis n'est jamais plus ancien qu'elle.</summary>
    public DateTime? DateLimiteFixeeLe { get; set; }
    public List<IngenieurDemande> Ingenieurs { get; set; } = [];

    public DateTime? CommenceLe { get; set; }
    public string? CommencePar { get; set; }
    public DateTime? EnvoyeeLe { get; set; }
    public string? EnvoyeePar { get; set; }
    /// <summary>Envoyée d'elle-même, par l'envoi d'un devis du projet lié.</summary>
    public bool EnvoyeeParDevis { get; set; }
    /// <summary>Validation par le chef de projet ou le directeur : la demande sort du planning, sa date reste sur la fiche du projet.</summary>
    public DateTime? ValideeLe { get; set; }
    public string? ValideePar { get; set; }
    public DateTime? AnnuleeLe { get; set; }
    public string? AnnuleePar { get; set; }
    public string? AnnulationMotif { get; set; }

    public Guid? ProjetId { get; set; }
    public DateTime? TransformeeLe { get; set; }
    public string? TransformeePar { get; set; }

    /// <summary>Avance à chaque modification : une saisie faite sur une version dépassée est refusée.</summary>
    public int Version { get; set; } = 1;

    /// <summary>Informations de la demande : modifiables même envoyée ou devenue un projet (2026-12-24), sans effet sur ce projet.</summary>
    public string? RefusModifier() =>
        Etat == EtatsDemande.Validee ? "Cette demande est validée : elle ne se modifie plus. Le chef de projet ou le directeur peut annuler sa validation." :
        Etat == EtatsDemande.Annulee ? "Cette demande est annulée : elle ne se modifie plus. Le chef de projet ou le directeur peut la rétablir." : null;

    /// <summary>Ingénieurs et date limite : tant que la demande n'est ni envoyée ni annulée.</summary>
    public string? RefusAffecter() =>
        Etat == EtatsDemande.Envoyee ? "Cette demande est envoyée : ses ingénieurs et sa date limite ne changent plus. Le chef de projet ou le directeur peut annuler l'envoi." : RefusModifier();

    public string? RefusCommencer() => Etat switch
    {
        EtatsDemande.Affectee => null,
        EtatsDemande.AAffecter => "Affectez un ingénieur avant de commencer.",
        EtatsDemande.EnCours => "Le travail sur cette demande a déjà commencé.",
        _ => RefusAffecter(),
    };

    public string? RefusEnvoyer() => Etat switch
    {
        EtatsDemande.EnCours => null,
        EtatsDemande.Envoyee => "Cette demande est déjà envoyée.",
        EtatsDemande.Annulee or EtatsDemande.Validee => RefusModifier(),
        _ => "Commencez la demande avant de la marquer envoyée.",
    };

    public string? RefusAnnulerEnvoi() => Etat == EtatsDemande.Envoyee ? null : "Cette demande n'est pas envoyée.";

    public string? RefusAnnuler() => Etat switch
    {
        EtatsDemande.Annulee => "Cette demande est déjà annulée.",
        EtatsDemande.Validee => "Cette demande est validée : annulez d'abord sa validation.",
        EtatsDemande.Envoyee => "Cette demande est envoyée : annulez d'abord son envoi.",
        _ => null,
    };

    public string? RefusRetablir() => Etat == EtatsDemande.Annulee ? null : "Cette demande n'est pas annulée.";

    public string? RefusTransformer() =>
        ProjetId is not null ? "Cette demande est déjà devenue un projet."
        : Etat is EtatsDemande.EnCours or EtatsDemande.Envoyee ? null
        : Etat is EtatsDemande.Annulee or EtatsDemande.Validee ? RefusModifier()
        : "Commencez la demande avant de la transformer en projet.";

    /// <summary>Se valide une demande envoyée, ou devenue un projet même si rien n'est encore envoyé.</summary>
    public string? RefusValider() => Etat switch
    {
        EtatsDemande.Envoyee => null,
        EtatsDemande.Validee => "Cette demande est déjà validée.",
        EtatsDemande.Annulee => RefusModifier(),
        _ => ProjetId is not null ? null : "Une demande se valide une fois envoyée ou devenue un projet.",
    };

    public string? RefusAnnulerValidation() => Etat == EtatsDemande.Validee ? null : "Cette demande n'est pas validée.";

    public void FixerLimite(DateOnly? date)
    {
        if (DateLimite == date) return;
        DateLimite = date;
        DateLimiteFixeeLe = date is null ? null : DateTime.UtcNow;
    }

    /// <summary>« À affecter » ou « Affectée » selon ses ingénieurs ; une demande commencée ne revient pas en arrière.</summary>
    public void SuivreAffectation()
    {
        if (Etat is EtatsDemande.AAffecter or EtatsDemande.Affectee) Etat = Ingenieurs.Count > 0 ? EtatsDemande.Affectee : EtatsDemande.AAffecter;
    }

    public void Commencer(string par)
    {
        Etat = EtatsDemande.EnCours;
        CommenceLe = DateTime.UtcNow;
        CommencePar = par;
    }

    public void Envoyer(string par, bool parDevis = false)
    {
        Etat = EtatsDemande.Envoyee;
        EnvoyeeLe = DateTime.UtcNow;
        EnvoyeePar = par;
        EnvoyeeParDevis = parDevis;
    }

    public void AnnulerEnvoi()
    {
        Etat = EtatsDemande.EnCours;
        EnvoyeeLe = null;
        EnvoyeePar = null;
        EnvoyeeParDevis = false;
    }

    public void Valider(string par)
    {
        Etat = EtatsDemande.Validee;
        ValideeLe = DateTime.UtcNow;
        ValideePar = par;
    }

    /// <summary>La demande revient dans le planning : envoyée si elle l'avait été, sinon en cours.</summary>
    public void AnnulerValidation()
    {
        Etat = EnvoyeeLe is not null ? EtatsDemande.Envoyee : EtatsDemande.EnCours;
        ValideeLe = null;
        ValideePar = null;
    }

    /// <summary>Devis envoyé après la validation : l'envoi est noté, la demande ne revient pas dans le planning.</summary>
    public void NoterEnvoi(string par)
    {
        EnvoyeeLe = DateTime.UtcNow;
        EnvoyeePar = par;
        EnvoyeeParDevis = true;
    }

    public void Annuler(string motif, string par)
    {
        Etat = EtatsDemande.Annulee;
        AnnuleeLe = DateTime.UtcNow;
        AnnuleePar = par;
        AnnulationMotif = motif;
    }

    /// <summary>La demande retrouve l'état que disent son travail commencé et ses ingénieurs.</summary>
    public void Retablir()
    {
        Etat = CommenceLe is not null ? EtatsDemande.EnCours : EtatsDemande.AAffecter;
        SuivreAffectation();
        AnnuleeLe = null;
        AnnuleePar = AnnulationMotif = null;
    }
}

/// <summary>Ingénieur affecté à une demande. Son nom est gardé : un compte désactivé ensuite reste affiché.</summary>
public class IngenieurDemande
{
    public Guid DemandeId { get; set; }
    public Guid UserId { get; set; }
    public string UserNom { get; set; } = "";
    public DateTime AffecteLe { get; set; } = DateTime.UtcNow;
    public string AffectePar { get; set; } = "";
    /// <summary>Rang dans la demande : le premier encore actif est l'ingénieur d'étude du projet qui en vient.</summary>
    public int Ordre { get; set; }
}
