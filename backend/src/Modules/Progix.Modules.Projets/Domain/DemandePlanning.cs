using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>États d'une demande du planning.</summary>
public static class EtatsDemande
{
    public const string AAffecter = "a_affecter";
    public const string Affectee = "affectee";
    public const string EnCours = "en_cours";
    public const string Envoyee = "envoyee";
    public const string Annulee = "annulee";

    /// <summary>Ni envoyée ni annulée : ces demandes sont surveillées.</summary>
    public static readonly string[] Ouvertes = [AAffecter, Affectee, EnCours];

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [AAffecter] = "À affecter", [Affectee] = "Affectée", [EnCours] = "En cours", [Envoyee] = "Envoyée", [Annulee] = "Annulée",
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
    /// <summary>Longueur gardée en base : le motif d'une demande de devis annulée peut être plus long que celui saisi ici.</summary>
    public const int MotifGardeMax = 1000;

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
    /// <summary>Demande de devis dont vient cette ligne (décidé le 2026-12-23) ; null pour une demande saisie dans le planning.</summary>
    public Guid? DemandeDevisId { get; set; }
    public string? DemandeDevisCode { get; set; }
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
    public DateTime? AnnuleeLe { get; set; }
    public string? AnnuleePar { get; set; }
    public string? AnnulationMotif { get; set; }

    public Guid? ProjetId { get; set; }
    public DateTime? TransformeeLe { get; set; }
    public string? TransformeePar { get; set; }

    /// <summary>Avance à chaque modification : une saisie faite sur une version dépassée est refusée.</summary>
    public int Version { get; set; } = 1;

    /// <summary>Demande de devis ni validée ni annulée : elle se décide sur son écran, aucun geste du planning ne s'y applique.</summary>
    public bool AttendDecision => DemandeDevisId is not null && Etat == EtatsDemande.AAffecter;

    /// <summary>Demande de devis annulée sur son écran, sans avoir jamais été validée.</summary>
    public bool AnnuleeAvantDecision => DemandeDevisId is not null && Etat == EtatsDemande.Annulee && CommenceLe is null;

    private string? RefusAttente() => AttendDecision
        ? $"La demande de devis {DemandeDevisCode} attend sa décision : validez-la ou annulez-la sur son écran, dans les demandes de devis." : null;

    /// <summary>Informations de la demande (libellé, client, ville...) : celles d'une demande de devis ne se saisissent pas dans le planning.</summary>
    public string? RefusSaisir() => DemandeDevisId is not null
        ? $"Ces informations viennent de la demande de devis {DemandeDevisCode} : elles se modifient sur son écran, dans les demandes de devis." : RefusModifier();

    /// <summary>Informations de la demande : modifiables même envoyée ou devenue un projet (2026-12-24), sans effet sur ce projet.</summary>
    public string? RefusModifier() => RefusAttente()
        ?? (Etat == EtatsDemande.Annulee ? "Cette demande est annulée : elle ne se modifie plus. Le chef de projet ou le directeur peut la rétablir." : null);

    /// <summary>Ingénieurs et date limite : tant que la demande n'est ni envoyée ni annulée. Une demande de devis les reçoit d'abord à sa validation.</summary>
    public string? RefusAffecter() => RefusAttente()
        ?? (Etat == EtatsDemande.Envoyee ? "Cette demande est envoyée : ses ingénieurs et sa date limite ne changent plus. Le chef de projet ou le directeur peut annuler l'envoi." : RefusModifier());

    public string? RefusCommencer() => RefusAttente() ?? Etat switch
    {
        EtatsDemande.Affectee => null,
        EtatsDemande.AAffecter => "Affectez un ingénieur avant de commencer.",
        EtatsDemande.EnCours => "Le travail sur cette demande a déjà commencé.",
        _ => RefusAffecter(),
    };

    public string? RefusEnvoyer() => RefusAttente() ?? Etat switch
    {
        EtatsDemande.EnCours => null,
        EtatsDemande.Envoyee => "Cette demande est déjà envoyée.",
        EtatsDemande.Annulee => RefusModifier(),
        _ => "Commencez la demande avant de la marquer envoyée.",
    };

    public string? RefusAnnulerEnvoi() => Etat == EtatsDemande.Envoyee ? null : "Cette demande n'est pas envoyée.";

    public string? RefusAnnuler() => RefusAttente() ?? Etat switch
    {
        EtatsDemande.Annulee => "Cette demande est déjà annulée.",
        EtatsDemande.Envoyee => "Cette demande est envoyée : annulez d'abord son envoi.",
        _ => null,
    };

    public string? RefusRetablir() => AnnuleeAvantDecision
        ? $"La demande de devis {DemandeDevisCode} a été annulée : elle ne se rétablit pas, le commercial en crée une nouvelle."
        : Etat == EtatsDemande.Annulee ? null : "Cette demande n'est pas annulée.";

    public string? RefusTransformer() => RefusAttente() ??
        (ProjetId is not null ? "Cette demande est déjà devenue un projet."
        : Etat is EtatsDemande.EnCours or EtatsDemande.Envoyee ? null
        : Etat == EtatsDemande.Annulee ? RefusModifier()
        : "Commencez la demande avant de la transformer en projet.");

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

    public void Annuler(string motif, string par)
    {
        Etat = EtatsDemande.Annulee;
        AnnuleeLe = DateTime.UtcNow;
        AnnuleePar = par;
        AnnulationMotif = motif;
    }

    /// <summary>
    /// Demande de devis validée : la ligne reçoit son projet, l'ingénieur du devis et la date limite, et passe « En cours ». Rejouable : une ligne envoyée,
    /// ou annulée depuis le planning après la validation, ne bouge plus.
    /// </summary>
    public void ValiderDemandeDevis(Guid projetId, Guid ingenieurId, string ingenieurNom, DateOnly? dateLimite, string par)
    {
        if (Etat == EtatsDemande.Envoyee || (Etat == EtatsDemande.Annulee && !AnnuleeAvantDecision)) return;
        var le = DateTime.UtcNow;
        if (ProjetId != projetId) (ProjetId, TransformeeLe, TransformeePar) = (projetId, le, par);
        if (Ingenieurs.Count != 1 || Ingenieurs[0].UserId != ingenieurId)
        {
            Ingenieurs.Clear();
            Ingenieurs.Add(new IngenieurDemande { DemandeId = Id, UserId = ingenieurId, UserNom = ingenieurNom, AffecteLe = TransformeeLe!.Value, AffectePar = par });
        }
        if (DateLimite != dateLimite) (DateLimite, DateLimiteFixeeLe) = (dateLimite, dateLimite is null ? null : le);
        if (Etat == EtatsDemande.EnCours) return;
        (AnnuleeLe, AnnuleePar, AnnulationMotif) = (null, null, null);
        Commencer(par);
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
    /// <summary>Rang dans la demande : le premier est proposé comme ingénieur du devis.</summary>
    public int Ordre { get; set; }
}
