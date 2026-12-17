using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Progix.SharedKernel;

/// <summary>
/// Habilitations : pour chaque fonction, un niveau d'accès par module (aucun, lecture, écriture), réglé depuis l'écran de paramétrage.
/// Les douze fonctions d'origine gardent leurs règles de validation et de signature ; une fonction créée hérite de celles de sa fonction
/// de référence. Le niveau réglé s'ajoute à ces règles : il ouvre ou ferme un module, il ne déplace pas une validation.
/// </summary>
public static class Habilitations
{
    public const int Aucun = 0;
    public const int Lecture = 1;
    public const int Ecriture = 2;

    /// <summary>Revendication portant le code de la fonction de la personne (une fonction créée, ou l'une des douze d'origine).</summary>
    public const string ClaimFonction = "fonction";

    public const string Projets = "projets";
    public const string Devis = "devis";
    public const string Clients = "clients";
    public const string Livraisons = "livraisons";
    public const string Facturation = "facturation";
    public const string Tresorerie = "tresorerie";
    public const string Etude = "etude";
    public const string Execution = "execution";
    public const string Chantier = "chantier";
    public const string Logistique = "logistique";
    public const string RepartitionIngenieurs = "repartition_ingenieurs";
    public const string PerformanceDessinateurs = "performance_dessinateurs";
    public const string PerformanceIngenieurs = "performance_ingenieurs";
    public const string Niveaux = "niveaux";
    public const string Parametrage = "parametrage";

    // Éléments du projet et listes de sa fiche : chacun se règle à part.
    public const string Dalles = "dalles";
    public const string GestionProjets = "gestion_projets";
    public const string Contrats = "contrats";
    public const string Courriers = "courriers";
    public const string Paiements = "paiements";
    public const string Depenses = "depenses";
    public const string TypesConstruction = "types_construction";
    public const string Forfaits = "forfaits";
    public const string Commerciaux = "commerciaux";

    /// <summary>Groupe d'affichage des éléments du projet dans l'écran des habilitations.</summary>
    public const string GroupeProjet = "Éléments du projet";

    /// <param name="LectureSeule">Module de consultation : il n'a pas de niveau « écriture ».</param>
    /// <param name="Accordable">
    /// Vrai : le niveau réglé suffit à donner l'accès, quelle que soit la fonction de référence.
    /// Faux : le module contient des actions liées aux fonctions d'origine ; le niveau réglé ne peut que restreindre celui de la fonction de référence.
    /// </param>
    /// <param name="Ecrivent">Fonctions d'origine en écriture par défaut.</param>
    /// <param name="Lisent">Fonctions d'origine en lecture par défaut.</param>
    /// <param name="Rouvrable">Fonctions d'origine fermées par défaut sur ce module, mais auxquelles il peut être rouvert jusqu'à son niveau le plus haut.</param>
    /// <param name="Groupe">Regroupement d'affichage dans l'écran des habilitations ; null pour un module de premier niveau.</param>
    public sealed record Module(string Code, string Label, string Aide, bool LectureSeule, bool Accordable, string[] Ecrivent, string[] Lisent, string[]? Rouvrable = null, string? Groupe = null)
    {
        public int Maximum => LectureSeule ? Lecture : Ecriture;
    }

    // Le gestionnaire de stock n'a que la logistique : il n'est pas dans « Tous ».
    private static readonly string[] Tous = Roles.All.Select(r => r.Code).Where(c => c != Roles.GestionnaireStock).ToArray();
    private static readonly string[] Direction = [Roles.Directeur, Roles.ChefProjet];
    // Les chantiers passent par leur menu : le menu Projets leur est fermé par défaut, et peut leur être rouvert.
    private static readonly string[] Chantiers = [Roles.ResponsableChantier, Roles.ChefChantier, Roles.ChefRegion];
    private static readonly string[] Ingenieurs = [Roles.IngenieurChef, Roles.Ingenieur];

