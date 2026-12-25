using System.Security.Claims;

namespace Progix.SharedKernel;

/// <summary>
/// Fonctions dynamiques : une fonction est une liste de droits sur des fonctionnalités détaillées, sans fonction de référence.
/// Chaque fonctionnalité reçoit un niveau (aucun, consultation, ajout et modification, ajout modification et suppression),
/// ou, pour une action ponctuelle (valider, signer, annuler, affecter...), une simple autorisation.
/// Les qualités disent dans quelles listes de personnes la fonction apparaît ; le périmètre limite à ses affectations.
/// </summary>
public static class Droits
{
    /// <summary>
    /// Version du catalogue : une fonction reprise avec une version antérieure est reprise de nouveau au démarrage,
    /// tant que l'écran des fonctions n'existe pas (aucun réglage fait à la main ne peut être perdu).
    /// 2 : catalogue ajusté à l'accès réellement en vigueur lors du remplacement des contrôles par rôle.
    /// 3 : ventes directes, achats et stock (négoce), et leurs deux fonctions d'origine.
    /// 4 : production de l'usine (lot 3 BECOMAR), et ses trois fonctions d'origine.
    /// 5 : essais du laboratoire sur les lots et leurs types.
    /// 6 : activités hors post-tension et leurs étapes (lot 4 BECOMAR).
    /// 7 : fonction Technicien (services, lot 5 BECOMAR).
    /// 8 : page Interventions ouverte au responsable des chantiers (décidé le 2026-12-13).
    /// 9 : activité commerciale (intégration d'Accroch', décidée le 2026-12-13) et ses cinq fonctions d'origine ;
    ///     l'agent commercial est remplacé par le technico-commercial (décision D6).
    /// 10 : demandes de devis (décidées le 2026-12-14) : création par le commercial, décision du chef de projet.
    /// 11 : forcer une étape sans ses préalables (décidé le 2026-12-17) : chef de projet et responsable administratif (le directeur a l'accès complet).
    /// 12 : Synthèse (décidée le 2026-12-17) : états de consultation et d'impression, pour le chef de projet et le responsable administratif.
    /// 13 : remarques par dalle et par niveau (décidées le 2026-12-22) : ajout par le chef de projet et l'ingénieur en chef.
    /// 15 : lecture des messages supprimés (décidée le 2026-12-22) : chef de projet.
    /// 16 : avis de la cloche pour les messages de tous les projets (décidé le 2026-12-22) : chef de projet.
    /// 17 : planning des demandes (décidé le 2026-12-23) : le voir et y écrire, et affecter les ingénieurs avec la date limite ;
    ///      avis de la cloche pour les informations reçues de tous les clients (lien de saisie).
    /// 18 : retours du 2026-12-24 : ingénieurs et date limite du planning par l'ingénieur en chef, fichiers d'une dalle validés dans la pré-exécution,
    ///      plans d'exécution validés avant le bureau de contrôle.
    /// 19 : réception du coffrage (étape 3) par le responsable logistique (décidée le 2026-12-25).
    /// </summary>
    public const int VersionCatalogue = 19;

    public const int Aucun = 0;
    public const int Consultation = 1;
    public const int Modification = 2;
    public const int Suppression = 3;
    /// <summary>Niveau d'une action autorisée.</summary>
    public const int Autorise = 1;

    // Revendications ajoutées à la validation du jeton, d'après la fonction de la personne.
    public const string ClaimDroit = "droit";
    public const string ClaimQualite = "qualite";
    public const string ClaimPerimetre = "perimetre_affectations";
    public const string ClaimAccesComplet = "acces_complet";
    /// <summary>Société de la personne, quand elle ne travaille que pour une (décidé le 2026-12-12).</summary>
    public const string ClaimEntite = "entite";

    public const string GroupeProjets = "Projets";
    public const string GroupeCommercial = "Commercial";
    public const string GroupeFinances = "Contrats, courriers et finances";
    public const string GroupeTechnique = "Technique";
    public const string GroupeChantier = "Chantier";
    public const string GroupeLogistique = "Logistique";
    public const string GroupeAdministration = "Administration";
    public const string GroupeNegoce = "Ventes directes, achats et stock";
    public const string GroupeProduction = "Production de l'usine";
    public const string GroupeActiviteCommerciale = "Activité commerciale";
    public const string GroupeSynthese = "Synthèse et états";

    /// <param name="Action">Action ponctuelle : autorisée ou non, sans niveaux.</param>
    /// <param name="Maximum">Niveau le plus haut qui a un sens (consultation seule, jusqu'à la modification, ou jusqu'à la suppression).</param>
    /// <param name="ModuleHerite">Module des anciennes habilitations dont la fonctionnalité dépendait : sert à reprendre les fonctions déjà créées.</param>
    /// <param name="Origine">Niveau de chaque fonction d'origine, pour la migration (le directeur a l'accès complet).</param>
    public sealed record Fonctionnalite(string Code, string Label, string Groupe, bool Action, int Maximum, string ModuleHerite, IReadOnlyDictionary<string, int> Origine)
    {
        public int NiveauOrigine(string role) => Origine.TryGetValue(role, out var n) ? n : Aucun;
    }

    public sealed record Qualite(string Code, string Label, string[] Origine);

    private static Fonctionnalite N(string code, string label, string groupe, int maximum, string module, params (int Niveau, string[] Roles)[] origine) =>
        new(code, label, groupe, false, maximum, module, Fusion(origine));

    private static Fonctionnalite A(string code, string label, string groupe, string module, params string[] roles) =>
        new(code, label, groupe, true, Autorise, module, roles.ToDictionary(r => r, _ => Autorise));

    private static Dictionary<string, int> Fusion((int Niveau, string[] Roles)[] origine)
    {
        var d = new Dictionary<string, int>();
        foreach (var (niveau, roles) in origine)
            foreach (var r in roles) d[r] = Math.Max(d.GetValueOrDefault(r), niveau);
        return d;
    }

    private static (int, string[]) C(params string[] r) => (Consultation, r);
    private static (int, string[]) M(params string[] r) => (Modification, r);
    private static (int, string[]) S(params string[] r) => (Suppression, r);

