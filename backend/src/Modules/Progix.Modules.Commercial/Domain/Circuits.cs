using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Domain;

/// <summary>
/// Circuit d'ouverture de compte chez une société (décisions D3 et D13) : validation du manager commercial, revue de la direction des
/// ressources (responsable administratif), saisie du code client par la comptabilité client. Un refus avec motif est possible à chaque étape,
/// la demande est ensuite refaite. Chaque transition renvoie un message en français prêt à afficher, ou null quand elle est appliquée ;
/// les droits (qui peut agir) se contrôlent dans les points d'accès, avec <see cref="Fonctionnalite"/>.
/// </summary>
public static class CircuitOuverture
{
    public const int LongueurMaxCode = 40, LongueurMaxCommentaire = 2000;

    public static readonly IReadOnlyList<string> EtapesATraiter =
        [EtapesOuverture.ValidationManager, EtapesOuverture.RevueRessources, EtapesOuverture.SaisieComptabilite];

    /// <summary>Vrai tant que la demande attend une étape (ni terminée ni refusée).</summary>
    public static bool EnCours(string etape) => EtapesATraiter.Contains(etape);

    /// <summary>Fonctionnalité qui donne le droit d'agir à l'étape, ou null si l'étape n'attend personne.</summary>
    public static string? Fonctionnalite(string etape) => etape switch
    {
        EtapesOuverture.ValidationManager => Droits.ComOuvertureValidation,
        EtapesOuverture.RevueRessources => Droits.ComOuvertureRevue,
        EtapesOuverture.SaisieComptabilite => Droits.ComOuvertureSaisie,
        _ => null,
    };

    /// <summary>Étape suivante d'une étape de validation ; la saisie du code termine la demande.</summary>
    public static string? Suivante(string etape) => etape switch
    {
        EtapesOuverture.ValidationManager => EtapesOuverture.RevueRessources,
        EtapesOuverture.RevueRessources => EtapesOuverture.SaisieComptabilite,
        EtapesOuverture.SaisieComptabilite => EtapesOuverture.Terminee,
        _ => null,
    };

    public static string Libelle(string etape) => etape switch
    {
        EtapesOuverture.ValidationManager => "Validation du manager commercial",
        EtapesOuverture.RevueRessources => "Revue de la direction des ressources",
        EtapesOuverture.SaisieComptabilite => "Saisie du code client par la comptabilité",
        EtapesOuverture.Terminee => "Compte ouvert",
        EtapesOuverture.Refusee => "Refusée",
        _ => etape,
    };

    /// <summary>Code client saisi : espaces de bord retirés, majuscules. Null si vide ou trop long (voir <see cref="ErreurCode"/>).</summary>
    public static string? NormaliserCode(string? code)
    {
        var c = (code ?? "").Trim().ToUpperInvariant();
        return c.Length == 0 || c.Length > LongueurMaxCode ? null : c;
    }

    public static string? ErreurCode(string? code) =>
        string.IsNullOrWhiteSpace(code) ? "Saisissez le code client attribué."
        : code.Trim().Length > LongueurMaxCode ? $"Le code client compte {LongueurMaxCode} caractères au plus." : null;

    /// <summary>
    /// Une demande peut être faite si le compte n'est pas déjà ouvert chez la société et si aucune demande n'est en cours
    /// (une demande refusée se refait). <paramref name="societe"/> : libellé de la société, pour le message.
    /// </summary>
    public static string? ErreurDemande(OuvertureCompte? existante, bool compteOuvert, string societe)
    {
        if (compteOuvert || existante?.Etape == EtapesOuverture.Terminee) return $"Le compte est déjà ouvert chez {societe}.";
        if (existante is not null && EnCours(existante.Etape)) return $"Une demande d'ouverture de compte est déjà en cours chez {societe}.";
        return null;
    }

    /// <summary>Démarre ou redémarre la demande (après un refus) à la validation du manager, traces des étapes précédentes effacées.</summary>
    public static void Demarrer(OuvertureCompte o, Guid par, string nom, string? commentaire, DateTime maintenant)
    {
        o.Etape = EtapesOuverture.ValidationManager;
        o.DemandeParId = par;
        o.DemandeParNom = nom;
        o.DemandeLe = maintenant;
        o.Commentaire = string.IsNullOrWhiteSpace(commentaire) ? null : commentaire.Trim();
        o.ValidationParId = o.RevueParId = o.SaisieParId = null;
        o.ValidationParNom = o.RevueParNom = o.SaisieParNom = null;
        o.ValidationLe = o.RevueLe = o.SaisieLe = null;
        o.UpdatedAt = maintenant;
    }

