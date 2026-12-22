using Progix.SharedKernel;
namespace Progix.Modules.Commercial.Domain;

/// <summary>
/// Circuit d'une réclamation en quatre étapes, sans accès aux données : traitement par le responsable désigné, vérification puis analyse par la
/// Qualité, clôture. Chaque transition contrôle les champs obligatoires et renvoie un message en français prêt à afficher, ou null quand elle
/// est appliquée. Les droits (qui peut agir) se contrôlent dans les points d'accès.
/// </summary>
public static class CircuitReclamation
{
    // Valeurs de départ des délais, reprises d'Accroch' ; « plus de 48 h » vaut 5 jours (décision D11). Réglables dans les paramètres.
    public const int HeuresH24 = 24, HeuresH48 = 48, HeuresPlus48h = 120, JoursVerificationParDefaut = 7;

    public static readonly IReadOnlyList<string> Delais = [DelaisReclamation.H24, DelaisReclamation.H48, DelaisReclamation.Plus48h];
    public static readonly IReadOnlyList<string> Supports = [SupportsReclamation.Mail, SupportsReclamation.Fax, SupportsReclamation.Verbal, SupportsReclamation.Telephone, SupportsReclamation.Ecrit];
    public static readonly IReadOnlyList<string> Origines = [OriginesReclamation.Decideur, OriginesReclamation.ResponsableChantier, OriginesReclamation.TechnicienSuivi, OriginesReclamation.TechnicoCommercial];
    public static readonly IReadOnlyList<string> TypesDeTraitement = [TypesTraitement.Corriger, TypesTraitement.Indemniser, TypesTraitement.Remplacer, TypesTraitement.Autre];
    public static readonly IReadOnlyList<string> Resultats = [ResultatsVerification.Efficace, ResultatsVerification.NonEfficace, ResultatsVerification.NonEffectue];
    /// <summary>Pièces auxquelles une réclamation peut se rapporter.</summary>
    public static readonly IReadOnlyList<string> TypesPiece = ["bl", "facture"];

    /// <summary>Durée d'un délai en heures, lue dans les paramètres (clés <see cref="ClesParametre"/>) ; valeur de départ si le paramètre manque ou est invalide.</summary>
    public static int Heures(string delai, IReadOnlyDictionary<string, string>? parametres)
    {
        var (cle, parDefaut) = delai switch
        {
            DelaisReclamation.H24 => (ClesParametre.HeuresH24, HeuresH24),
            DelaisReclamation.Plus48h => (ClesParametre.HeuresPlus48h, HeuresPlus48h),
            _ => (ClesParametre.HeuresH48, HeuresH48),
        };
        return parametres is not null && parametres.TryGetValue(cle, out var v) && int.TryParse(v, out var h) && h > 0 ? h : parDefaut;
    }

    /// <summary>Nombre de jours avant la vérification prévue par défaut (paramètre « jours_verification »).</summary>
    public static int JoursVerification(IReadOnlyDictionary<string, string>? parametres) =>
        parametres is not null && parametres.TryGetValue(ClesParametre.JoursVerification, out var v) && int.TryParse(v, out var j) && j > 0 ? j : JoursVerificationParDefaut;

    /// <summary>Échéance de traitement : le départ (enregistrement, renvoi en traitement ou réaffectation) plus le délai.</summary>
    public static DateTime Echeance(DateTime depart, string delai, IReadOnlyDictionary<string, string>? parametres) =>
        depart.AddHours(Heures(delai, parametres));

    /// <summary>Vrai si le traitement est en cours et son échéance dépassée.</summary>
    public static bool HorsDelai(Reclamation r, DateTime maintenant) =>
        r.Etape == EtapesReclamation.Traitement && r.Echeance is { } e && e < maintenant;

    /// <summary>Vrai si la réclamation doit être escaladée : hors délai et pas encore escaladée pour cette échéance.</summary>
    public static bool DoitEtreEscaladee(Reclamation r, DateTime maintenant) => HorsDelai(r, maintenant) && r.EscaladeLe is null;

    /// <summary>Contrôle de la nature : au moins un service, un produit ou un texte libre.</summary>
    public static string? ErreurNature(IReadOnlyCollection<string> produits, IReadOnlyCollection<string> services, string? autre) =>
        produits.Count == 0 && services.Count == 0 && string.IsNullOrWhiteSpace(autre) ? "Indiquez la nature de la réclamation." : null;

    /// <summary>Mise en route à l'enregistrement : étape de traitement, échéance calculée, responsable désigné.</summary>
    public static void Demarrer(Reclamation r, string serviceCode, Guid responsableId, string responsableNom, string delai, DateTime maintenant,
        IReadOnlyDictionary<string, string>? parametres)
    {
        r.Etape = EtapesReclamation.Traitement;
        r.ServiceCode = serviceCode;
        r.ResponsableId = responsableId;
        r.ResponsableNom = responsableNom;
        r.Delai = delai;
        r.Echeance = Echeance(maintenant, delai, parametres);
        r.EscaladeLe = null;
    }