    private const string CP = Roles.ChefProjet, RA = Roles.ResponsableAdministratif, ADM = Roles.Administrateur, COM = Roles.AgentCommercial,
        IC = Roles.IngenieurChef, ING = Roles.Ingenieur, DC = Roles.DessinateurChef, DES = Roles.Dessinateur, RL = Roles.ResponsableLogistique,
        RC = Roles.ResponsableChantier, CC = Roles.ChefChantier, CR = Roles.ChefRegion, GS = Roles.GestionnaireStock,
        RACH = Roles.ResponsableAchats, RVD = Roles.ResponsableVentesDirectes,
        RPROD = Roles.ResponsableProduction, RQ = Roles.ResponsableQualite, MAG = Roles.Magasinier, TECH = Roles.Technicien,
        TCO = Roles.TechnicoCommercial, DCOM = Roles.DirecteurCommercial, MCOM = Roles.ManagerCommercial, CCLI = Roles.ComptabiliteClient, SEC = Roles.SecretariatCommercial;

    // Codes des fonctionnalités, utilisés par les contrôles.
    public const string Projets = "projets", ProjetsFiche = "projets_fiche", ProjetsSuppression = "projets_suppression", ProjetsSuppressionEngage = "projets_suppression_engage",
        ProjetsBlocage = "projets_blocage", TableauDirection = "tableau_direction", ProjetsEntite = "projets_entite", ProjetsEntiteLibre = "projets_entite_libre", Dalles = "dalles", Adapt = "adapt",
        EquipeProjet = "equipe_projet", RemarquesDalles = "remarques_dalles", MessagesSupprimes = "messages_supprimes", MessagesAvis = "messages_avis", Forfaits = "forfaits", TypesConstruction = "types_construction", Niveaux = "niveaux", Commerciaux = "commerciaux";
    public const string Montants = "montants", Clients = "clients", Devis = "devis", DevisRelecture = "devis_relecture", DevisValidation = "devis_validation",
        DevisRejet = "devis_rejet", DevisParametres = "devis_parametres", PreExecution = "pre_execution", PreExecutionValidation = "pre_execution_validation";
    public const string Contrats = "contrats", ContratsSignes = "contrats_signes", ContratsAnnulation = "contrats_annulation", Courriers = "courriers", CourriersAnnulation = "courriers_annulation",
        Attestations = "attestations", Livraisons = "livraisons", Factures = "factures", AvoirsAnnulation = "avoirs_annulation", Paiements = "paiements",
        EncaissementsAnnulation = "encaissements_annulation", Depenses = "depenses", DepensesAnnulation = "depenses_annulation", Tresorerie = "tresorerie", Entites = "entites";
    public const string Etudes = "etudes", EtudesAffectation = "etudes_affectation", ChargeIngenieurs = "charge_ingenieurs", Conformite = "conformite",
        Execution = "execution", ExecutionAffectation = "execution_affectation", BordereauBct = "bordereau_bct", PerformanceDessinateurs = "performance_dessinateurs", PerformanceIngenieurs = "performance_ingenieurs";
    public const string Chantier = "chantier", ChantierAffectation = "chantier_affectation", ValidationTechnique = "validation_technique",
        ValidationAdministrative = "validation_administrative", ValidationChantier = "validation_chantier", EtapeDeverrouillage = "etape_deverrouillage", EtapeForcage = "etape_forcage",
        ParametresTension = "parametres_tension", AutoControle = "auto_controle";
    public const string Logistique = "logistique", CommandeSaisie = "commande_saisie", CommandePreparation = "commande_preparation",
        CommandeReception = "commande_reception", CommandeAnnulation = "commande_annulation";
    public const string Activites = "activites";
    public const string Interventions = "interventions";
    public const string Utilisateurs = "utilisateurs", Fonctions = "fonctions", Personnel = "personnel", Parametrage = "parametrage",
        FichiersSuppression = "fichiers_suppression", CourrielsDirection = "courriels_direction";
    public const string NegoceArticles = "negoce_articles", NegocePrixAchat = "negoce_prix_achat", NegoceGroupes = "negoce_groupes",
        NegoceDevis = "negoce_devis", NegoceLivraisons = "negoce_livraisons", NegoceFactures = "negoce_factures", NegoceAnnulationVentes = "negoce_annulation_ventes",
        NegoceFournisseurs = "negoce_fournisseurs", NegoceAchats = "negoce_achats", NegoceReceptions = "negoce_receptions",
        NegocePaiementsFournisseurs = "negoce_paiements_fournisseurs", NegoceAnnulationAchats = "negoce_annulation_achats", NegoceStock = "negoce_stock";
    public const string ProductionDeclarations = "production_declarations", ProductionAnnulation = "production_annulation", ProductionLignes = "production_lignes",
        ProductionEssais = "production_essais", ProductionTypesEssais = "production_types_essais";
    // Activité commerciale (version 9) : préfixe « com_ ».
    public const string ComTableau = "com_tableau", ComProspects = "com_prospects", ComImportProspects = "com_import_prospects", ComExportProspects = "com_export_prospects",
        ComTiers = "com_tiers", ComCoordonnees = "com_coordonnees", ComPortefeuille = "com_portefeuille", ComAffaires = "com_affaires", ComCarnet = "com_carnet",
        ComObjectifs = "com_objectifs", ComCa = "com_ca", ComRecouvrement = "com_recouvrement", ComImpayesSuivi = "com_impayes_suivi",
        ComReclamations = "com_reclamations", ComReclamationsQualite = "com_reclamations_qualite", ComReclamationsReaffectation = "com_reclamations_reaffectation",
        ComOuvertureValidation = "com_ouverture_validation", ComOuvertureRevue = "com_ouverture_revue", ComOuvertureSaisie = "com_ouverture_saisie",
        ComPlafondAvis = "com_plafond_avis", ComPlafondDecision = "com_plafond_decision", ComRapport = "com_rapport", ComParametres = "com_parametres";
    /// <summary>Demandes de devis (version 10, décidées le 2026-12-14) : création et suivi côté commercial, décision côté projets.</summary>
    public const string ComDemandesDevis = "com_demandes_devis", DemandesDevisDecision = "demandes_devis_decision";
    /// <summary>Planning des demandes (version 17, décidé le 2026-12-23) : le voir et y écrire ; affecter, fixer la date limite, annuler et rétablir.</summary>
    public const string Planning = "planning", PlanningAffectation = "planning_affectation";
    /// <summary>Version 18 (2026-12-24) : la part du planning ouverte à l'ingénieur en chef, sans annuler ni rétablir.</summary>
    public const string PlanningIngenieurs = "planning_ingenieurs";
    /// <summary>Version 18 (2026-12-24) : fichiers d'une dalle prêts pour les plans d'exécution ; plans bons pour envoi au bureau de contrôle.</summary>
    public const string FichiersDallesValidation = "fichiers_dalles_validation", PlansValidation = "plans_validation";
    /// <summary>Lien de saisie (version 17) : avis pour toutes les réceptions, pas seulement celles de ses propres liens. Le reste suit le droit « Clients et partenaires ».</summary>
    public const string InformationsAvis = "informations_client_avis";
    /// <summary>Synthèse (version 12, décidée le 2026-12-17) : consultation, impression et export de tous les états de synthèse.</summary>
    public const string Synthese = "synthese";

