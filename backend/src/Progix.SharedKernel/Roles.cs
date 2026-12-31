using System.Security.Claims;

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

    public sealed record Definition(string Code, string Label, bool VoitMontants);

    public static readonly IReadOnlyList<Definition> All =
    [
        new(Directeur, "Directeur", true),
        new(ChefProjet, "Chef de projet", true),
        new(ResponsableAdministratif, "Responsable administratif", true),
        new(Administrateur, "Administrateur", true),
        new(AgentCommercial, "Agent commercial", false),
        new(IngenieurChef, "Ingénieur en chef", true),
        new(Ingenieur, "Ingénieur", true),
        new(DessinateurChef, "Dessinateur en chef", false),
        new(Dessinateur, "Dessinateur", false),
        new(ResponsableLogistique, "Responsable logistique", false),
        new(ResponsableChantier, "Responsable chantier", false),
        new(ChefChantier, "Chef de chantier", false),
        new(ChefRegion, "Chef de région", false),
        new(GestionnaireStock, "Gestionnaire de stock", false),
    ];

    public static Definition? Find(string code) => All.FirstOrDefault(r => r.Code == code);

    /// <summary>
    /// La personne a-t-elle l'une de ces fonctions ? Seul contrôle à employer pour ouvrir une action : tout ce qu'une fonction peut faire,
    /// le directeur le peut aussi (décidé le 2026-12-22), même absent de la liste. Les règles d'état (projet supprimé, document émis,
    /// ordre des étapes) se contrôlent à part et s'appliquent à lui comme aux autres.
    /// </summary>
    public static bool AUnRole(this ClaimsPrincipal user, IEnumerable<string> roles) => user.IsInRole(Directeur) || roles.Any(user.IsInRole);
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

    /// <summary>Planning des demandes : affecter les ingénieurs et fixer la date limite (ingénieur en chef ajouté le 2026-12-24).</summary>
    public static readonly string[] RolesAffectationPlanning = [.. RolesDirection, Roles.IngenieurChef];

    /// <summary>Étiquettes du planning (décidé le 2026-12-31) : les créer, les modifier, les supprimer, les poser et les retirer.</summary>
    public static readonly string[] RolesEtiquettesPlanning = [.. RolesDirection, Roles.IngenieurChef];

    /// <summary>Étude d'un projet (2026-12-26) : affecter son ingénieur, fixer sa date de livraison, voir tous les projets en étude.</summary>
    public static readonly string[] RolesAffectationEtude = [.. RolesDirection, Roles.IngenieurChef];

    /// <summary>Approuver les plans d'exécution avant l'ingénieur (2026-12-31) : le dessinateur en chef, ou en son absence l'ingénieur en chef, le chef de projet et le directeur.</summary>
    public static readonly string[] RolesApprobationPlans = [Roles.DessinateurChef, Roles.IngenieurChef, .. RolesDirection];

    /// <summary>Créer le compte d'un dessinateur avec son mot de passe (2026-12-31) : le dessinateur en chef, le chef de projet et le directeur.</summary>
    public static readonly string[] RolesCompteDessinateur = [Roles.DessinateurChef, .. RolesDirection];

    /// <summary>Forcer une étape sans ses préalables, ou le démarrage d'un projet « Créé » (décidé le 2026-12-17) : chef de projet, directeur et responsable administratif.</summary>
    public static readonly string[] RolesForcageEtape = [Roles.Directeur, Roles.ChefProjet, Roles.ResponsableAdministratif];

    /// <summary>Motif sur un écart entre le devis validé et la pré-exécution (décidé le 2026-12-17) : direction, administratif et ingénieurs.</summary>
    public static readonly string[] RolesMotifEcart = [Roles.Directeur, Roles.ChefProjet, Roles.ResponsableAdministratif, Roles.IngenieurChef, Roles.Ingenieur];

    /// <summary>Valider ou reprendre les fichiers d'une dalle dans la pré-exécution (2026-12-24) : ceux qui les y déposent.</summary>
    public static readonly string[] RolesValidationFichiersDalle = [.. RolesDirection, Roles.ResponsableAdministratif, Roles.IngenieurChef, Roles.Ingenieur];

    /// <summary>Accord sur une dalle dont la pré-exécution dépasse le devis, avant son passage à l'exécution (décidé le 2026-12-25) : chef de projet, responsable administratif, et le directeur.</summary>
    public static readonly string[] RolesValidationDepassement = [.. RolesDirection, Roles.ResponsableAdministratif];

    /// <summary>Changement d'entité : la direction et l'administratif sans condition, les ingénieurs tant que le contrat n'est pas signé par le client et qu'aucune dalle n'a commencé son chantier.</summary>
    public static readonly string[] RolesChangementEntite = [.. RolesDirection, Roles.ResponsableAdministratif, Roles.IngenieurChef, Roles.Ingenieur];

    /// <summary>Suppression d'un projet : la direction sans condition, les ingénieurs tant que rien n'est engagé.</summary>
    public static readonly string[] RolesSuppressionProjet = [.. RolesDirection, Roles.IngenieurChef, Roles.Ingenieur];

    /// <summary>Suppression logique et restauration d'un client ou partenaire (décidé le 2026-12-29) : chef de projet, responsable administratif, et le directeur.</summary>
    public static readonly string[] RolesSuppressionClient = [.. RolesDirection, Roles.ResponsableAdministratif];

    /// <summary>
    /// Bordereau et envoi des plans au bureau de contrôle (décidé le 2026-12-22) : ces fonctions pour toute dalle, et le dessinateur affecté à la dalle.
    /// Les autres fonctions n'établissent plus ce bordereau, même depuis l'écran Courriers.
    /// </summary>
    public static readonly string[] RolesBordereauBct = [Roles.Directeur, Roles.ChefProjet, Roles.ResponsableAdministratif, Roles.DessinateurChef];

    public static readonly string[] RolesCommercial =
        [Roles.Directeur, Roles.ChefProjet, Roles.ResponsableAdministratif, Roles.Administrateur];

    /// <summary>Synthèse (décidée le 2026-12-17) : consultation, impression et export des états, réservés à ces trois fonctions.</summary>
    public const string Synthese = "synthese";

    public static readonly string[] RolesSynthese = [Roles.Directeur, Roles.ChefProjet, Roles.ResponsableAdministratif];
}