    /// <summary>Modules réglables, dans l'ordre du menu. Les niveaux par défaut reproduisent les droits d'avant les habilitations.</summary>
    public static readonly IReadOnlyList<Module> Modules =
    [
        new(Projets, "Projets", "Fiches de projet, dalles et suivi du chantier. La création des projets a son module ; qui valide une étape ou signe reste fixé par la fonction de référence.", false, false, Tous.Except(Chantiers).ToArray(), [], Chantiers),
        new(Devis, "Devis", "Devis, leurs versions et leurs imports.", false, true, Policies.RolesDevis, []),
        new(Clients, "Clients et partenaires", "Fiches des clients et des partenaires.", false, true, [.. Policies.RolesCommercial, .. Ingenieurs], []),
        new(Livraisons, "Livraisons", "Bons de livraison.", false, true, Policies.RolesCommercial, []),
        new(Facturation, "Facturation", "Factures, avoirs et encaissements.", false, true, Policies.RolesCommercial, []),
        new(Tresorerie, "Trésorerie", "Encaissements, dépenses et marge, avec leurs exports.", true, true, [], Policies.RolesCommercial),
        new(Etude, "Étude", "Études des dalles : ingénieurs, pièces, fond de plan. L'affectation des ingénieurs reste aux responsables.", false, false, [Roles.Directeur, Roles.ChefProjet, Roles.IngenieurChef, Roles.Ingenieur], []),
        new(Execution, "Exécution", "Exécution des dalles : dessinateurs, dossiers EXE et MODIF, suivi par jour. L'affectation des dessinateurs reste aux responsables.", false, false, [Roles.Directeur, Roles.ChefProjet, Roles.DessinateurChef, Roles.Dessinateur], []),
        new(Chantier, "Chantier", "Suivi des dalles sur le terrain : étapes, fiches, photos et dépenses de chantier. Un chef de chantier n'y voit que les projets où il est affecté ; l'affectation reste aux responsables.", false, false, [.. Direction, .. Chantiers], []),
        new(Logistique, "Logistique", "Commandes usine et stock.", false, true, Policies.RolesLogistique, []),
        new(RepartitionIngenieurs, "Répartition des ingénieurs", "Charge des ingénieurs par projet, et affectation des ingénieurs aux projets (écriture).", false, false, [.. Direction, Roles.IngenieurChef], []),
        new(PerformanceDessinateurs, "Performance des dessinateurs", "Dalles finies et surface étudiée par dessinateur.", true, false, [], [.. Direction, Roles.DessinateurChef]),
        new(PerformanceIngenieurs, "Performance des ingénieurs", "Projets et surface suivis par ingénieur.", true, false, [], [.. Direction, Roles.IngenieurChef]),
        new(Niveaux, "Niveaux des dalles", "Liste des niveaux proposés à la création d'une dalle : ajouter, renommer, ordonner, désactiver.", false, true, [.. Direction, .. Ingenieurs], []),
        new(Parametrage, "Paramétrage", "Réglages de l'application. Les utilisateurs et les habilitations restent au directeur et au chef de projet.", false, false, [.. Direction, Roles.ResponsableLogistique], []),

        // Éléments du projet. Le niveau « lecture » ouvre les écrans de l'élément ; « écriture » permet de le créer et de le modifier.
        new(GestionProjets, "Création des projets", "Créer un projet et modifier sa fiche (client, type de construction, commercial). La suppression, le blocage et la restauration restent à la direction.", false, true, [.. Policies.RolesCommercial, .. Ingenieurs], [], null, GroupeProjet),
        new(Dalles, "Gestion des dalles", "Créer, modifier et supprimer les dalles d'un projet. Les études, l'exécution et le chantier gardent leurs modules.", false, true, [.. Policies.RolesCommercial, .. Ingenieurs], [], null, GroupeProjet),
        new(Contrats, "Contrats", "Contrats d'un projet : création, signature, annulation.", false, true, [.. Policies.RolesCommercial, .. Ingenieurs], [], null, GroupeProjet),
        new(Courriers, "Courriers", "Courriers d'un projet. Les attestations restent à la direction et à l'administratif.", false, true, [.. Policies.RolesCommercial, .. Ingenieurs], [], null, GroupeProjet),
        new(Paiements, "Paiements du projet", "Paiements et remboursements d'un projet.", false, true, Policies.RolesCommercial, Ingenieurs, null, GroupeProjet),
        new(Depenses, "Dépenses du projet", "Dépenses de dalle d'un projet. Le menu Chantier garde la saisie des dépenses de chantier.", false, true, Policies.RolesCommercial, Tous.Except(Policies.RolesCommercial).Except(Chantiers).ToArray(), null, GroupeProjet),
        new(TypesConstruction, "Types de construction", "Ajouter, renommer, ordonner, désactiver ou supprimer les types proposés sur la fiche du projet (la suppression est refusée s'ils sont utilisés).", false, true, [.. Direction, .. Ingenieurs], [], null, GroupeProjet),
        new(Forfaits, "Prix forfaitaires", "Forfait propre à un projet, et grille des forfaits des devis.", false, true, [.. Direction, Roles.ResponsableAdministratif, .. Ingenieurs], [], null, GroupeProjet),
        new(Commerciaux, "Commerciaux", "Ajouter, renommer, désactiver ou supprimer les commerciaux proposés sur la fiche du projet (la suppression est refusée s'ils portent des pièces).", false, true, [.. Direction, Roles.Administrateur, .. Ingenieurs], [], null, GroupeProjet),
    ];

    public static Module? Trouver(string code) => Modules.FirstOrDefault(m => m.Code == code);

    /// <summary>Niveau d'une fonction d'origine sur un module, avant tout réglage.</summary>
    public static int ParDefaut(string role, string module) =>
        Trouver(module) is not { } m ? Aucun : m.Ecrivent.Contains(role) ? m.Maximum : m.Lisent.Contains(role) ? Lecture : Aucun;

    /// <summary>Niveau le plus haut qu'on peut régler pour une fonction dont la référence est <paramref name="roleDeReference"/>.</summary>
    public static int Plafond(string roleDeReference, string module) =>
        Trouver(module) is not { } m ? Aucun
        : m.Accordable || m.Rouvrable?.Contains(roleDeReference) == true ? m.Maximum
        : ParDefaut(roleDeReference, module);

    /// <summary>
    /// Niveau effectif : le directeur garde tout, pour ne jamais se retrouver enfermé dehors ; sinon le niveau réglé,
    /// ramené au plafond de la fonction de référence, ou à défaut le niveau d'origine de cette fonction.
    /// </summary>
    public static int Niveau(string roleDeReference, string module, int? regle) =>
        roleDeReference == Roles.Directeur ? Trouver(module)?.Maximum ?? Aucun
        : regle is { } n ? Math.Clamp(n, Aucun, Plafond(roleDeReference, module))
        : ParDefaut(roleDeReference, module);
}