    /// <summary>Fonctions d'origine ajoutées après la création des premières bases, avec la version du catalogue qui les apporte.</summary>
    public static readonly IReadOnlyDictionary<string, int> FonctionsAjoutees = new Dictionary<string, int>
        { [RACH] = 3, [RVD] = 3, [RPROD] = 4, [RQ] = 4, [MAG] = 4, [TECH] = 7, [TCO] = 9, [DCOM] = 9, [MCOM] = 9, [CCLI] = 9, [SEC] = 9 };

    /// <summary>
    /// Groupes de fonctionnalités apportés par une version du catalogue, complétés aussi chez les fonctions d'origine réglées à la main
    /// (réserve 6.1 de la revue du 2026-12-13) : sans ce complément, la revue des ouvertures, la vérification Qualité et le carnet
    /// resteraient muets chez une fonction déjà réglée. Seules les fonctionnalités du groupe sont ajoutées, au niveau d'origine ; le reste du réglage ne bouge pas.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, string> GroupesCompletes = new Dictionary<int, string> { [9] = GroupeActiviteCommerciale };

    /// <summary>
    /// Fonctionnalités isolées apportées par une version du catalogue, complétées comme les groupes ci-dessus chez les fonctions d'origine réglées
    /// à la main (au niveau d'origine, sans toucher au reste du réglage) : les demandes de devis en version 10.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, string[]> FonctionnalitesCompletees = new Dictionary<int, string[]> { [10] = [ComDemandesDevis, DemandesDevisDecision], [11] = [EtapeForcage], [12] = [Synthese], [13] = [RemarquesDalles], [14] = [BordereauBct], [15] = [MessagesSupprimes], [16] = [MessagesAvis], [17] = [Planning, PlanningAffectation, InformationsAvis],
        [18] = [PlanningIngenieurs, FichiersDallesValidation, PlansValidation], [19] = [Etape(3)] };

    /// <summary>
    /// Fonctions que concerne le complément d'une version quand la fonctionnalité existait déjà : l'étape 3 n'est nouvelle que pour le responsable
    /// logistique, et ne doit pas revenir à une fonction de chantier à qui elle a été retirée à la main.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, string[]> FonctionsCompletees = new Dictionary<int, string[]> { [19] = [RL] };

    /// <summary>Réalisation d'une étape du suivi de chantier (1 à 11).</summary>
    public static string Etape(int numero) => $"etape_{numero}";

    // Réalisation des étapes : reprend les fonctions de chaque étape du suivi, plus le chef de projet.
    private static readonly string[] EtapeChantier = [CP, RC, CC, CR];
    private static readonly (int Numero, string Label, string[] Roles)[] EtapesOrigine =
    [
        (1, "Plans d'exécution", [CP, DC, DES]),
        (2, "Validation BCT", [CP, IC, ING, RA, ADM]),
        (3, "Réception du coffrage", [.. EtapeChantier, RL]),
        (4, "Commande usine", [CP, RL]),
        (5, "Pose de la précontrainte", EtapeChantier),
        (6, "Réception de dalle", EtapeChantier),
        (7, "Coulage du béton", EtapeChantier),
        (8, "Rapport d'écrasement", [.. EtapeChantier, IC, ING]),
        (9, "Mise en tension", EtapeChantier),
        (10, "Injection", EtapeChantier),
        (11, "Réception finale", [.. EtapeChantier, RA]),
    ];

    /// <summary>Catalogue des fonctionnalités, dans l'ordre de l'écran des droits.</summary>
    public static readonly IReadOnlyList<Fonctionnalite> Catalogue =
    [
        // Projets : la consultation ouvre la liste et les fiches ; la modification, les éléments du projet qui n'ont pas leur propre fonctionnalité.
        N(Projets, "Projets : liste, fiches et éléments du projet", GroupeProjets, Modification, Habilitations.Projets, M(CP, RA, ADM, COM, IC, ING, DC, DES, RL, TECH)),
        N(ProjetsFiche, "Fiche du projet : création et modification", GroupeProjets, Modification, Habilitations.GestionProjets, M(CP, RA, ADM, IC, ING)),
        A(ProjetsSuppression, "Supprimer un projet non engagé", GroupeProjets, Habilitations.GestionProjets, CP, IC, ING),
        A(ProjetsSuppressionEngage, "Supprimer un projet engagé, restaurer un projet", GroupeProjets, Habilitations.GestionProjets, CP),
        A(ProjetsBlocage, "Bloquer et débloquer un projet", GroupeProjets, Habilitations.GestionProjets),
        // Version 10 : la demande de devis validée crée le projet, ses affectations d'ingénieurs et un devis brouillon (décidé le 2026-12-14).
        A(DemandesDevisDecision, "Valider ou annuler une demande de devis (projet et devis brouillon)", GroupeProjets, Habilitations.GestionProjets, CP),
        N(TableauDirection, "Tableau de bord de la direction (statuts, blocages, validations attendues)", GroupeProjets, Consultation, Habilitations.Tresorerie, C(CP, RA, ADM)),
        A(ProjetsEntite, "Changer d'entité (avant contrat signé et chantier commencé)", GroupeProjets, Habilitations.GestionProjets, CP, RA, IC, ING),
        A(ProjetsEntiteLibre, "Changer d'entité sans condition", GroupeProjets, Habilitations.GestionProjets, CP, RA),
        N(Dalles, "Dalles du projet", GroupeProjets, Suppression, Habilitations.Dalles, S(CP, RA, ADM, IC, ING)),
        A(Adapt, "Importer les fichiers ADAPT", GroupeProjets, Habilitations.Dalles, CP, RA, IC, ING),
        // Version 13 : une remarque de dalle se lit avec l'onglet de son niveau ; cette action permet d'en ajouter.
        A(MessagesAvis, "Être prévenu des messages de tous les projets", GroupeProjets, Habilitations.Projets, CP),
        A(MessagesSupprimes, "Lire le texte des messages supprimés de la messagerie", GroupeProjets, Habilitations.Projets, CP),
        A(RemarquesDalles, "Ajouter une remarque sur une dalle (devis, pré-exécution, exécution)", GroupeProjets, Habilitations.Projets, CP, IC),
        N(EquipeProjet, "Équipe et partenaires du projet", GroupeProjets, Modification, Habilitations.Projets, M(CP, RA, ADM)),
        N(Forfaits, "Prix forfaitaires (projet et grille)", GroupeProjets, Modification, Habilitations.Forfaits, M(CP, RA, IC, ING)),
        N(TypesConstruction, "Types de construction", GroupeProjets, Suppression, Habilitations.TypesConstruction, S(CP, IC, ING)),
        N(Niveaux, "Niveaux des dalles", GroupeProjets, Suppression, Habilitations.Niveaux, S(CP, IC, ING)),
        N(Commerciaux, "Commerciaux proposés", GroupeProjets, Suppression, Habilitations.Commerciaux, S(CP, ADM, IC, ING)),

        // Version 17 : dans le groupe commercial, pour qu'un commercial limité à son portefeuille puisse enregistrer ses demandes (les projets lui sont en consultation).
        N(Planning, "Planning des demandes (voir et enregistrer)", GroupeCommercial, Modification, Habilitations.Projets, M(CP, RA, ADM, COM, TCO, IC, ING)),
        A(PlanningAffectation, "Planning : voir toutes les demandes, affecter, fixer la date limite, annuler et rétablir", GroupeCommercial, Habilitations.Projets, CP),
        // Version 18 : compris dans l'action précédente, accordé seul à l'ingénieur en chef.
        A(PlanningIngenieurs, "Planning : voir toutes les demandes, affecter et fixer la date limite, sans annuler ni rétablir", GroupeCommercial, Habilitations.Projets, IC),
        A(Montants, "Voir les montants", GroupeCommercial, Habilitations.Devis, CP, RA, ADM, IC, ING, DCOM, MCOM, CCLI),
        N(Clients, "Clients et partenaires (et leur import)", GroupeCommercial, Suppression, Habilitations.Clients, S(CP, RA, ADM, IC, ING), M(DCOM), C(MCOM, CCLI, SEC)),
        A(InformationsAvis, "Être prévenu des informations reçues de tous les clients (lien de saisie)", GroupeCommercial, Habilitations.Clients, CP),
        N(Devis, "Devis", GroupeCommercial, Suppression, Habilitations.Devis, S(CP, RA, IC, ING), C(ADM, DCOM, MCOM)),
        A(DevisRelecture, "Relecture interne d'un devis", GroupeCommercial, Habilitations.Devis, CP),
        A(DevisValidation, "Valider un devis (accord du client) et le signer", GroupeCommercial, Habilitations.Devis, CP, RA),
        A(DevisRejet, "Rejeter un devis", GroupeCommercial, Habilitations.Devis, CP, RA),
        // Le responsable administratif était prévu dans le code, mais le paramétrage général le bloquait : il ne l'avait pas en pratique.
        N(DevisParametres, "Paramètres des devis (validité, modalités, échéances)", GroupeCommercial, Modification, Habilitations.Parametrage, M(CP)),
        N(PreExecution, "Pré-exécution", GroupeCommercial, Modification, Habilitations.Devis, M(CP, RA, IC, ING), C(ADM)),
        A(PreExecutionValidation, "Valider et rouvrir une pré-exécution", GroupeCommercial, Habilitations.Devis, CP, RA, IC, ING),

        N(Contrats, "Contrats", GroupeFinances, Modification, Habilitations.Contrats, M(CP, RA, ADM, IC, ING)),
        A(ContratsSignes, "Déposer le contrat signé du client", GroupeFinances, Habilitations.Contrats, CP, RA, ADM),
        A(ContratsAnnulation, "Annuler un contrat", GroupeFinances, Habilitations.Contrats, CP, RA),
        N(Courriers, "Courriers", GroupeFinances, Modification, Habilitations.Courriers, M(CP, RA, ADM, IC, ING)),
        A(CourriersAnnulation, "Annuler un courrier", GroupeFinances, Habilitations.Courriers, CP, RA),
        A(Attestations, "Établir les attestations", GroupeFinances, Habilitations.Courriers, CP, RA),
        N(Livraisons, "Bons de livraison", GroupeFinances, Modification, Habilitations.Livraisons, M(CP, RA, ADM), C(DCOM)),
        N(Factures, "Factures et avoirs", GroupeFinances, Modification, Habilitations.Facturation, M(CP, RA, ADM), C(DCOM, CCLI)),
        A(AvoirsAnnulation, "Annuler un avoir", GroupeFinances, Habilitations.Facturation, CP, RA),
        N(Paiements, "Paiements et encaissements", GroupeFinances, Modification, Habilitations.Paiements, M(CP, RA, ADM, CCLI), C(IC, ING, DCOM)),
        A(EncaissementsAnnulation, "Annuler un paiement ou un encaissement", GroupeFinances, Habilitations.Paiements, CP, RA),
        // Dépenses de dalle : la liste n'était ouverte qu'à ceux qui saisissent ou voient la facturation.
        N(Depenses, "Dépenses de dalle", GroupeFinances, Modification, Habilitations.Depenses, M(CP, RA, ADM, RC, CC, CR)),
        A(DepensesAnnulation, "Annuler une dépense", GroupeFinances, Habilitations.Depenses, CP, RA),
        N(Tresorerie, "Trésorerie et dépenses générales", GroupeFinances, Modification, Habilitations.Tresorerie, M(CP, RA, ADM)),
        // Même cas que les paramètres des devis : le responsable administratif ne les modifiait pas en pratique.
        N(Entites, "Entités (sociétés émettrices)", GroupeFinances, Modification, Habilitations.Parametrage, M(CP)),

        N(Etudes, "Études des dalles", GroupeTechnique, Modification, Habilitations.Etude, M(CP, IC, ING)),
        A(EtudesAffectation, "Affecter les ingénieurs", GroupeTechnique, Habilitations.Etude, CP, IC),
        N(ChargeIngenieurs, "Charge des ingénieurs", GroupeTechnique, Consultation, Habilitations.RepartitionIngenieurs, C(CP, IC)),
        A(Conformite, "Donner l'avis de conformité", GroupeTechnique, Habilitations.RepartitionIngenieurs, CP, RA),
        N(Execution, "Exécution des dalles (plans EXE et MODIF)", GroupeTechnique, Modification, Habilitations.Execution, M(CP, DC, DES)),
        A(ExecutionAffectation, "Affecter les dessinateurs", GroupeTechnique, Habilitations.Execution, CP, DC),
        // Version 14 (décidé le 2026-12-22) : pour toute dalle ; le dessinateur affecté à une dalle le fait pour elle sans ce droit.
        A(BordereauBct, "Établir et envoyer le bordereau au bureau de contrôle (toute dalle)", GroupeTechnique, Habilitations.Execution, CP, RA, DC),
        // Version 18 (2026-12-24) : à ne pas confondre avec la validation du chiffrage de la pré-exécution du projet.
        A(FichiersDallesValidation, "Valider et reprendre les fichiers d'une dalle pour les plans d'exécution (pré-exécution)", GroupeTechnique, Habilitations.Projets, CP, RA, IC, ING),
        // Version 18 : pour tout projet ; l'ingénieur d'exécution d'un projet le fait pour lui sans ce droit.
        A(PlansValidation, "Valider ou renvoyer les plans d'exécution avant le bureau de contrôle (tout projet)", GroupeTechnique, Habilitations.Execution, CP),
        // La modification règle les paramètres de l'évaluation des dessinateurs.
        N(PerformanceDessinateurs, "Performance des dessinateurs", GroupeTechnique, Modification, Habilitations.PerformanceDessinateurs, M(CP), C(DC)),
        N(PerformanceIngenieurs, "Performance des ingénieurs", GroupeTechnique, Consultation, Habilitations.PerformanceIngenieurs, C(CP, IC)),

        N(Chantier, "Suivi des chantiers", GroupeChantier, Modification, Habilitations.Chantier, M(CP, RC, CC, CR)),
        A(ChantierAffectation, "Affecter les chefs de chantier et gérer les régions", GroupeChantier, Habilitations.Chantier, CP, RC),
        .. EtapesOrigine.Select(e => A(Etape(e.Numero), $"Étape {e.Numero} : {e.Label}", GroupeChantier, Habilitations.Chantier, e.Roles)),
        A(ValidationTechnique, "Validation technique des étapes", GroupeChantier, Habilitations.Chantier, CP),
        A(ValidationAdministrative, "Validation administrative des étapes", GroupeChantier, Habilitations.Chantier, RA),
        A(ValidationChantier, "Validation du responsable des chantiers", GroupeChantier, Habilitations.Chantier, RC),
        A(EtapeDeverrouillage, "Déverrouiller une étape", GroupeChantier, Habilitations.Chantier, CP),
        // Forcer (décidé le 2026-12-17) : passer l'étape en cours sans ses préalables, avec un motif tracé ; dalle, zone ou démarrage du projet.
        A(EtapeForcage, "Forcer une étape (sans ses préalables)", GroupeChantier, Habilitations.Chantier, CP, RA),
        N(ParametresTension, "Paramètres de mise en tension et d'injection", GroupeChantier, Modification, Habilitations.Chantier, M(CP)),
        N(AutoControle, "Auto-contrôle", GroupeChantier, Modification, Habilitations.Chantier, M(CP, RC, CC, CR)),
        // Page Interventions (décidé le 2026-12-13) : ouverte aussi à qui consulte les projets ; ce droit l'ouvre sans les projets.
        N(Interventions, "Page Interventions des services (sans le droit Projets)", GroupeChantier, Consultation, Habilitations.Chantier, C(RC, TECH)),

        N(Logistique, "Commandes usine et stock", GroupeLogistique, Modification, Habilitations.Logistique, M(CP, RL, GS)),
        A(CommandeSaisie, "Saisir une commande", GroupeLogistique, Habilitations.Logistique, CP, RL),
        A(CommandePreparation, "Préparer une commande", GroupeLogistique, Habilitations.Logistique, CP, RL, GS),
        A(CommandeReception, "Réceptionner une commande", GroupeLogistique, Habilitations.Logistique, CP, RL, GS, RC, CC, CR),
        A(CommandeAnnulation, "Annuler une commande", GroupeLogistique, Habilitations.Logistique, CP, RL, RC),

        N(Utilisateurs, "Utilisateurs", GroupeAdministration, Suppression, Habilitations.Parametrage, S(CP)),
        N(Fonctions, "Fonctions et droits", GroupeAdministration, Suppression, Habilitations.Parametrage, S(CP)),
        N(Personnel, "Personnel (ingénieurs et dessinateurs)", GroupeAdministration, Modification, Habilitations.Parametrage, M(CP, ADM)),
        N(Parametrage, "Paramétrage général", GroupeAdministration, Modification, Habilitations.Parametrage, M(CP, RL)),
        N(Activites, "Activités et étapes (projets hors post-tension)", GroupeAdministration, Suppression, Habilitations.Parametrage, S(CP)),
        A(FichiersSuppression, "Supprimer un fichier déposé par un autre", GroupeAdministration, Habilitations.Parametrage, CP),
        A(CourrielsDirection, "Recevoir les courriels de la direction", GroupeAdministration, Habilitations.Parametrage),

        // Ventes directes, achats et stock : grille validée le 22/11/2026, reprise telle quelle. Les annulations sont des actions à part,
        // ouvertes à ceux qui écrivaient sur les documents concernés, pour que l'accès reste le même.
        N(NegoceArticles, "Articles, catégories et unités", GroupeNegoce, Modification, "", M(RACH, RVD, CP, RA, ADM), C(GS, MAG, RPROD, RQ)),
        N(NegocePrixAchat, "Prix d'achat et coût moyen", GroupeNegoce, Suppression, "", S(RACH), C(RA, CP)),
        N(NegoceGroupes, "Groupes de clients et prix de vente", GroupeNegoce, Suppression, "", S(RVD, CP, RA, ADM)),
        N(NegoceDevis, "Devis et commandes de vente", GroupeNegoce, Suppression, "", S(RVD, CP, RA, ADM), C(GS, MAG, DCOM, MCOM)),
        N(NegoceLivraisons, "Bons de livraison de vente directe", GroupeNegoce, Modification, "", M(RVD, GS, MAG, CP, RA, ADM)),
        N(NegoceFactures, "Factures, avoirs et encaissements de vente directe", GroupeNegoce, Modification, "", M(RVD, CP, RA, ADM, CCLI), C(DCOM)),
        A(NegoceAnnulationVentes, "Annuler un document de vente directe", GroupeNegoce, "", RVD, GS, MAG, CP, RA, ADM, CCLI),
        N(NegoceFournisseurs, "Fournisseurs", GroupeNegoce, Modification, "", M(RACH, CP), C(GS, MAG, RA)),
        N(NegoceAchats, "Commandes d'achat", GroupeNegoce, Modification, "", M(RACH, CP), C(GS, MAG, RA)),
        N(NegoceReceptions, "Réceptions d'achat", GroupeNegoce, Modification, "", M(RACH, GS, MAG, CP)),
        N(NegocePaiementsFournisseurs, "Paiements et factures fournisseur", GroupeNegoce, Suppression, "", S(RACH, RA, CP)),
        A(NegoceAnnulationAchats, "Annuler une commande ou un paiement d'achat", GroupeNegoce, "", RACH, RA, CP),
        N(NegoceStock, "Stock et mouvements", GroupeNegoce, Modification, "", M(GS, MAG, CP), C(RACH, RVD, RA, ADM, RPROD)),

        // Production de l'usine (lot 3 BECOMAR) : droits d'origine à confirmer, réglables dans « Fonctions et accès ».
        N(ProductionDeclarations, "Déclarations de production et taux de rebut", GroupeProduction, Modification, "", M(RPROD, CP), C(RQ, MAG, GS, RACH, RVD, RA, ADM)),
        A(ProductionAnnulation, "Annuler une déclaration de production", GroupeProduction, "", RPROD, CP),
        N(ProductionLignes, "Lignes de production", GroupeProduction, Suppression, "", S(RPROD, CP)),
        // Essais du laboratoire : saisis par le responsable qualité ; la suppression permet d'annuler un essai.
        N(ProductionEssais, "Essais du laboratoire sur les lots", GroupeProduction, Suppression, "", S(RQ, CP), C(RPROD, MAG, GS, RA, ADM)),
        N(ProductionTypesEssais, "Types d'essais du laboratoire", GroupeProduction, Suppression, "", S(RQ, CP)),

        // Activité commerciale (version 9, docs/PROPOSITION_COMMERCIAL.md, section 4). Les points d'accès du module se protègent eux-mêmes
        // (« Exige ») : le responsable désigné d'une réclamation et le technicien d'étude d'une affaire y accèdent sans ces droits.
        N(ComTableau, "Tableau de bord commercial", GroupeActiviteCommerciale, Consultation, "", C(TCO, DCOM, MCOM, SEC, RA, CP, ADM)),
        N(ComProspects, "Prospects : création et qualification", GroupeActiviteCommerciale, Suppression, "", S(DCOM, MCOM), M(TCO, SEC), C(CP, ADM)),
        A(ComImportProspects, "Importer des prospects", GroupeActiviteCommerciale, "", TCO, DCOM, MCOM, SEC),
        A(ComExportProspects, "Exporter la liste des prospects", GroupeActiviteCommerciale, "", DCOM, MCOM),
        N(ComTiers, "Fiches commerciales des clients (conditions, chronologie, demandes)", GroupeActiviteCommerciale, Modification, "", M(TCO, DCOM, MCOM, SEC), C(CCLI, RA, CP, ADM)),
        A(ComCoordonnees, "Voir les téléphones et courriels des clients, prescripteurs et décideurs", GroupeActiviteCommerciale, "", DCOM, MCOM, SEC, CCLI, RA, CP, ADM),
        A(ComPortefeuille, "Affecter les clients et les affaires aux commerciaux", GroupeActiviteCommerciale, "", DCOM, MCOM),
        N(ComAffaires, "Affaires : pipeline, étude, comptes rendus", GroupeActiviteCommerciale, Suppression, "", S(DCOM, MCOM), M(TCO), C(SEC, CP, ADM)),
        N(ComDemandesDevis, "Demandes de devis : création et suivi", GroupeActiviteCommerciale, Modification, "", M(TCO, DCOM, MCOM, SEC), C(CP)),
        N(ComCarnet, "Carnet de commandes et prévisions de livraison", GroupeActiviteCommerciale, Modification, "", M(TCO, DCOM, MCOM, RL), C(RA, CP, ADM)),
        N(ComObjectifs, "Objectifs des commerciaux", GroupeActiviteCommerciale, Modification, "", M(DCOM), C(TCO, MCOM, CP)),
        N(ComCa, "Chiffre d'affaires commercial réalisé et prévu", GroupeActiviteCommerciale, Modification, "", M(DCOM), C(TCO, MCOM, CCLI, RA, CP, ADM)),
        N(ComRecouvrement, "Recouvrement : balance âgée, impayés, règlements", GroupeActiviteCommerciale, Consultation, "", C(TCO, DCOM, MCOM, CCLI, RA, CP, ADM)),
        A(ComImpayesSuivi, "Commenter le suivi d'un impayé", GroupeActiviteCommerciale, "", DCOM, CCLI, RA),
        N(ComReclamations, "Réclamations : saisie et suivi", GroupeActiviteCommerciale, Modification, "", M(TCO, DCOM, MCOM, SEC), C(RQ, RL, CP)),
        A(ComReclamationsQualite, "Vérifier et analyser une réclamation (Qualité)", GroupeActiviteCommerciale, "", RQ),
        A(ComReclamationsReaffectation, "Réaffecter une réclamation", GroupeActiviteCommerciale, "", DCOM),
        A(ComOuvertureValidation, "Ouverture de compte : validation commerciale", GroupeActiviteCommerciale, "", DCOM, MCOM),
        A(ComOuvertureRevue, "Ouverture de compte : revue des ressources", GroupeActiviteCommerciale, "", RA),
        A(ComOuvertureSaisie, "Ouverture de compte : saisie du code client", GroupeActiviteCommerciale, "", CCLI),
        A(ComPlafondAvis, "Plafond de crédit : avis", GroupeActiviteCommerciale, "", DCOM),
        A(ComPlafondDecision, "Plafond de crédit : décision", GroupeActiviteCommerciale, ""),
        A(ComRapport, "Rapport hebdomadaire de la direction commerciale", GroupeActiviteCommerciale, "", DCOM, MCOM, CP),
        N(ComParametres, "Paramètres commerciaux (régions, équipe, listes, délais)", GroupeActiviteCommerciale, Modification, "", M(DCOM, CP)),

        // Synthèse (version 12, décidée le 2026-12-17) : le directeur (accès complet), le chef de projet et le responsable administratif.
        N(Synthese, "Synthèse : consulter, imprimer et exporter les états (clients, projets, facturation, commercial, exécution, négoce)", GroupeSynthese, Consultation, "", C(CP, RA)),
    ];

    /// <summary>Codes des fonctionnalités de l'activité commerciale.</summary>
    public static IEnumerable<string> CodesCommerciaux => Catalogue.Where(f => f.Groupe == GroupeActiviteCommerciale).Select(f => f.Code);

    public static Fonctionnalite? Trouver(string code) => Catalogue.FirstOrDefault(f => f.Code == code);

    // Qualités : listes de personnes où la fonction apparaît.
    public const string QualiteIngenieur = "ingenieur", QualiteDessinateur = "dessinateur", QualiteChefChantier = "chef_chantier",
        QualiteChefRegion = "chef_region", QualiteResponsableChantier = "responsable_chantier", QualiteCommercial = "commercial", QualiteTechnicien = "technicien";

    public static readonly IReadOnlyList<Qualite> Qualites =
    [
        new(QualiteIngenieur, "Proposé comme ingénieur", [IC, ING]),
        new(QualiteDessinateur, "Proposé comme dessinateur", [DC, DES]),
        new(QualiteChefChantier, "Proposé comme chef de chantier", [CC]),
        new(QualiteChefRegion, "Proposé comme chef de région", [CR]),
        new(QualiteResponsableChantier, "Proposé comme responsable des chantiers", [RC]),
        new(QualiteCommercial, "Proposé comme commercial", [COM, TCO, DCOM, MCOM]),
        new(QualiteTechnicien, "Proposé comme technicien (services)", [TECH]),
    ];

    /// <summary>Fonctions d'origine limitées à leurs affectations (projets, dalles ou devis qui leur sont affectés).</summary>
    public static readonly IReadOnlyList<string> PerimetreOrigine = [ING, DES, CC, CR, COM, TECH, TCO];

    /// <summary>Page d'arrivée des fonctions d'origine ; les autres arrivent sur l'accueil.</summary>
    public static readonly IReadOnlyDictionary<string, string> PagesOrigine = new Dictionary<string, string>
    {
        [RC] = "/chantier", [CC] = "/chantier", [CR] = "/chantier", [IC] = "/etudes", [ING] = "/etudes",
        [DC] = "/execution", [DES] = "/execution", [RL] = "/logistique", [GS] = "/logistique", [TECH] = "/interventions",
        [TCO] = "/commercial", [DCOM] = "/commercial", [MCOM] = "/commercial", [CCLI] = "/commercial/recouvrement", [SEC] = "/commercial/reclamations",
    };

    /// <summary>Droits d'une fonction.</summary>
    public sealed record Profil(bool AccesComplet, IReadOnlyDictionary<string, int> Niveaux, IReadOnlyList<string> Qualites, bool SeulementAffectations, string? PageArrivee)
    {
        /// <summary>Niveau réglé dans « Fonctions et droits » (celui qu'affiche et modifie l'écran des fonctions).</summary>
        public int Niveau(string code) => AccesComplet ? Trouver(code)?.Maximum ?? Aucun : Niveaux.TryGetValue(code, out var n) ? n : Aucun;

        /// <summary>Fonction commerciale limitée à son portefeuille (technico-commercial) : voir <see cref="GroupesConsultationCommerciale"/>.</summary>
        public bool CommercialLimite => !AccesComplet && SeulementAffectations && Qualites.Contains(QualiteCommercial);

        /// <summary>
        /// Niveau appliqué : le niveau réglé, sauf pour une fonction commerciale limitée à son portefeuille, qui consulte seulement les projets
        /// (décidé le 2026-12-14) : les fonctionnalités des projets, de la technique et du chantier sont ramenées à la consultation, leurs actions retirées.
        /// </summary>
        public int NiveauEffectif(string code)
        {
            var n = Niveau(code);
            if (n == Aucun || !CommercialLimite || Trouver(code) is not { } f || !GroupesConsultationCommerciale.Contains(f.Groupe)) return n;
            return f.Action ? Aucun : Math.Min(n, Consultation);
        }
    }

    /// <summary>Groupes de fonctionnalités qu'une fonction commerciale limitée à son portefeuille ne fait que consulter (décidé le 2026-12-14).</summary>
    public static readonly IReadOnlyList<string> GroupesConsultationCommerciale = [GroupeProjets, GroupeTechnique, GroupeChantier];

    /// <summary>Droits d'une fonction d'origine, tels qu'ils étaient codés avant les fonctions dynamiques.</summary>
    public static Profil Origine(string role) => role == Roles.Directeur
        ? new(true, Catalogue.ToDictionary(f => f.Code, f => f.Maximum), [], false, null)
        : new(false, Catalogue.Where(f => f.NiveauOrigine(role) > Aucun).ToDictionary(f => f.Code, f => f.NiveauOrigine(role)),
            Qualites.Where(q => q.Origine.Contains(role)).Select(q => q.Code).ToList(), PerimetreOrigine.Contains(role), PagesOrigine.GetValueOrDefault(role));

    /// <summary>
    /// Reprise d'une fonction créée avec l'ancien système : les droits de sa fonction de référence, ramenés ou portés au niveau
    /// que ses habilitations donnaient sur le module dont dépend chaque fonctionnalité.
    /// </summary>
    /// <param name="regle">Niveau réglé dans les anciennes habilitations pour un module, ou null s'il suivait la fonction de référence.</param>
    public static Profil Reprise(string reference, Func<string, int?> regle)
    {
        var o = Origine(reference);
        if (o.AccesComplet) return o;
        var niveaux = new Dictionary<string, int>();
        foreach (var f in Catalogue)
        {
            var avant = o.Niveau(f.Code);
            // Fonctionnalité sans module des anciennes habilitations (venue après elles) : droits de la fonction de référence.
            if (Habilitations.Trouver(f.ModuleHerite) is not { } module)
            {
                if (avant > Aucun) niveaux[f.Code] = avant;
                continue;
            }
            // Réception du coffrage par le responsable logistique (2026-12-25) : elle suit son module Logistique, il n'a pas le module Chantier.
            if (f.Code == Etape(3) && reference == RL) module = Habilitations.Trouver(Habilitations.Logistique)!;
            var effectif = Habilitations.Niveau(reference, module.Code, regle(module.Code));
            // Un module accordable ouvert au-delà de la fonction de référence donnait accès à ses écrans, pas à ses actions.
            var accorde = module.Accordable && effectif > Habilitations.ParDefaut(reference, module.Code);
            int apres;
            if (effectif == Habilitations.Aucun) apres = Aucun;
            else if (effectif == Habilitations.Lecture && module.Maximum == Habilitations.Ecriture)
                apres = f.Action ? Aucun : accorde ? Consultation : Math.Min(avant, Consultation);
            else apres = f.Action ? avant : accorde ? Math.Max(avant, Math.Min(f.Maximum, Modification)) : avant;
            if (apres > Aucun) niveaux[f.Code] = apres;
        }
        return o with { Niveaux = niveaux };
    }

    /// <summary>Revendications portant les droits d'une fonction, ajoutées à la validation du jeton.</summary>
    public static IEnumerable<Claim> Revendications(Profil p)
    {
        if (p.AccesComplet) yield return new Claim(ClaimAccesComplet, "1");
        foreach (var code in p.Niveaux.Keys)
            if (p.NiveauEffectif(code) is var niveau and > Aucun) yield return new Claim(ClaimDroit, $"{code}={niveau}");
        foreach (var q in p.Qualites) yield return new Claim(ClaimQualite, q);
        if (p.SeulementAffectations) yield return new Claim(ClaimPerimetre, "1");
    }
}

