namespace Progix.Modules.Commercial.Domain;

// Constantes du domaine commercial. Codes stables, en base : ne pas les renommer sans migration de données.

/// <summary>Statut commercial d'une fiche : prospect tant que l'ouverture de compte n'est pas terminée et qu'aucune facture n'existe (décision D3).</summary>
public static class StatutsTiers
{
    public const string Prospect = "prospect", Client = "client";
}

public static class StatutsProspect
{
    public const string Nouveau = "nouveau", AQualifier = "a_qualifier", Qualifie = "qualifie", Abandonne = "abandonne";
    public static readonly IReadOnlyList<string> Tous = [Nouveau, AQualifier, Qualifie, Abandonne];
}

/// <summary>Pipeline d'une affaire, dans l'ordre ; « ratée » est à part.</summary>
public static class StatutsAffaire
{
    public const string Contact = "contact", EnEtude = "en_etude", DevisRemis = "devis_remis", Negociation = "negociation",
        Accrochee = "accrochee", Concretisee = "concretisee", Ratee = "ratee";
    public static readonly IReadOnlyList<string> Pipeline = [Contact, EnEtude, DevisRemis, Negociation, Accrochee, Concretisee];
    public static readonly IReadOnlyList<string> Ouverts = [Contact, EnEtude, DevisRemis, Negociation];
    public static readonly IReadOnlyList<string> Gagnes = [Accrochee, Concretisee];
}

/// <summary>Types de comptes rendus (activités) ; « changement de statut » est écrit par l'application.</summary>
public static class TypesActivite
{
    public const string Appel = "appel", VisiteChantier = "visite_chantier", RendezVous = "rendez_vous", Email = "email", Devis = "devis",
        Relance = "relance", Note = "note", ChangementStatut = "changement_statut";
}

/// <summary>Étapes d'une réclamation (identification puis traitement, vérification, analyse, clôture).</summary>
public static class EtapesReclamation
{
    public const string Identification = "identification", Traitement = "traitement", Verification = "verification", Analyse = "analyse", Cloturee = "cloturee";
}

/// <summary>Délais de traitement d'une réclamation ; leur durée en heures se règle dans les paramètres (décision D11 : plus de 48 h = 5 jours).</summary>
public static class DelaisReclamation
{
    public const string H24 = "h24", H48 = "h48", Plus48h = "plus_48h";
}

public static class SupportsReclamation
{
    public const string Mail = "mail", Fax = "fax", Verbal = "verbal", Telephone = "telephone", Ecrit = "ecrit";
}

public static class OriginesReclamation
{
    public const string Decideur = "decideur", ResponsableChantier = "rc", TechnicienSuivi = "ts", TechnicoCommercial = "tc";
}

public static class TypesTraitement
{
    public const string Corriger = "corriger", Indemniser = "indemniser", Remplacer = "remplacer", Autre = "autre";
}

public static class ResultatsVerification
{
    public const string Efficace = "efficace", NonEfficace = "non_efficace", NonEffectue = "non_effectue";
}

/// <summary>Ouverture de compte : manager commercial, puis direction des ressources, puis comptabilité client (par société, décision D13).</summary>
public static class EtapesOuverture
{
    public const string ValidationManager = "validation_manager", RevueRessources = "revue_ressources", SaisieComptabilite = "saisie_comptabilite",
        Terminee = "terminee", Refusee = "refusee";
}

/// <summary>Demande de plafond : avis du directeur commercial, puis décision de la direction générale.</summary>
public static class StatutsPlafond
{
    public const string AttenteDirecteurCommercial = "attente_dc", AttenteDirection = "attente_direction", Accordee = "accordee", Refusee = "refusee";
}

public static class Garanties
{
    public const string CautionBancaire = "caution_bancaire", Hypotheque = "hypotheque", CautionEtHypotheque = "caution_et_hypotheque", Coface = "coface",
        NantissementFonds = "nantissement_fonds", Aucune = "aucune";
}

/// <summary>Listes paramétrables (table <c>listes</c>).</summary>
public static class TypesListe
{
    public const string Source = "source", Segment = "segment", Produit = "produit", MotifPerte = "motif_perte", NatureService = "nature_service";
}

/// <summary>Genres d'avis de la cloche (même vocabulaire que les avis d'étapes, plus « alerte »).</summary>
public static class GenresAvis
{
    public const string AValider = "a_valider", Affecte = "affecte", Alerte = "alerte";
}

/// <summary>Clés des paramètres commerciaux (table <c>parametres</c>).</summary>
public static class ClesParametre
{
    public const string HeuresH24 = "heures_h24", HeuresH48 = "heures_h48", HeuresPlus48h = "heures_plus_48h", JoursVerification = "jours_verification",
        JoursActions = "jours_actions", MoisAvis = "mois_conservation_avis",
        /// <summary>Seuil d'alerte de réponse aux demandes de devis, en jours (réglé par le chef de projet, 3 par défaut).</summary>
        JoursReponseDemandeDevis = "jours_reponse_demande_devis";
}

/// <summary>Types de numéros du module : affaires AFF-00001-2026, réclamations RCL-00001-2026 (REC est pris par les reçus de paiement), demandes de devis DDV-00001-2026.</summary>
public static class TypesNumero
{
    public const string Affaire = "AFF", Reclamation = "RCL", DemandeDevis = "DDV";
}