    /// <summary>Le responsable vise le traitement : la réclamation passe à la vérification de la Qualité.</summary>
    public static string? Traiter(Reclamation r, Guid par, string? type, string? typeAutre, string? action, DateOnly? verificationPrevue, DateTime maintenant,
        IReadOnlyDictionary<string, string>? parametres)
    {
        if (r.Etape != EtapesReclamation.Traitement) return "Cette réclamation n'est plus à l'étape de traitement.";
        if (type is null || !TypesDeTraitement.Contains(type)) return "Choisissez le type de traitement.";
        if (type == TypesTraitement.Autre && string.IsNullOrWhiteSpace(typeAutre)) return "Précisez le traitement.";
        if ((action ?? "").Trim().Length < 5) return "Décrivez l'action menée.";
        r.TypeTraitement = type;
        r.TypeTraitementAutre = type == TypesTraitement.Autre ? typeAutre!.Trim() : null;
        r.ActionMenee = action!.Trim();
        r.VerificationPrevueLe = verificationPrevue ?? HeureMaroc.Jour(maintenant).AddDays(JoursVerification(parametres));
        r.Etape = EtapesReclamation.Verification;
        r.TraitementViseLe = maintenant;
        r.TraitementViseParId = par;
        return null;
    }

    /// <summary>
    /// La Qualité vérifie le traitement. Efficace : passage à l'analyse. Non efficace ou non effectué : commentaire obligatoire, retour en traitement
    /// avec une nouvelle échéance (même délai), escalade remise à zéro et relance comptée.
    /// </summary>
    public static string? Verifier(Reclamation r, Guid par, string? resultat, string? commentaire, DateTime maintenant, IReadOnlyDictionary<string, string>? parametres)
    {
        if (r.Etape != EtapesReclamation.Verification) return "Cette réclamation n'est pas à l'étape de vérification.";
        if (resultat is null || !Resultats.Contains(resultat)) return "Indiquez le résultat de la vérification.";
        var com = string.IsNullOrWhiteSpace(commentaire) ? null : commentaire.Trim();
        if (resultat != ResultatsVerification.Efficace && com is null) return "Expliquez pourquoi le traitement n'est pas satisfaisant.";
        r.VerificationResultat = resultat;
        r.VerificationCommentaire = com;
        r.VerificationViseeLe = maintenant;
        r.VerificationViseeParId = par;
        if (resultat == ResultatsVerification.Efficace)
        {
            r.Etape = EtapesReclamation.Analyse;
            return null;
        }
        r.Etape = EtapesReclamation.Traitement;
        r.Echeance = Echeance(maintenant, r.Delai, parametres);
        r.EscaladeLe = null;
        r.NombreRelances++;
        return null;
    }

    /// <summary>La Qualité analyse puis clôture. Une action corrective exige le numéro de la fiche progrès.</summary>
    public static string? Analyser(Reclamation r, Guid par, string? commentaire, bool? actionCorrective, string? ficheProgres, DateTime maintenant)
    {
        if (r.Etape != EtapesReclamation.Analyse) return "Cette réclamation n'est pas à l'étape d'analyse.";
        if (string.IsNullOrWhiteSpace(commentaire)) return "Rédigez l'analyse.";
        if (actionCorrective is null) return "Indiquez si une action corrective est nécessaire.";
        var fiche = string.IsNullOrWhiteSpace(ficheProgres) ? null : ficheProgres.Trim();
        if (actionCorrective == true && fiche is null) return "Indiquez le numéro de la fiche progrès.";
        r.AnalyseCommentaire = commentaire.Trim();
        r.ActionCorrective = actionCorrective;
        r.FicheProgresNumero = actionCorrective == true ? fiche : null;
        r.AnalyseLe = maintenant;
        r.AnalyseParId = par;
        r.Etape = EtapesReclamation.Cloturee;
        r.ClotureeLe = maintenant;
        return null;
    }

    /// <summary>Réaffectation par le directeur commercial, tant que la réclamation est en traitement : nouvelle échéance, escalade remise à zéro.</summary>
    public static string? Reaffecter(Reclamation r, string serviceCode, Guid responsableId, string responsableNom, string? delai, DateTime maintenant,
        IReadOnlyDictionary<string, string>? parametres)
    {
        if (r.Etape != EtapesReclamation.Traitement) return "Seule une réclamation en traitement peut être réaffectée.";
        var d = delai ?? r.Delai;
        if (!Delais.Contains(d)) return "Délai inconnu.";
        r.ServiceCode = serviceCode;
        r.ResponsableId = responsableId;
        r.ResponsableNom = responsableNom;
        r.Delai = d;
        r.Echeance = Echeance(maintenant, d, parametres);
        r.EscaladeLe = null;
        return null;
    }
}