/// <summary>Lecture des droits portés par la personne connectée.</summary>
public static class DroitsUtilisateur
{
    public static bool AAccesComplet(this ClaimsPrincipal u) => u.HasClaim(Droits.ClaimAccesComplet, "1");

    /// <summary>Niveau de la personne sur une fonctionnalité : l'accès complet donne le niveau le plus haut.</summary>
    public static int Niveau(this ClaimsPrincipal u, string fonctionnalite)
    {
        if (u.AAccesComplet()) return Droits.Trouver(fonctionnalite)?.Maximum ?? Droits.Aucun;
        var prefixe = fonctionnalite + "=";
        foreach (var c in u.FindAll(Droits.ClaimDroit))
            if (c.Value.StartsWith(prefixe, StringComparison.Ordinal) && int.TryParse(c.Value.AsSpan(prefixe.Length), out var n)) return n;
        return Droits.Aucun;
    }

    /// <summary>Vrai si la personne atteint le niveau demandé ; sans niveau précisé, consultation ou action autorisée.</summary>
    public static bool Peut(this ClaimsPrincipal u, string fonctionnalite, int niveau = Droits.Consultation) => u.Niveau(fonctionnalite) >= niveau;

    public static bool AQualite(this ClaimsPrincipal u, string qualite) => u.HasClaim(Droits.ClaimQualite, qualite);

