using Progix.SharedKernel;

namespace Progix.Tests.Noyau;

/// <summary>
/// Listes de rôles codées avant les fonctions dynamiques (2026-12-11), figées ici : les tests vérifient que chaque fonction
/// d'origine garde exactement ces accès une fois les contrôles passés aux fonctionnalités.
/// </summary>
internal static class AnciennesRegles
{
    private const string DIR = Roles.Directeur, CP = Roles.ChefProjet, RA = Roles.ResponsableAdministratif, ADM = Roles.Administrateur,
        COM = Roles.AgentCommercial, IC = Roles.IngenieurChef, ING = Roles.Ingenieur, DC = Roles.DessinateurChef, DES = Roles.Dessinateur,
        RL = Roles.ResponsableLogistique, RC = Roles.ResponsableChantier, CC = Roles.ChefChantier, CR = Roles.ChefRegion, GS = Roles.GestionnaireStock;

    public static readonly string[] Direction = [DIR, CP];
    public static readonly string[] Commercial = [DIR, CP, RA, ADM];
    public static readonly string[] VoitMontants = [DIR, CP, RA, ADM, IC, ING];
    public static readonly string[] LogistiqueModule = [DIR, CP, RL, GS];

    // Devis
    public static readonly string[] DevisRelecture = [DIR, CP];
    public static readonly string[] DevisValidation = [DIR, CP, RA];
    public static readonly string[] DevisRejet = [DIR, CP, RA];
    /// <summary>Écriture des devis : tous ceux qui voient les montants, sauf l'administrateur.</summary>
    public static readonly string[] DevisEcriture = [DIR, CP, RA, IC, ING];

    // Projets
    public static readonly string[] SuppressionProjet = [DIR, CP, IC, ING];
    public static readonly string[] ChangementEntite = [DIR, CP, RA, IC, ING];
    public static readonly string[] Adapt = [DIR, CP, RA, IC, ING];

    // Documents et finances
    public static readonly string[] Annulation = [DIR, CP, RA];
    public static readonly string[] Attestation = [DIR, CP, RA];
    public static readonly string[] Courriers = [DIR, CP, RA, ADM, IC, ING];
    public static readonly string[] SaisieDepenses = [ADM, RA, CC, CR, RC, CP, DIR];
    public static readonly string[] Conformite = [DIR, CP, RA];

    // Technique
    public static readonly string[] EtudesVue = [DIR, CP, IC, ING];
    public static readonly string[] EtudesAffectation = [DIR, CP, IC];
    public static readonly string[] Ingenieurs = [ING, IC];
    public static readonly string[] ExecutionVue = [DIR, CP, DC, DES];
    public static readonly string[] ExecutionAffectation = [DIR, CP, DC];
    public static readonly string[] Dessinateurs = [DES, DC];
    public static readonly string[] Plans = [DES, DC, DIR, CP];

    // Chantier
    public static readonly string[] ChantierVue = [DIR, CP, RC, CC, CR];
    public static readonly string[] ChantierAffectation = [DIR, CP, RC];
    public static readonly string[] ChantierLimites = [CC, CR];
    public static readonly string[] AutoControle = [CC, CR, RC, DIR, CP];
    public static readonly string[] ValidationTechnique = [DIR, CP];
    public static readonly string[] ValidationAdministrative = [DIR, RA];
    public static readonly string[] ValidationChantier = [DIR, RC];
    public static readonly string[] Affectes = [ING, DES, CC, CR];

    /// <summary>Fonctions qui réalisaient chaque étape (1 à 11), en plus du directeur et du chef de projet.</summary>
    public static readonly string[][] Etapes =
    [
        [DC, DES], [IC, ING, RA, ADM], [RC, CC, CR], [RL], [RC, CC, CR], [RC, CC, CR], [RC, CC, CR],
        [RC, CC, CR, IC, ING], [RC, CC, CR], [RC, CC, CR], [RC, CC, CR, RA],
    ];

    // Logistique
    public static readonly string[] CommandeSaisie = [DIR, CP, RL];
    public static readonly string[] CommandePreparation = [GS, RL, CP, DIR];
    public static readonly string[] CommandeReception = [GS, RL, CC, CR, RC, CP, DIR];
    public static readonly string[] CommandeAnnulation = [RL, RC, CP, DIR];

    // Administration
    public static readonly string[] Personnel = [ADM, DIR, CP];
    public static readonly string[] FichiersSuppression = [DIR, CP];
}
