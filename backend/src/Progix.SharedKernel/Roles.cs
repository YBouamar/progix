namespace Progix.SharedKernel;

/// <summary>Les rôles de PROGIX et leurs droits transverses.</summary>
public static class Roles
{
    public const string Directeur = "directeur";
    public const string ChefProjet = "chef_projet";
    public const string ResponsableAdministratif = "responsable_administratif";
    public const string Administrateur = "administrateur";
    public const string AgentCommercial = "agent_commercial";
    public const string IngenieurChef = "ingenieur_chef";
    public const string Ingenieur = "ingenieur";
    public const string DessinateurChef = "dessinateur_chef";
    public const string Dessinateur = "dessinateur";
    public const string ResponsableLogistique = "responsable_logistique";
    public const string ResponsableChantier = "responsable_chantier";
    public const string ChefChantier = "chef_chantier";
    public const string ChefRegion = "chef_region";
    public const string GestionnaireStock = "gestionnaire_stock";
    public const string ResponsableAchats = "responsable_achats";
    public const string ResponsableVentesDirectes = "responsable_ventes_directes";
    public const string ResponsableProduction = "responsable_production";
    public const string ResponsableQualite = "responsable_qualite";
    public const string Magasinier = "magasinier";
    public const string Technicien = "technicien";
    // Activité commerciale (intégration d'Accroch', catalogue version 9).
    public const string TechnicoCommercial = "technico_commercial";
    public const string DirecteurCommercial = "directeur_commercial";
    public const string ManagerCommercial = "manager_commercial";
    public const string ComptabiliteClient = "comptabilite_client";
    public const string SecretariatCommercial = "secretariat_commercial";

    /// <param name="Retiree">Fonction d'origine qui n'est plus proposée : elle n'est plus créée sur une base neuve et ses comptes passent
    /// à une autre fonction (agent commercial remplacé par le technico-commercial, décision D6 du 2026-12-13). Elle reste connue
    /// pour reprendre les bases qui la portent encore.</param>
    public sealed record Definition(string Code, string Label, bool VoitMontants, bool Retiree = false);

    public static readonly IReadOnlyList<Definition> All =
    [
        new(Directeur, "Directeur", true),
        new(ChefProjet, "Chef de projet", true),
        new(ResponsableAdministratif, "Responsable administratif", true),
        new(Administrateur, "Administrateur", true),
        new(AgentCommercial, "Agent commercial", false, Retiree: true),
        new(IngenieurChef, "Ingénieur en chef", true),
        new(Ingenieur, "Ingénieur", true),
        new(DessinateurChef, "Dessinateur en chef", false),
        new(Dessinateur, "Dessinateur", false),
        new(ResponsableLogistique, "Responsable logistique", false),
        new(ResponsableChantier, "Responsable chantier", false),
        new(ChefChantier, "Chef de chantier", false),
        new(ChefRegion, "Chef de région", false),
        new(GestionnaireStock, "Gestionnaire de stock", false),
        new(ResponsableAchats, "Responsable d'achats", false),
        new(ResponsableVentesDirectes, "Responsable de ventes directes", false),
        new(ResponsableProduction, "Responsable de production", false),
        new(ResponsableQualite, "Responsable qualité", false),
        new(Magasinier, "Magasinier", false),
        new(Technicien, "Technicien", false),
        new(TechnicoCommercial, "Technico-commercial", false),
        new(DirecteurCommercial, "Directeur commercial", true),
        new(ManagerCommercial, "Manager commercial", true),
        new(ComptabiliteClient, "Comptabilité client", true),
        new(SecretariatCommercial, "Secrétariat commercial", false),
    ];

    /// <summary>Fonctions d'origine créées sur une base neuve (les fonctions retirées en sont exclues).</summary>
    public static IEnumerable<Definition> Proposees => All.Where(d => !d.Retiree);

    /// <summary>Fonction qui reçoit les comptes d'une fonction retirée.</summary>
    public static readonly IReadOnlyDictionary<string, string> Remplacements = new Dictionary<string, string> { [AgentCommercial] = TechnicoCommercial };

    public static Definition? Find(string code) => All.FirstOrDefault(r => r.Code == code);
}

/// <summary>Noms des politiques d'autorisation partagées entre modules.</summary>
public static class Policies
{
    /// <summary>Gestion des utilisateurs : directeur seul.</summary>
    public const string GestionUtilisateurs = "gestion-utilisateurs";

    /// <summary>Partie commerciale : clients, partenaires, projets, paiements, dépenses.</summary>
    public const string Commercial = "commercial";

    /// <summary>Devis : rôles qui voient les montants.</summary>
    public const string Devis = "devis";

    public static readonly string[] RolesDevis = Roles.All.Where(r => r.VoitMontants).Select(r => r.Code).ToArray();

    /// <summary>Logistique : commandes usine et stock.</summary>
    public const string Logistique = "logistique";

    public static readonly string[] RolesLogistique = [Roles.Directeur, Roles.ChefProjet, Roles.ResponsableLogistique, Roles.GestionnaireStock];

    /// <summary>Suppression et restauration d'un projet : directeur ou chef de projet.</summary>
    public const string Direction = "direction";

    public static readonly string[] RolesDirection = [Roles.Directeur, Roles.ChefProjet];

    /// <summary>Changement d'entité : la direction et l'administratif sans condition, les ingénieurs tant que le contrat n'est pas signé par le client et qu'aucune dalle n'a commencé son chantier.</summary>
    public static readonly string[] RolesChangementEntite = [.. RolesDirection, Roles.ResponsableAdministratif, Roles.IngenieurChef, Roles.Ingenieur];

    /// <summary>Suppression d'un projet : la direction sans condition, les ingénieurs tant que rien n'est engagé.</summary>
    public static readonly string[] RolesSuppressionProjet = [.. RolesDirection, Roles.IngenieurChef, Roles.Ingenieur];

    public static readonly string[] RolesCommercial =
        [Roles.Directeur, Roles.ChefProjet, Roles.ResponsableAdministratif, Roles.Administrateur];
}