    /// <summary>Vrai si la personne est limitée aux projets, dalles ou devis qui lui sont affectés.</summary>
    public static bool SeulementAffectations(this ClaimsPrincipal u) => !u.AAccesComplet() && u.HasClaim(Droits.ClaimPerimetre, "1");

    /// <summary>
    /// Vrai pour une fonction commerciale limitée à son portefeuille (technico-commercial : qualité commercial et périmètre limité) :
    /// elle ne voit que les projets qui la concernent, en consultation (décidé le 2026-12-14, voir <see cref="IProjetsLookup.ConcerneCommercialAsync"/>).
    /// </summary>
    public static bool CommercialLimite(this ClaimsPrincipal u) => u.SeulementAffectations() && u.AQualite(Droits.QualiteCommercial);

    /// <summary>
    /// Vrai pour un dessinateur en chef : proposé comme dessinateur, et affecte les dessinateurs. Il suit les plans de toutes les dalles (2026-12-24).
    /// Le directeur et le chef de projet, qui affectent aussi, ne sont pas dessinateurs.
    /// </summary>
    public static bool DirigeLeDessin(this ClaimsPrincipal u) => u.AQualite(Droits.QualiteDessinateur) && u.Peut(Droits.ExecutionAffectation);

    /// <summary>Société imposée à la personne (elle ne travaille que pour elle), ou null si elle voit les deux.</summary>
    public static string? EntiteImposee(this ClaimsPrincipal u) => u.FindFirst(Droits.ClaimEntite)?.Value;