    /// <summary>Validation du manager, puis revue de la direction des ressources : la demande passe à l'étape suivante.</summary>
    public static string? Valider(OuvertureCompte o, Guid par, DateTime maintenant)
    {
        switch (o.Etape)
        {
            case EtapesOuverture.ValidationManager: o.ValidationParId = par; o.ValidationLe = maintenant; break;
            case EtapesOuverture.RevueRessources: o.RevueParId = par; o.RevueLe = maintenant; break;
            default: return "Cette demande n'attend pas de validation.";
        }
        o.Etape = Suivante(o.Etape)!;
        o.UpdatedAt = maintenant;
        return null;
    }

    /// <summary>Saisie du code client : termine la demande. Le code est contrôlé (vide, longueur) ; son unicité par société est contrôlée par l'appelant.</summary>
    public static string? Terminer(OuvertureCompte o, Guid par, string? code, DateTime maintenant, out string codeNormalise)
    {
        codeNormalise = "";
        if (o.Etape != EtapesOuverture.SaisieComptabilite) return "Cette demande n'attend pas le code client.";
        if (ErreurCode(code) is { } erreur) return erreur;
        codeNormalise = NormaliserCode(code)!;
        o.SaisieParId = par;
        o.SaisieLe = maintenant;
        o.Etape = EtapesOuverture.Terminee;
        o.UpdatedAt = maintenant;
        return null;
    }

    /// <summary>Refus à l'étape en cours : motif obligatoire, gardé dans le commentaire de la demande.</summary>
    public static string? Refuser(OuvertureCompte o, Guid par, string? motif, DateTime maintenant)
    {
        if (!EnCours(o.Etape)) return "Cette demande n'attend aucune étape.";
        var m = (motif ?? "").Trim();
        if (m.Length == 0) return "Indiquez le motif du refus.";
        if (m.Length > LongueurMaxCommentaire) return $"Le motif compte {LongueurMaxCommentaire} caractères au plus.";
        switch (o.Etape)
        {
            case EtapesOuverture.ValidationManager: o.ValidationParId = par; o.ValidationLe = maintenant; break;
            case EtapesOuverture.RevueRessources: o.RevueParId = par; o.RevueLe = maintenant; break;
            default: o.SaisieParId = par; o.SaisieLe = maintenant; break;
        }
        o.Etape = EtapesOuverture.Refusee;
        o.Commentaire = m;
        o.UpdatedAt = maintenant;
        return null;
    }
}

/// <summary>Décisions possibles sur une demande de plafond.</summary>
public static class DecisionsPlafond
{
    /// <summary>Avis du directeur commercial.</summary>
    public const string Favorable = "favorable", Defavorable = "defavorable", Refuser = "refuser";
    /// <summary>Décision de la direction générale.</summary>
    public const string Accorder = "accorder";
}

/// <summary>
/// Circuit d'une demande de plafond de crédit chez une société (décisions D5 et D13) : avis du directeur commercial (favorable, défavorable
/// ou refus direct), puis décision de la direction générale, qui met à jour le plafond de la société. Une demande du directeur commercial porte
/// son avis d'office. Le plafond ne bloque rien (D5) : il donne une alerte (lot 10). Une demande à la fois par fiche et par société.
/// </summary>
public static class CircuitPlafond
{
    public const decimal MontantMax = 999_999_999_999m;
    public const int LongueurMaxModalite = 200, LongueurMaxDetail = 500, LongueurMaxMotif = 1000, LongueurMaxAvis = 2000;

    public static readonly IReadOnlyList<string> ToutesGaranties =
        [Garanties.CautionBancaire, Garanties.Hypotheque, Garanties.CautionEtHypotheque, Garanties.Coface, Garanties.NantissementFonds, Garanties.Aucune];

    public static string LibelleGarantie(string code) => code switch
    {
        Garanties.CautionBancaire => "Caution bancaire",
        Garanties.Hypotheque => "Hypothèque",
        Garanties.CautionEtHypotheque => "Caution et hypothèque",
        Garanties.Coface => "Assurance crédit (Coface)",
        Garanties.NantissementFonds => "Nantissement du fonds de commerce",
        _ => "Aucune garantie",
    };

    public static bool EnCours(string statut) => statut is StatutsPlafond.AttenteDirecteurCommercial or StatutsPlafond.AttenteDirection;