    /// <summary>Filtre de société d'une liste : la société imposée l'emporte sur celle demandée.</summary>
    public static string? FiltreEntite(this ClaimsPrincipal u, string? demandee) => u.EntiteImposee() ?? demandee;

    /// <summary>Vrai si la personne voit les documents de cette société.</summary>
    public static bool VoitEntite(this ClaimsPrincipal u, string entite) => u.EntiteImposee() is not { } e || e == entite;

    /// <summary>
    /// Le projet s'il est visible de la personne, sinon null : un projet de l'autre société se traite comme un projet inexistant
    /// (création d'un devis, d'une facture, d'un bon ou d'une vente directe désignant le projet dans le corps de la demande).
    /// </summary>
    public static ProjetResume? SiVisible(this ClaimsPrincipal u, ProjetResume? projet) => projet is not null && u.VoitEntite(projet.Entite) ? projet : null;

    /// <summary>Projet désigné dans le corps d'une création : null s'il n'existe pas ou s'il est d'une société que la personne ne voit pas.</summary>
    public static async Task<ProjetResume?> ProjetVisibleAsync(this IProjetsLookup projets, ClaimsPrincipal u, Guid id, bool avecDalles = false, CancellationToken ct = default) =>
        u.SiVisible(await projets.ProjetAsync(id, avecDalles, ct));
}