    /// <summary>Montant saisi : strictement positif, deux décimales au plus, plafonné pour tenir dans la base.</summary>
    public static string? ErreurMontant(decimal? montant) =>
        montant is not { } m || m <= 0 ? "Indiquez un montant positif."
        : m > MontantMax ? "Ce montant est trop élevé."
        : Math.Round(m, 2) != m ? "Le montant compte deux décimales au plus." : null;

    /// <summary>Une demande à la fois par fiche et par société.</summary>
    public static string? ErreurDemande(bool demandeEnCours, string societe) =>
        demandeEnCours ? $"Une demande de plafond est déjà en cours chez {societe}." : null;

    /// <summary>
    /// Dépôt de la demande. <paramref name="avisDOffice"/> : le demandeur a lui-même le droit d'avis (directeur commercial), la demande part
    /// directement à la décision avec un avis favorable.
    /// </summary>
    public static void Demarrer(DemandePlafond d, bool avisDOffice, Guid par, DateTime maintenant)
    {
        d.DemandeurId = par;
        if (!avisDOffice)
        {
            d.Statut = StatutsPlafond.AttenteDirecteurCommercial;
            return;
        }
        d.Statut = StatutsPlafond.AttenteDirection;
        d.AvisDCFavorable = true;
        d.AvisDC = "Demande présentée par le directeur commercial.";
        d.AvisDCParId = par;
        d.AvisDCLe = maintenant;
    }

    /// <summary>
    /// Avis du directeur commercial. Favorable ou défavorable : la demande part à la direction générale avec cet avis. Refus direct : elle
    /// est refusée sans passer à la direction.
    /// </summary>
    public static string? DonnerAvis(DemandePlafond d, Guid par, string? decision, string? avis, DateTime maintenant)
    {
        if (d.Statut != StatutsPlafond.AttenteDirecteurCommercial) return "Cette demande n'attend plus l'avis du directeur commercial.";
        if (decision is not (DecisionsPlafond.Favorable or DecisionsPlafond.Defavorable or DecisionsPlafond.Refuser)) return "Choisissez favorable, défavorable ou refus.";
        var texte = (avis ?? "").Trim();
        if (texte.Length == 0) return "Rédigez votre avis.";
        if (texte.Length > LongueurMaxAvis) return $"L'avis compte {LongueurMaxAvis} caractères au plus.";
        d.AvisDC = texte;
        d.AvisDCFavorable = decision == DecisionsPlafond.Favorable;
        d.AvisDCParId = par;
        d.AvisDCLe = maintenant;
        if (decision == DecisionsPlafond.Refuser)
        {
            d.Statut = StatutsPlafond.Refusee;
            d.DecisionParId = par;
            d.DecisionLe = maintenant;
        }
        else d.Statut = StatutsPlafond.AttenteDirection;
        d.UpdatedAt = maintenant;
        return null;
    }

    /// <summary>
    /// Décision de la direction générale : accorder (montant accordé obligatoire, qui devient le plafond de la société) ou refuser
    /// (conditions ou motif facultatifs).
    /// </summary>
    public static string? Decider(DemandePlafond d, Guid par, string? decision, decimal? montantAccorde, string? modalite, string? conditions, DateTime maintenant)
    {
        if (d.Statut != StatutsPlafond.AttenteDirection) return "Cette demande n'attend plus de décision.";
        if (decision is not (DecisionsPlafond.Accorder or DecisionsPlafond.Refuser)) return "Choisissez d'accorder ou de refuser le plafond.";
        var cond = string.IsNullOrWhiteSpace(conditions) ? null : conditions.Trim();
        if ((cond?.Length ?? 0) > LongueurMaxAvis) return $"Les conditions comptent {LongueurMaxAvis} caractères au plus.";
        if (decision == DecisionsPlafond.Accorder)
        {
            if (ErreurMontant(montantAccorde) is { } erreur) return erreur;
            var mod = string.IsNullOrWhiteSpace(modalite) ? null : modalite.Trim();
            if ((mod?.Length ?? 0) > LongueurMaxModalite) return $"La modalité compte {LongueurMaxModalite} caractères au plus.";
            d.MontantAccorde = montantAccorde;
            d.ModaliteAccordee = mod;
            d.Statut = StatutsPlafond.Accordee;
        }
        else d.Statut = StatutsPlafond.Refusee;
        d.Conditions = cond;
        d.DecisionParId = par;
        d.DecisionLe = maintenant;
        d.UpdatedAt = maintenant;
        return null;
    }
}
