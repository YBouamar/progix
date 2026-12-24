using System.Security.Claims;

namespace Progix.SharedKernel;

/// <summary>Accès en lecture aux clients et partenaires pour les autres modules.</summary>
public interface IPartenairesLookup
{
    Task<IReadOnlyDictionary<Guid, string>> NomsAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
    Task<IReadOnlyList<Guid>> RechercherAsync(string texte, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, PartenaireFiche>> FichesAsync(IEnumerable<Guid> ids, CancellationToken ct = default);

    /// <summary>Fiche client d'une société du groupe (cession), ou null.</summary>
    Task<PartenaireFiche?> FicheGroupeAsync(string entite, CancellationToken ct = default);

    /// <summary>Identité légale d'un client, pour les contrats et les factures.</summary>
    Task<PartenaireLegal?> LegalAsync(Guid id, CancellationToken ct = default);

    /// <summary>État civil ou identité de société, pour rédiger un contrat ou un courrier.</summary>
    Task<IReadOnlyDictionary<Guid, PartenaireIdentite>> IdentitesAsync(IEnumerable<Guid> ids, CancellationToken ct = default);

    /// <summary>
    /// Téléphone, courriel et contacts des partenaires (activité commerciale, lot 1) : le module Commercial les masque lui-même
    /// aux personnes sans le droit <see cref="Droits.ComCoordonnees"/>.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, CoordonneesPartenaire>> CoordonneesAsync(IEnumerable<Guid> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, CoordonneesPartenaire>>(new Dictionary<Guid, CoordonneesPartenaire>());

    /// <summary>
    /// Clients au sens de BUSINESS_RULES 14 (types client final et entreprise de construction, plus tout client d'un projet), non archivés,
    /// fiches « société du groupe » exclues (lot 1). <paramref name="texte"/> filtre sur le nom et la ville.
    /// </summary>
    Task<PageClients> ClientsAsync(string? texte, int page, int taille, CancellationToken ct = default) =>
        Task.FromResult(new PageClients(0, []));
}

/// <summary>Activité d'un projet (post_tension, dalles alvéolées...), telle que réglée dans le Paramétrage.</summary>
public record ActiviteResume(string Code, string Libelle, bool Actif, bool Prestation);

/// <summary>Catégorie d'articles du négoce.</summary>
public record CategorieArticleResume(Guid Id, string Libelle, bool Actif);

/// <summary>Lecture des catégories d'articles du négoce (module Négoce) : produit d'intérêt d'une liste commerciale rattaché à une catégorie.</summary>
public interface ICategoriesArticlesLookup
{
    /// <summary>Catégories, désactivées comprises, dans leur ordre.</summary>
    Task<IReadOnlyList<CategorieArticleResume>> CategoriesAsync(CancellationToken ct = default);
}

/// <summary>
/// Libellés des types de partenaire (codes du module Partenaires), pour que les autres modules renvoient un « typeLabel » sans écrire les
/// libellés en dur. Un nouveau type s'ajoute ici.
/// </summary>
public static class LibellesTypesPartenaire
{
    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        ["client_final"] = "Client final",
        ["bet"] = "BET",
        ["bct"] = "BCT",
        ["architecte"] = "Architecte",
        ["laboratoire"] = "Laboratoire",
        ["entreprise_construction"] = "Entreprise de construction",
        ["sous_traitant"] = "Sous-traitant",
        ["maitre_ouvrage"] = "Maître d'ouvrage",
    };

    /// <summary>Libellé d'un type, ou le code s'il est inconnu ; null pour un type nul.</summary>
    public static string? Libelle(string? code) => code is null ? null : Labels.GetValueOrDefault(code, code);
}

/// <summary>Coordonnées d'un partenaire, avec ses contacts.</summary>
public record CoordonneesPartenaire(Guid Id, string? Telephone, string? Email, IReadOnlyList<ContactPartenaire> Contacts);

/// <summary>Contact d'un partenaire (nom, fonction, téléphone, courriel).</summary>
public record ContactPartenaire(string Nom, string? Fonction, string? Telephone, string? Email);

/// <summary>Client résumé pour une liste.</summary>
public record ClientResume(Guid Id, string Nom, string Type, string? Ville, string? Ice);

public record PageClients(int Total, IReadOnlyList<ClientResume> Items);

public record PartenaireIdentite(Guid Id, string Nom, string Nature, string? Adresse, string? Ville, string? Telephone, string? Rc, string? Ice,
    string? Civilite, string? Nationalite, DateOnly? DateNaissance, string? LieuNaissance, string? Cin);

/// <summary>Accès en lecture aux utilisateurs pour les autres modules.</summary>
public interface IUtilisateursLookup
{
    /// <summary>Utilisateurs actifs dont la fonction a la qualité demandée (ingénieur, dessinateur, chef de chantier...), triés par nom.</summary>
    Task<IReadOnlyList<UtilisateurFiche>> ParQualiteAsync(string qualite, CancellationToken ct = default);

    /// <summary>Personnes dont la fonction a la qualité demandée, comptes désactivés compris, avec leurs dates d'arrivée et de départ.</summary>
    Task<IReadOnlyList<Presence>> PresencesParQualiteAsync(string qualite, CancellationToken ct = default);

    /// <summary>Utilisateurs actifs dont la fonction a la fonctionnalité au niveau demandé (l'accès complet compris).</summary>
    Task<IReadOnlyList<UtilisateurFiche>> AvecDroitAsync(string fonctionnalite, int niveau = Droits.Consultation, CancellationToken ct = default);

    /// <summary>Tous les comptes actifs, toutes fonctions, triés par nom, avec le libellé de leur fonction : pour taguer une personne.</summary>
    Task<IReadOnlyList<UtilisateurActif>> ActifsAsync(CancellationToken ct = default);

    /// <summary>Vérifie le mot de passe d'un utilisateur, pour les signatures.</summary>
    Task<bool> VerifierMotDePasseAsync(Guid userId, string motDePasse);

    /// <summary>Fonctions existantes (code et libellé), pour choisir qui réalise une étape d'activité.</summary>
    Task<IReadOnlyList<FonctionResume>> FonctionsAsync(CancellationToken ct = default);

    /// <summary>Société imposée de chaque personne (null : elle voit les deux) : un avis ne part pas vers un compte limité à l'autre société.</summary>
    Task<IReadOnlyDictionary<Guid, string?>> EntitesImposeesAsync(IEnumerable<Guid> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string?>>(new Dictionary<Guid, string?>());

    /// <summary>
    /// Utilisateurs actifs qui portent l'une des fonctions données (codes), triés par nom ; le rôle renvoyé est le code de la fonction.
    /// Sert à choisir le responsable d'une réclamation parmi les fonctions d'un service (décision D17).
    /// </summary>
    Task<IReadOnlyList<UtilisateurFiche>> ParFonctionsAsync(IEnumerable<string> fonctions, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<UtilisateurFiche>>([]);
}

public record FonctionResume(string Code, string Label);

public record UtilisateurFiche(Guid Id, string Nom, string Role);

/// <param name="Fonction">Libellé de la fonction, y compris une fonction créée.</param>
public record UtilisateurActif(Guid Id, string Nom, string Fonction);

/// <summary>Présence d'une personne dans l'entreprise : sert au calcul des mois travaillés.</summary>
public record Presence(Guid Id, string Nom, string Role, bool Actif, DateOnly? Arrivee, DateOnly? Depart);

/// <summary>Résumé d'un partenaire : nom, type et contact principal.</summary>
/// <param name="EntiteGroupe">Code de l'entité du groupe que représente la fiche (cession entre sociétés), sinon null.</param>
public record PartenaireFiche(Guid Id, string Nom, string Type, string? Contact, bool ExonereTva, string? EntiteGroupe = null);

/// <summary>
/// Identité légale d'un client. <c>Manques</c> liste les mentions obligatoires absentes pour facturer ou établir un contrat (ICE, registre de commerce) ;
/// l'identifiant fiscal et la patente (ITP) n'empêchent ni l'un ni l'autre. <c>Type</c> : type du partenaire (client_final, bet, sous_traitant...).
/// </summary>
/// <param name="Rc">Registre de commerce (personne morale), champ dédié ; null s'il manque.</param>
/// <param name="IdentifiantFiscal">Identifiant fiscal (personne morale), champ dédié ; null s'il manque (ouverture de compte, activité commerciale).</param>
public record PartenaireLegal(Guid Id, string Nom, string Nature, string? Identifiants, string? Adresse, bool ExonereTva, IReadOnlyList<string> Manques, string? Type = null,
    string? Rc = null, string? IdentifiantFiscal = null);

/// <summary>Accès en lecture aux devis validés pour la facturation.</summary>
public interface IDevisLookup
{
    /// <summary>Projets dont un devis en cours ou validé (ni remplacé, ni annulé) désigne cette personne comme ingénieur du devis.</summary>
    Task<IReadOnlyList<Guid>> ProjetsDeLIngenieurAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<DevisValide>> ValidesAsync(Guid projetId, CancellationToken ct = default);
    /// <summary>Projets apportés par un agent commercial : ceux dont un devis non annulé le désigne.</summary>
    Task<IReadOnlyList<Guid>> ProjetsDuCommercialAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Commandé de chaque projet (activité commerciale, lot 4) : somme des devis validés non remplacés, en HT (carnet) et TTC,
    /// date de la première validation et dalles ou zones chiffrées par ces devis (critère « concrétisée », décision D16).
    /// </summary>
    Task<IReadOnlyDictionary<Guid, CommandeProjet>> ValidesParProjetsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, CommandeProjet>>(new Dictionary<Guid, CommandeProjet>());

    /// <summary>
    /// Devis envoyé, expiré ou validé (dernière version, non annulée) qui chiffre la dalle sur une autre surface : « DEV-00001-2026 v2 », ou null.
    /// Une modification de surface impose alors une nouvelle version du devis.
    /// </summary>
    Task<string?> DevisSurAutreSurfaceAsync(Guid dalleId, decimal surface, CancellationToken ct = default);

    /// <summary>
    /// Dates de remise des projets, pour la charge des ingénieurs (décidé le 2026-12-14) : remise de chaque devis au client
    /// (envoi, ou validation pour un devis validé sans envoi) et validation de la pré-exécution. Un projet sans devis remis ni pré-exécution est absent.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, RemisesProjet>> RemisesAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, RemisesProjet>>(new Dictionary<Guid, RemisesProjet>());

    /// <summary>
    /// Devis validés depuis une date (validation à partir de <paramref name="depuis"/>), avec leur net HT et leur surface totale : base de l'estimation
    /// indicative d'une demande de devis (décidé le 2026-12-14). Seul l'état « validé » compte (un devis remplacé ou rejeté est écarté).
    /// </summary>
    Task<IReadOnlyList<DevisReference>> ValidesDepuisAsync(DateTime depuis, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<DevisReference>>([]);
}

/// <summary>Devis validé servant de référence de prix : projet, date de validation, net HT et surface totale chiffrée (m²).</summary>
public record DevisReference(Guid DevisId, Guid ProjetId, DateTime ValideLe, decimal NetHT, decimal Surface);

/// <summary>Projet créé par un autre module (validation d'une demande de devis, décidé le 2026-12-14).</summary>
/// <param name="Surface">Surface estimée : le projet naît avec une dalle (ou zone) de cette surface, pour qu'un devis puisse s'ouvrir.</param>
/// <param name="CommercialId">Commercial du projet s'il est une personne active de qualité commercial ; sinon le projet n'en a pas.</param>
/// <param name="DetailZone">Détail porté par la dalle créée (« Surface estimée de la demande DDV-... »).</param>
public record NouveauProjet(string Entite, string Libelle, Guid ClientId, string Activite, string TypeConstruction, string? Ville, string? Adresse,
    string? Description, Guid? CommercialId, decimal Surface, string DetailZone);

/// <summary>Résultat d'une création : le projet, ou le motif du refus prêt à afficher.</summary>
public record ProjetCree(Guid? Id, string? Code, string? Refus);

/// <summary>
/// Création d'un projet et affectation de ses ingénieurs depuis un autre module (demande de devis validée par le chef de projet, décidé le 2026-12-14).
/// Les droits sont vérifiés par l'appelant ; le module Projets applique ses propres règles (type, activité, client, un ingénieur par rôle).
/// </summary>
public interface IProjetsCreation
{
    Task<ProjetCree> CreerAsync(NouveauProjet projet, string par, CancellationToken ct = default);

    /// <summary>
    /// Affecte un ingénieur à l'un des deux rôles du projet : <c>ingenieur_devis</c> (devis) ou <c>ingenieur</c> (pré-exécution et exécution),
    /// lancé à la date donnée. Rend le motif d'un refus, ou null ; un ingénieur qui tient déjà ce rôle le garde (null).
    /// </summary>
    Task<string?> AffecterIngenieurAsync(Guid projetId, string fonction, Guid userId, DateOnly lancement, CancellationToken ct = default);
}

/// <summary>Devis brouillon créé par un autre module, ou motif du refus.</summary>
public record DevisCree(Guid? Id, string? Numero, string? Refus);

/// <summary>Ouverture d'un devis brouillon sur un projet (demande de devis validée, décidé le 2026-12-14) : mêmes règles qu'une création à l'écran.</summary>
public interface IDevisCreation
{
    Task<DevisCree> CreerBrouillonAsync(Guid projetId, string par, CancellationToken ct = default);
}

/// <summary>Remises d'un projet : dates de remise de ses devis au client, et date de validation de sa pré-exécution (null si elle n'est pas validée).</summary>
public record RemisesProjet(Guid ProjetId, IReadOnlyList<DateTime> DevisRemis, DateTime? PreExecutionValidee);

/// <summary>
/// Usage d'une dalle dans un module (devis, facturation...) : sert à refuser la suppression d'une dalle déjà engagée.
/// Chaque module qui référence les dalles l'implémente ; la réponse est une phrase prête à afficher, ou null si la dalle n'y figure pas.
/// </summary>
public interface IUsagesDalle
{
    /// <summary>Phrase de refus, ou null : la dalle peut être supprimée (ce module peut devoir l'en retirer, voir <see cref="RetirerAsync"/>).</summary>
    Task<string?> UsageAsync(Guid dalleId, CancellationToken ct = default);

    /// <summary>Appelée juste avant la suppression de la dalle, une fois tous les refus écartés : le module retire la dalle de ses documents encore modifiables.</summary>
    Task RetirerAsync(Guid dalleId, string par, CancellationToken ct = default) => Task.CompletedTask;
}

/// <summary>
/// Dalle extraite vers un nouveau projet (décidé le 2026-12-01) : chaque module fait suivre ce qui appartient à la dalle
/// (dépenses de la dalle en facturation). Les devis de l'ancien projet sont traités par <see cref="IUsagesDalle.RetirerAsync"/>.
/// </summary>
public interface IDeplacementDalle
{
    Task DeplacerAsync(Guid dalleId, ProjetResume nouveau, string par, CancellationToken ct = default);
}

/// <summary>
/// Ce qui empêche un ingénieur de changer l'entité d'un projet (décidé le 2026-12-01) : côté facturation, un contrat validé (signé) par le client.
/// La réponse est une phrase prête à afficher, ou null. La direction et l'administratif changent l'entité sans ces conditions.
/// </summary>
public interface IVerrouEntite
{
    Task<string?> RefusAsync(Guid projetId, CancellationToken ct = default);
}

/// <summary>
/// Engagement d'un projet dans un module (devis envoyé, facture, paiement...) : sert à refuser qu'un ingénieur supprime un projet déjà avancé.
/// La réponse est une phrase prête à afficher, ou null si le module n'a rien d'engagé sur ce projet.
/// </summary>
public interface IUsagesProjet
{
    Task<string?> UsageAsync(Guid projetId, CancellationToken ct = default);
}

/// <summary>Ce qui retient un élément paramétré dans un module : un libellé au pluriel prêt à afficher (« projets », « affaires ») et un nombre.</summary>
public record UsageReferentiel(string Libelle, int Nombre);

/// <summary>
/// Usage d'un type de construction dans un module (projets, demandes de devis...) : sert à refuser sa suppression, qu'on remplace par une désactivation.
/// Les devis portent le type de leur projet : le décompte des projets les couvre.
/// </summary>
public interface IUsagesTypeConstruction
{
    Task<IReadOnlyList<UsageReferentiel>> UsagesAsync(string code, CancellationToken ct = default);
}

/// <summary>
/// Usage d'un commercial dans un module (projets, devis, affaires, clients, demandes de devis...) : décompte montré avant sa suppression, qui est logique et n'efface rien.
/// </summary>
public interface IUsagesCommercial
{
    Task<IReadOnlyList<UsageReferentiel>> UsagesAsync(Guid commercialId, CancellationToken ct = default);
}

/// <param name="PrixNet">Prix net au m² par dalle : prix du devis moins la remise de la dalle.</param>
/// <param name="TotalTTC">Montant TTC du devis : c'est le « commandé » du reste dû.</param>
/// <summary>Commandé d'un projet : devis validés non remplacés.</summary>
public record CommandeProjet(Guid ProjetId, decimal NetHT, decimal TotalTTC, DateTime? PremiereValidation, IReadOnlyList<Guid> DallesCommandees);

public record DevisValide(Guid Id, string Numero, int Version, DateTime ValideLe, decimal NetHT, IReadOnlyDictionary<Guid, decimal> PrixNet, decimal TotalTTC = 0,
    IReadOnlyDictionary<Guid, QuantiteDevis>? Quantites = null);

/// <summary>Ligne de devis à prix libre chiffrée dans une autre unité que le m² (forfait, ml, u, h) : unité affichée et quantité du devis.</summary>
public record QuantiteDevis(string Unite, decimal Quantite);

/// <summary>Accès en lecture aux projets et à leurs dalles pour les autres modules.</summary>
public interface IProjetsLookup
{
    Task<ProjetResume?> ProjetAsync(Guid id, bool avecDalles = false, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, ProjetResume>> ProjetsAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
    /// <summary>Projets non supprimés d'un client, avec leurs dalles (fiche 360° du client).</summary>
    Task<IReadOnlyList<ProjetResume>> ParClientAsync(Guid clientId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ProjetResume>>([]);
    Task<IReadOnlyList<Guid>> RechercherAsync(string texte, CancellationToken ct = default);
    /// <summary>Projets (supprimés compris) des clients donnés, pour filtrer une liste par le nom du client (filtres des listes, 2026-12-17).</summary>
    Task<IReadOnlyCollection<Guid>> DesClientsAsync(IReadOnlyCollection<Guid> clientIds, CancellationToken ct = default) => Task.FromResult<IReadOnlyCollection<Guid>>([]);
    /// <summary>Projets non supprimés absents de la liste donnée (ceux qui ont déjà un devis), les plus récents d'abord : les devis à créer.</summary>
    Task<IReadOnlyList<ProjetSansDevis>> SansDevisAsync(IReadOnlyCollection<Guid> avecDevis, CancellationToken ct = default);
    /// <summary>Vrai si la personne suit aujourd'hui le chantier du projet : chef de chantier affecté, ou chef de région d'un chef de chantier affecté.</summary>
    Task<bool> AccesChantierAsync(Guid projetId, Guid userId, CancellationToken ct = default);
    /// <summary>
    /// Vrai si le projet concerne ce commercial (décidé le 2026-12-14) : il en est le commercial (sur le projet ou sur un de ses devis non annulés),
    /// ou son client est dans son portefeuille chez la société du projet. Sans module Projets : jamais.
    /// </summary>
    Task<bool> ConcerneCommercialAsync(Guid projetId, Guid userId, CancellationToken ct = default) => Task.FromResult(false);
    /// <summary>Vrai si la personne est l'ingénieur en charge du projet (ingénieur de réalisation de l'équipe), qui pilote les services (lot 5).</summary>
    Task<bool> IngenieurEnChargeAsync(Guid projetId, Guid userId, CancellationToken ct = default) => Task.FromResult(false);
    /// <summary>Projets d'une activité (supprimés compris), pour filtrer tableaux de bord et listes par activité.</summary>
    Task<IReadOnlyCollection<Guid>> ProjetsDeActiviteAsync(string activite, CancellationToken ct = default) => Task.FromResult<IReadOnlyCollection<Guid>>([]);
    /// <summary>Maîtrise d'œuvre du projet : bureau d'études, bureau de contrôle, architecte, laboratoire.</summary>
    Task<IReadOnlyList<Intervenant>> IntervenantsAsync(Guid projetId, CancellationToken ct = default);

    /// <summary>Clients de tous les projets non supprimés (activité commerciale, lot 1 : liste des clients au sens de BUSINESS_RULES 14).</summary>
    Task<IReadOnlyCollection<Guid>> ClientsDesProjetsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyCollection<Guid>>([]);

    /// <summary>Activités des projets (Paramétrage, « Activités et étapes »), désactivées comprises, dans leur ordre : validation du produit d'intérêt d'une liste commerciale.</summary>
    Task<IReadOnlyList<ActiviteResume>> ActivitesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ActiviteResume>>([]);

    /// <summary>Types de construction (Paramétrage), désactivés compris, dans leur ordre : demande de devis (décidé le 2026-12-14).</summary>
    Task<IReadOnlyList<TypeConstructionResume>> TypesConstructionAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TypeConstructionResume>>([]);
}

public record TypeConstructionResume(string Code, string Libelle, bool Actif);

/// <summary>
/// Projets qu'une personne peut consulter, selon ses droits et sa société : tous avec le droit Projets (ceux de son portefeuille pour un commercial limité) ;
/// avec le seul droit Chantier, tous aussi, sauf pour une personne limitée à ses affectations, qui n'a que ses chantiers.
/// </summary>
public interface IProjetsConsultables
{
    /// <summary>Parmi ces projets, ceux que la personne peut consulter, supprimés exclus.</summary>
    Task<IReadOnlySet<Guid>> ParmiAsync(ClaimsPrincipal user, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Projets consultables et non supprimés dont le code ou le libellé contient le texte, les plus récents d'abord.</summary>
    Task<IReadOnlyList<ProjetChoix>> ChercherAsync(ClaimsPrincipal user, string? texte, int max, CancellationToken ct = default);
}

public record ProjetChoix(Guid Id, string Code, string Libelle);

public record Intervenant(string Role, string RoleLabel, Guid PartenaireId);

/// <summary>Client tenu par un commercial chez une société : partenaire de la fiche dont il est titulaire (portefeuille, activité commerciale).</summary>
public record ClientDuPortefeuille(Guid PartenaireId, string Entite);

/// <summary>
/// Portefeuille d'un commercial, lu dans le module Commercial (fiches rattachées à un partenaire dont il est titulaire chez une société).
/// Sert au périmètre des projets d'un technico-commercial (décidé le 2026-12-14).
/// </summary>
public interface IPortefeuilleCommercial
{
    Task<IReadOnlyList<ClientDuPortefeuille>> ClientsAsync(Guid commercialId, CancellationToken ct = default);
}

/// <param name="Dalles">Nombre de dalles du projet : un devis ne se crée qu'avec au moins une dalle.</param>
public record ProjetSansDevis(Guid Id, string Code, string Libelle, string Entite, Guid ClientId, Guid? CommercialId, string? CommercialNom, int Dalles, decimal Surface, DateTime Cree);

/// <summary>
/// Type de fichier géré par un module : qui peut déposer, sur quelle cible, dans quelles catégories.
/// Le module Fichiers interroge le contexte correspondant avant chaque dépôt.
/// </summary>
public interface IContexteFichiers
{
    string Contexte { get; }

    /// <summary>Catégories acceptées. Vide : le contexte n'a pas de catégorie.</summary>
    IReadOnlyList<string> Categories { get; }

    bool PeutDeposer(ClaimsPrincipal user);

    /// <summary>Faux : pour cette personne, la cible et ses fichiers n'existent pas (404). Par défaut, seule la société de la cible peut les cacher.</summary>
    Task<bool> VisibleAsync(ClaimsPrincipal user, Guid cibleId, CancellationToken ct = default) => Task.FromResult(true);

    /// <summary>Appelée avant de lister les fichiers d'une cible, pour terminer un déplacement interrompu. Par défaut : rien.</summary>
    Task AvantLectureAsync(Guid cibleId, CancellationToken ct = default) => Task.CompletedTask;

    /// <summary>Vrai si seules les images sont acceptées (photos de chantier).</summary>
    bool ImagesSeulement => false;

    /// <summary>Motif de refus d'après la nature du fichier, ou null : par défaut, tout fichier est accepté.</summary>
    string? RefusFichier(string nom, string? contentType) => null;

    /// <summary>Motif de refus pour cette cible et cette catégorie, ou null si le dépôt et la suppression sont possibles.</summary>
    Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default);

    /// <summary>Même contrôle pour une personne donnée, quand le dépôt est réservé à certaines personnes de la cible. Par défaut : le contrôle général.</summary>
    Task<string?> RefusPourAsync(ClaimsPrincipal user, Guid cibleId, string? categorie, CancellationToken ct = default) => RefusAsync(cibleId, categorie, ct);

    /// <summary>Famille de la cible pour un projet : sa société se lit par <see cref="IProjetsLookup"/>.</summary>
    const string FamilleProjet = "projets";

    /// <summary>
    /// Rattachement de la cible, pour retrouver sa société (comptes limités à une société, décidé le 2026-12-12) :
    /// <see cref="FamilleProjet"/> si la cible est un projet, sinon la famille <see cref="IEntitesPieces"/> qui connaît la cible
    /// (« devis », « dalles », « encaissements »...). Null : la cible ne porte pas de société, le fichier reste visible de tous.
    /// </summary>
    string? FamillePiece => null;

    /// <summary>
    /// Projet auquel appartient la cible (le projet, une de ses dalles, une étape ou une pièce d'une dalle), ou null si la cible n'est pas
    /// une pièce de projet. Un commercial limité à son portefeuille ne lit que les fichiers des projets qui le concernent et n'en dépose ni
    /// n'en supprime aucun (décidé le 2026-12-14).
    /// </summary>
    Task<Guid?> ProjetAsync(Guid cibleId, CancellationToken ct = default) => Task.FromResult<Guid?>(null);
}

/// <summary>Accès en lecture aux fichiers déposés pour les autres modules.</summary>
public interface IFichiersLookup
{
    /// <summary>Catégories ayant au moins un fichier pour cette cible.</summary>
    Task<IReadOnlyList<string>> CategoriesAsync(string contexte, Guid cibleId, CancellationToken ct = default);
    Task<int> NombreAsync(string contexte, Guid cibleId, CancellationToken ct = default);

    /// <summary>Nombre de fichiers de plusieurs cibles, pour une liste ; une cible sans fichier est absente.</summary>
    Task<IReadOnlyDictionary<Guid, int>> NombresAsync(string contexte, IReadOnlyCollection<Guid> cibleIds, CancellationToken ct = default);

    /// <summary>Empreinte des fichiers de plusieurs cibles : elle change dès qu'un fichier est ajouté ou retiré. Une cible sans fichier est absente.</summary>
    Task<IReadOnlyDictionary<Guid, EmpreinteFichiers>> EmpreintesAsync(string contexte, IReadOnlyCollection<Guid> cibleIds, CancellationToken ct = default);

    /// <summary>Fichiers complets de plusieurs cibles, dans l'ordre de leur dépôt. Les droits sont vérifiés par l'appelant.</summary>
    Task<IReadOnlyList<FichierJoint>> JointsAsync(string contexte, IReadOnlyCollection<Guid> cibleIds, CancellationToken ct = default);
}

public record FichierJoint(Guid Id, Guid CibleId, string Nom, long Taille, string ContentType);

/// <summary>
/// Contextes dont les fichiers appartiennent à quelques personnes : leurs dépôts ne s'annoncent pas à tous les écrans, leur contenu n'est gardé
/// par aucun navigateur, et un dépôt commencé se vérifie de nouveau à chaque morceau.
/// </summary>
public static class ContextesReserves
{
    public const string Messagerie = "messagerie";
    private static readonly string[] Tous = [Messagerie];
    public static bool Contient(string contexte) => Tous.Contains(contexte);
}

/// <summary>Donnée réservée à quelques personnes : son enregistrement n'est pas annoncé à tous les écrans.</summary>
public interface IDonneeReservee
{
    bool Reservee { get; }
}

/// <param name="Cle">Identifie l'ensemble exact des fichiers (64 caractères).</param>
/// <param name="DernierLe">Dernier dépôt, et son auteur.</param>
public record EmpreinteFichiers(string Cle, IReadOnlySet<string> Categories, DateTime DernierLe, string DernierPar);

/// <summary>Contenu des fichiers pour les autres modules : lire une pièce déposée, déposer une pièce produite par l'application.</summary>
public interface IFichiersContenu
{
    /// <summary>Fichiers complets et non supprimés d'une cible, les plus récents d'abord.</summary>
    Task<IReadOnlyList<FichierResume>> ListerAsync(string contexte, Guid cibleId, string? categorie, CancellationToken ct = default);

    /// <summary>Contenu d'un fichier, copié en mémoire, ou null s'il n'existe pas dans ce contexte.</summary>
    Task<(FichierResume Fichier, MemoryStream Contenu)?> LireAsync(string contexte, Guid id, CancellationToken ct = default);

    /// <summary>Dépose un fichier produit par l'application, au nom de la personne qui l'a demandé. Les droits sont vérifiés par l'appelant.</summary>
    Task<FichierResume> DeposerAsync(string contexte, Guid cibleId, string? categorie, string nom, string contentType, MemoryStream contenu, ClaimsPrincipal par, CancellationToken ct = default);

    /// <summary>
    /// Rattache tous les fichiers d'une cible à une autre, dépôts en cours compris, sans copier leur contenu. Rejouable : sans fichier restant, elle ne fait rien.
    /// Les droits sont vérifiés par l'appelant.
    /// </summary>
    Task DeplacerAsync(string contexte, Guid cibleId, string nouveauContexte, Guid nouvelleCibleId, CancellationToken ct = default);

    /// <summary>
    /// Efface pour de bon les fichiers d'une cible, noms et contenus, sans la conservation d'un mois. Rejouable : si le stockage ne répond pas,
    /// les noms sont déjà effacés et la purge de la nuit efface les contenus.
    /// </summary>
    Task EffacerAsync(string contexte, Guid cibleId);
}

public record FichierResume(Guid Id, Guid CibleId, string? Categorie, string Nom, long Taille, DateTime Date);

/// <summary>
/// Réaffectation d'un projet à une autre entité : chaque module renumérote ses documents dans la séquence de la nouvelle entité.
/// </summary>
public interface IReaffectationEntite
{
    /// <param name="projet">Le projet après réaffectation, avec son nouveau code et les nouvelles références de ses dalles.</param>
    Task ReaffecterAsync(ProjetResume projet, string ancienneEntite, string par, CancellationToken ct = default);
}

/// <summary>Changements de statut d'un projet déclenchés par les autres modules.</summary>
public interface IProjetsStatut
{
    /// <summary>Un projet « Créé » passe « En étude » à la validation d'un devis.</summary>
    Task PasserEnEtudeAsync(Guid projetId, CancellationToken ct = default);

    /// <summary>Un projet « En étude » revient à « Créé » quand il n'a plus aucun devis validé.</summary>
    Task RevenirCreeAsync(Guid projetId, CancellationToken ct = default);

    /// <summary>
    /// Un contrat vient d'être établi ou annulé (décidé le 2026-12-22) : le projet est « En réalisation » tant qu'il a un contrat non annulé
    /// ou un coffrage reçu ; sinon il retrouve « En étude » ou « Créé ». Un projet terminé ne bouge pas.
    /// </summary>
    Task ContratsModifiesAsync(Guid projetId, CancellationToken ct = default);

    /// <summary>
    /// Reprise au démarrage, rejouable : les projets donnés, qui ont un contrat non annulé, passent « En réalisation » s'ils étaient « Créé » ou « En étude ».
    /// Un projet terminé reste terminé.
    /// </summary>
    Task ReprendreContratsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default);

    /// <summary>
    /// Surface d'une dalle modifiée depuis un devis en brouillon : la dalle reste la seule source de la surface.
    /// Renvoie le motif de refus (projet supprimé, surface invalide, dalle chiffrée dans un autre devis émis), ou null si la surface est enregistrée.
    /// </summary>
    Task<string?> ModifierSurfaceDalleAsync(Guid projetId, Guid dalleId, decimal surface, CancellationToken ct = default);

    /// <summary>Reprise : le commercial choisi jusqu'ici sur un devis devient celui du projet, si le projet n'en a pas encore.</summary>
    Task DefinirCommercialSiAbsentAsync(Guid projetId, Guid commercialId, string commercialNom, CancellationToken ct = default);

    /// <summary>
    /// Commercial d'un projet aligné sur celui de l'affaire liée (décision D2, lot 1). Contrairement à la reprise ci-dessus, agit à chaque appel ;
    /// renvoie le motif de refus (projet supprimé, personne sans la qualité commercial) ou null.
    /// </summary>
    Task<string?> DefinirCommercialAsync(Guid projetId, Guid commercialId, string commercialNom, CancellationToken ct = default) => Task.FromResult<string?>(null);

    /// <summary>
    /// Ingénieur du devis du projet (rôle « ingénieur du devis » de l'équipe, affectation active), ou null. Décidé le 2026-12-14 :
    /// le projet est la source de vérité, un nouveau devis le reprend d'office.
    /// </summary>
    Task<PersonneAffectee?> IngenieurDevisAsync(Guid projetId, CancellationToken ct = default) => Task.FromResult<PersonneAffectee?>(null);

    /// <summary>
    /// Ingénieur choisi sur un devis (décidé le 2026-12-14) : il devient l'ingénieur du devis du projet, dont l'affectation précédente est close
    /// (lancement : aujourd'hui) ; null retire l'ingénieur du devis du projet. Sans effet sur un projet supprimé ou déjà réglé ainsi.
    /// </summary>
    Task DefinirIngenieurDevisAsync(Guid projetId, Guid? userId, string? nom, CancellationToken ct = default) => Task.CompletedTask;

    /// <summary>
    /// Reprise (décidée le 2026-12-14) : l'ingénieur choisi jusqu'ici sur un devis devient l'ingénieur du devis du projet, si le projet
    /// n'a jamais eu d'ingénieur du devis (ni actif ni dans l'historique) : la reprise peut tourner à chaque démarrage.
    /// </summary>
    Task DefinirIngenieurDevisSiAbsentAsync(Guid projetId, Guid userId, string nom, DateOnly debut, CancellationToken ct = default) => Task.CompletedTask;
}

/// <summary>
/// Demande du planning dont vient un projet, tenue par le module Projets (décidé le 2026-12-23) : le module Devis la prévient de l'envoi d'un devis
/// et lui demande l'ingénieur à proposer. Sans demande liée, rien ne se passe.
/// </summary>
public interface IDemandesPlanning
{
    /// <summary>Un devis du projet vient d'être envoyé : la demande en cours passe à « Envoyée ». Une demande annulée ou déjà envoyée ne bouge pas.</summary>
    Task DevisEnvoyeAsync(Guid projetId, string par, CancellationToken ct = default);

    /// <summary>Ingénieurs de la demande, dans l'ordre de leur affectation : le premier encore actif est proposé comme ingénieur du premier devis.</summary>
    Task<IReadOnlyList<Guid>> IngenieursAsync(Guid projetId, CancellationToken ct = default);
}

/// <summary>Ce que le planning montre d'une demande de devis : ces informations restent tenues par le module Commercial.</summary>
/// <param name="Note">Note du commercial, montrée comme description.</param>
public record DemandeDevisPlanning(Guid Id, string Code, string Entite, string Libelle, string Client, string? Ville, string? Note,
    Guid CommercialId, string CommercialNom, Guid CreeParId, string CreePar, DateTime CreeLe);

/// <summary>
/// Demandes de devis dans le planning (décidé le 2026-12-23), tenu par le module Projets : une seule liste pour les deux origines, une ligne au plus par
/// demande de devis. Le module Commercial signale chaque étape ; chaque appel est rejouable sans doublon.
/// </summary>
public interface IPlanningDemandesDevis
{
    /// <summary>Contexte des plans d'une demande de devis : ils gardent leur circuit, le planning les lit sans les copier.</summary>
    const string ContexteFichiers = "commercial_demande_devis";

    /// <summary>Demande de devis en attente de décision : sa ligne est créée « À affecter », ou mise à jour.</summary>
    Task EnregistrerAsync(DemandeDevisPlanning demande, CancellationToken ct = default);

    /// <summary>Demande de devis validée : la ligne reçoit le projet, l'ingénieur du devis et la date limite, et passe « En cours ».</summary>
    Task ValiderAsync(DemandeDevisPlanning demande, Guid projetId, PersonneAffectee ingenieurDevis, DateOnly? dateLimite, string par, CancellationToken ct = default);

    /// <summary>Demande de devis annulée : sa ligne l'est aussi, avec le même motif.</summary>
    Task AnnulerAsync(DemandeDevisPlanning demande, string motif, string par, CancellationToken ct = default);
}

/// <summary>Lecture des demandes de devis (module Commercial) : le planning relit leurs informations au lieu de se fier à sa copie.</summary>
public interface IDemandesDevisLookup
{
    Task<IReadOnlyDictionary<Guid, DemandeDevisPlanning>> DemandesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
}

/// <summary>Personne affectée à un rôle.</summary>
public record PersonneAffectee(Guid Id, string Nom);

/// <summary>
/// Ingénieur du devis du projet changé dans l'équipe (décidé le 2026-12-14) : le module Devis le reporte sur les devis en brouillon du projet.
/// Un devis émis (envoyé, validé, expiré...) garde l'ingénieur qui l'a établi.
/// </summary>
public interface ISynchroIngenieurDevis
{
    Task AppliquerAsync(Guid projetId, Guid? userId, string? nom, CancellationToken ct = default);
}

/// <param name="CommercialId">Agent commercial du projet, choisi sur le projet ; les devis le reprennent.</param>
/// <param name="ChantierCommence">Réception du coffrage faite sur au moins une dalle (post-tension ; toujours faux pour les autres activités, suivies par leurs propres étapes).</param>
public record ProjetResume(Guid Id, string Code, string Libelle, string Entite, Guid ClientId, string TypeConstruction,
    bool Supprime, IReadOnlyList<DalleResume> Dalles, bool Bloque = false, string? Ville = null,
    Guid? CommercialId = null, string? CommercialNom = null, string? TypeLabel = null, decimal? ForfaitPropre = null, decimal? ForfaitType = null, string? Statut = null,
    string Activite = "post_tension", string? ActiviteLibelle = null, bool Prestation = false, bool ChantierCommence = false)
{
    /// <summary>Projet d'une activité hors post-tension (lot 4 BECOMAR) : son devis a un prix au m² saisi par zone, sans données ADAPT.</summary>
    public bool HorsPostTension => Activite != "post_tension";

    /// <summary>
    /// Projet lancé : son chantier a commencé, ou il est terminé. Un devis peut encore s'y ajouter, en variante, et être validé par le client.
    /// Le statut « En réalisation » ne suffit pas : un contrat le donne avant tout chantier (2026-12-22).
    /// </summary>
    public bool Lance => ChantierCommence || Statut is "termine";

    /// <summary>Forfait imposé au devis (DH/m²) : celui du projet, sinon celui de son type de construction ; null si la grille par surface s'applique.</summary>
    public decimal? ForfaitImpose => ForfaitPropre is > 0 ? ForfaitPropre : ForfaitType is > 0 ? ForfaitType : null;
}

/// <param name="Conforme">Avis de conformité d'une dalle réalisée : vrai, faux, ou null tant qu'il n'est pas donné.</param>
/// <param name="SurfaceCommande">Surface totale saisie sur la commande usine : celle du bon de livraison et de la facture.</param>
/// <param name="DoublerAncrages">Case « Doubler les ancrages » de la dalle (décidé le 2026-12-17) : les ancrages lus ou proposés valent 2 par tendon au lieu de 1.</param>
/// <param name="AdaptPreExecution">Exports ADAPT de la pré-exécution, distincts de ceux du devis (ancrages selon la case « Doubler les ancrages »).</param>
public record DalleResume(Guid Id, string Reference, string Emplacement, decimal Surface, int EtapesFaites = 0, bool? Conforme = null,
    AdaptResume? Adapt = null, decimal? SurfaceCommande = null, bool DoublerAncrages = false,
    AdaptResume? AdaptPreExecution = null);

/// <summary>
/// Ancrages par tendon (décidé le 2026-12-17, retour de l'équipe) : 1 par défaut ; 2 sur une dalle dont la case « Doubler les ancrages » est cochée.
/// La case s'applique partout où l'on propose un nombre d'ancrages : lecture des exports ADAPT (devis et pré-exécution),
/// aperçu des plans de câblage et import d'un fichier de tendons sans colonne d'ancrages.
/// </summary>
public static class AncragesDalle
{
    public static int ParTendon(bool doubler) => doubler ? 2 : 1;
}

/// <summary>
/// Écarts entre le devis validé et la pré-exécution d'un projet (décidé le 2026-12-17), tenus par le module Devis.
/// Le module Projets le prévient quand une dalle change (surface, ancrages, exports ADAPT) : les écarts sont relevés, les hausses de prix signalées.
/// </summary>
public interface IControleEcarts
{
    Task SynchroniserAsync(Guid projetId, CancellationToken ct = default);
}

/// <summary>
/// État de la pré-exécution d'un projet, tenu par le module Devis (décidé le 2026-12-17) :
/// le module Projets refuse le dépôt d'exports ADAPT de pré-exécution quand elle est validée.
/// </summary>
public interface IEtatPreExecution
{
    /// <summary>Vrai quand la pré-exécution du projet existe et est validée (figée jusqu'à sa réouverture).</summary>
    Task<bool> EstValideeAsync(Guid projetId, CancellationToken ct = default);
}

/// <summary>Données ADAPT d'une dalle, telles qu'un devis les reprend.</summary>
/// <param name="AvecPt">PTTotal lu : ratio actif et câbles connus. Les deux exports peuvent arriver séparément.</param>
/// <param name="AvecRebar">RebarTotal lu : ratio passif connu.</param>
/// <param name="SurfaceLue">Surface du plancher lue dans le PTTotal, telle que dans le fichier ; null sans PTTotal.</param>
public record AdaptResume(decimal RatioActif, decimal RatioPassif, IReadOnlyList<SystemeAdaptResume> Systemes, bool AvecPt = true, bool AvecRebar = true, decimal? SurfaceLue = null);

/// <summary>Surfaces lues dans les exports ADAPT (décidé le 2026-12-22) : toute surface reprise d'un fichier est arrondie au m² entier.</summary>
public static class SurfaceAdapt
{
    /// <summary>Moitié vers le haut : 544,05 donne 544 ; 544,50 et 544,56 donnent 545.</summary>
    public static decimal Reprise(decimal lue) => Math.Round(lue, 0, MidpointRounding.AwayFromZero);

    /// <summary>Même surface : celle du fichier arrondie, ou celle du fichier à deux décimales pour une dalle d'avant l'arrondi.</summary>
    public static bool Meme(decimal surface, decimal lue) => surface == Reprise(lue) || surface == Math.Round(lue, 2);
}

/// <param name="Ancrages">Nombre de câbles du type d'ancrage.</param>
/// <param name="Gaine">Cumul de Tendon/Duct Length, en mètres.</param>
public record SystemeAdaptResume(int Torons, int Ancrages, decimal Gaine);

/// <summary>
/// Vérification publique d'un document signé, atteinte par son QR code. Chaque module qui signe des documents
/// en fournit une implémentation ; le jeton est aléatoire et propre au document.
/// </summary>
public interface IVerificationDocuments
{
    Task<DocumentVerifie?> TrouverAsync(string jeton, CancellationToken ct = default);
}

/// <param name="Annule">Mention à afficher si le document n'a plus de valeur, sinon null.</param>
public record DocumentVerifie(string Type, string Numero, string Entite, IReadOnlyList<KeyValuePair<string, string>> Lignes, string SignePar, DateTime? SigneLe, string? Annule);

/// <summary>Contenu d'un devis pour son impression : le module Devis le fournit, le PDF est mis en page ailleurs.</summary>
public interface IDevisDocuments
{
    /// <summary>Contexte de fichiers des documents joints à un devis (plans de principe).</summary>
    public const string ContexteDocuments = "plan_principe";

    /// <summary>Contexte de fichiers du devis signé et cacheté par le client, déposé après la validation.</summary>
    public const string ContexteSigne = "devis_signe";

    /// <summary>« Dossier Phase Devis » : documents de travail internes du devis, jamais envoyés au client ni mis dans le dossier ZIP.</summary>
    public const string ContexteTravail = "devis_travail";

    Task<DevisDocument?> DocumentAsync(Guid id, CancellationToken ct = default);
}

public record DevisDocument(Guid Id, string Numero, int Version, string Entite, Guid ProjetId, string Etat, string EtatLabel, DateOnly DateDevis, DateOnly Echeance,
    string? Commercial, IReadOnlyList<DevisDocumentLigne> Lignes, decimal SurfaceTotale, decimal TotalHT, decimal RemiseM2, decimal RemiseTotale, decimal NetHT,
    bool ExonereTva, decimal Tva, decimal TotalTTC, IReadOnlyList<KeyValuePair<string, decimal>> Echeances, string? Modalites, string? SignePar, DateTime? SigneLe, string? Jeton, decimal? RatioPassifSaisi = null,
    string? Activite = null, string RemiseType = "m2", decimal RemiseValeur = 0, bool AncienCalcul = false)
{
    /// <summary>Remise unique retirée du total : devis à prix libre (autre activité), ou émis avant la remise par dalle.</summary>
    public bool RemiseUnique => AncienCalcul || Activite is not null;

    /// <summary>Remise par dalle à montrer ligne par ligne (2026-12-24) : au moins une dalle remisée.</summary>
    public bool RemiseParDalle => !RemiseUnique && Lignes.Any(l => l.RemiseM2 > 0);

    /// <summary>
    /// Ratio passif moyen calculé, pondéré par la surface, sur les seules dalles des étages communs. Le ratio d'une dalle est
    /// celui saisi pour l'offre, sinon celui d'ADAPT (RebarTotal).
    /// </summary>
    public decimal RatioPassifMoyen => Lignes.Where(l => l.EtageCommun).ToList() is var c && c.Sum(l => l.Surface) is > 0 and var s
        ? c.Sum(l => (l.RatioPassifMoyen ?? l.RatioPassif) * l.Surface) / s : 0;

    /// <summary>Ratio passif des conditions de l'offre : celui saisi s'il existe, sinon le ratio moyen calculé (0 : rien à afficher).</summary>
    public decimal RatioPassifAffiche => RatioPassifSaisi is > 0 ? RatioPassifSaisi.Value : RatioPassifMoyen;

    /// <summary>
    /// Ratios passifs des conditions de l'offre (décidé le 2026-12-01) : le ratio moyen des étages communs (saisi pour le devis, sinon calculé),
    /// puis chaque dalle retirée des étages communs avec son propre ratio (celui saisi pour l'offre, sinon celui d'ADAPT),
    /// désignée par son libellé (emplacement), ou sa référence si elle n'en a pas. Commun vaut 0 sans étage commun.
    /// </summary>
    public (decimal Commun, IReadOnlyList<(string Libelle, decimal Ratio)> Exceptions) RatiosPassifsOffre =>
        (Lignes.Any(l => l.EtageCommun) ? Math.Round(RatioPassifAffiche, 2) : 0,
         Lignes.Where(l => !l.EtageCommun)
            .Select(l => (string.IsNullOrWhiteSpace(l.Emplacement) ? l.Reference : l.Emplacement, Math.Round(l.RatioPassifMoyen ?? l.RatioPassif, 2))).ToList());
}

/// <param name="RatioPassifMoyen">Ratio passif saisi pour la dalle dans l'offre ; null : celui d'ADAPT.</param>
/// <param name="EtageCommun">La dalle entre dans le ratio passif moyen ; sinon elle est annoncée à part.</param>
/// <param name="MontantHT">Montant avant remise.</param>
/// <param name="RemiseM2">Remise de la dalle en DH/m² ; PrixNet et MontantNet en tiennent compte.</param>
public record DevisDocumentLigne(string Reference, string Emplacement, decimal Surface, decimal RatioActif, decimal RatioPassif, decimal PrixM2, decimal MontantHT, decimal? RatioPassifMoyen = null, bool EtageCommun = true,
    string Unite = "m²", decimal? Quantite = null,
    decimal RemiseM2 = 0, decimal PrixNet = 0, decimal MontantNet = 0);

/// <summary>Fiches de chantier d'une dalle (auto-contrôle, mise en tension, injection), prêtes à imprimer.</summary>
public interface IFichesChantier
{
    Task<FicheChantier?> FicheAsync(Guid dalleId, string type, CancellationToken ct = default);
}

/// <param name="Figee">Vrai une fois l'étape validée : la fiche ne change plus et peut être signée.</param>
/// <param name="Lignes">Lignes du tableau ; une ligne d'une seule cellule est un titre de section.</param>
public record FicheChantier(string Type, string Titre, Guid DalleId, Guid ProjetId, string Reference, string Emplacement, int Etape, bool Figee, string? FaitPar, DateTime? FaitLe,
    string? Remarque, IReadOnlyList<KeyValuePair<string, string>> Entete, IReadOnlyList<string> Colonnes, IReadOnlyList<IReadOnlyList<string>> Lignes,
    IReadOnlyList<KeyValuePair<string, string>> Synthese, string? ClientNom, string? ClientSignature, string DroitSignature);

/// <summary>Contrats d'un projet, tenus par le module Facturation : ils font passer le projet « En réalisation » (décidé le 2026-12-22).</summary>
public interface IContratsProjet
{
    /// <summary>Vrai si le projet a au moins un contrat non annulé.</summary>
    Task<bool> ActifAsync(Guid projetId, CancellationToken ct = default);
}

/// <summary>
/// Bordereaux d'envoi des plans au bureau de contrôle, tenus par le module Facturation (courriers BRD) :
/// le module Projets en déclare l'envoi dalle par dalle (décidé le 2026-12-22).
/// </summary>
public interface IBordereauxBct
{
    /// <summary>Bordereaux des projets donnés, annulés compris, du plus ancien au plus récent.</summary>
    Task<IReadOnlyList<BordereauBct>> ParProjetsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default);

    Task<BordereauBct?> TrouverAsync(Guid id, CancellationToken ct = default);
}

public record BordereauBct(Guid Id, Guid ProjetId, string Numero, DateOnly Date, bool Signe, bool Annule, IReadOnlyList<PlanBordereau> Plans);

/// <param name="Reference">Référence de la dalle à l'émission : sa dernière lettre est la version des plans annoncée.</param>
public record PlanBordereau(Guid DalleId, string Reference)
{
    public char? Lettre => Reference.Length > 0 ? Reference[^1] : null;
}

/// <summary>
/// Circuit du bureau de contrôle, tenu par le module Projets (décidé le 2026-12-22) : qui établit un bordereau pour quelles dalles,
/// et ce que devient l'envoi d'un bordereau annulé.
/// </summary>
public interface ICircuitBct
{
    /// <summary>Dalles du projet pour lesquelles la personne peut établir un bordereau maintenant : droit sur la dalle, et dalle encore à envoyer.</summary>
    Task<IReadOnlySet<Guid>> DallesPermisesAsync(ClaimsPrincipal user, Guid projetId, CancellationToken ct = default);

    /// <summary>Droit d'établir ou de signer un bordereau pour ces dalles : motif du refus, ou null. Sans dalle, il faut une fonction qui les a toutes.</summary>
    Task<string?> RefusDroitAsync(ClaimsPrincipal user, IReadOnlyCollection<Guid> dalleIds, CancellationToken ct = default);

    /// <summary>Dalle déjà validée, ou en attente de réponse : motif du refus d'un nouveau bordereau, ou null.</summary>
    Task<string?> RefusNouveauAsync(IReadOnlyCollection<Guid> dalleIds, CancellationToken ct = default);

    /// <summary>
    /// Bordereau sur le point d'être annulé : ses envois sans réponse sont annulés avec lui. Un bordereau qui a reçu une réponse ne s'annule plus :
    /// motif du refus, ou null.
    /// </summary>
    Task<string?> AnnulerBordereauAsync(Guid bordereauId, string motif, string par, CancellationToken ct = default);
}

/// <summary>Factures non soldées d'un projet, pour le rappel de paiement avant l'injection.</summary>
public interface IEncoursProjet
{
    Task<EncoursProjet> EncoursAsync(Guid projetId, CancellationToken ct = default);
}

/// <param name="Factures">Nombre de factures non soldées.</param>
/// <param name="Echues">Parmi elles, celles dont l'échéance est passée.</param>
public record EncoursProjet(int Factures, int Echues, decimal Reste, decimal ResteEchu);

/// <summary>
/// Courriels d'information envoyés aux directeurs (étapes clés du chantier, nouveaux paiements).
/// L'envoi se fait en arrière-plan : une panne de messagerie ne bloque jamais l'action qui l'a déclenché.
/// </summary>
public interface INotificationsDirection
{
    /// <param name="lien">Chemin dans PROGIX à ouvrir depuis le courriel, par exemple /projets/{id}.</param>
    Task SignalerAsync(string sujet, string titre, IReadOnlyList<KeyValuePair<string, string>> lignes, string? lien, CancellationToken ct = default);
}

/// <summary>
/// Types d'ancrage (systèmes) existants : S1, S2, S3, S4, S7, S9, S12, S15. Le nombre est celui des torons du système.
/// Seuls ces types se saisissent sur un devis ou une commande usine ; un type déjà enregistré sur un document reste accepté.
/// </summary>
public static class SystemesAncrage
{
    public static readonly IReadOnlyList<int> Torons = [1, 2, 3, 4, 7, 9, 12, 15];

    public static bool Existe(int torons) => Torons.Contains(torons);

    /// <summary>Liste lisible pour les messages : « S1, S2, S3, S4, S7, S9, S12, S15 ».</summary>
    public static string Liste => string.Join(", ", Torons.Select(t => $"S{t}"));
}

/// <summary>Entités émettrices des documents.</summary>
public static class Entites
{
    public const string Apt = "APT";
    public const string Bbr = "BBR";

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [Apt] = "Africa PT / MK4",
        [Bbr] = "BECOMAR",
    };
}

/// <summary>Modèle de couleur proposé pour l'identité d'une société (décidé le 2026-12-14) : couleur foncée (texte, contour, liseré) et couleur claire (fond).</summary>
public sealed record ThemeEntite(string Code, string Nom, string Fonce, string Clair);

/// <summary>
/// Liste fermée des modèles de couleur d'une société, choisie dans sa fiche (Paramétrage › Sociétés). Seule source :
/// l'écran la lit par <c>GET /api/entites/themes</c>, les PDF la liront ici.
/// </summary>
public static class ThemesEntite
{
    public static readonly IReadOnlyList<ThemeEntite> Modeles =
    [
        new("ocean", "Océan", "#0b4f7c", "#e3f0f8"),
        new("emeraude", "Émeraude", "#0f6b4a", "#e2f3ec"),
        new("bordeaux", "Bordeaux", "#7d1d3a", "#f7e4ea"),
        new("graphite", "Graphite", "#2f3542", "#e9ebef"),
        new("cuivre", "Cuivre", "#9a4a12", "#fbeadd"),
        new("indigo", "Indigo", "#3b3a99", "#e9e8f8"),
    ];

    /// <summary>Modèle de départ d'une société : Océan pour Africa PT / MK4, Graphite pour BECOMAR (Bordeaux jusqu'au 2026-12-14).</summary>
    public static string DefautPour(string entite) => entite == Entites.Bbr ? "graphite" : "ocean";

    public static bool Existe(string? code) => code is not null && Modeles.Any(m => m.Code == code);

    /// <summary>Le modèle d'un code ; un code inconnu (ou absent) retombe sur le modèle de départ de la société.</summary>
    public static ThemeEntite Pour(string? code, string entite) =>
        Modeles.FirstOrDefault(m => m.Code == code) ?? Modeles.First(m => m.Code == DefautPour(entite));
}

/// <summary>Couleur de chaque société, tenue dans sa fiche (module Facturation), pour les autres modules (PDF, courriels).</summary>
public interface IThemesEntites
{
    Task<ThemeEntite> ThemeAsync(string entite, CancellationToken ct = default);
}

public static class ClaimsExtensions
{
    public static Guid UserId(this ClaimsPrincipal u) => Guid.Parse(u.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public static string UserName(this ClaimsPrincipal u) => u.FindFirstValue(ClaimTypes.Name) ?? "";
    public static string RoleLabel(this ClaimsPrincipal u) => Roles.Find(u.FindFirstValue(ClaimTypes.Role) ?? "")?.Label ?? "";
}

/// <summary>
/// Numérotation des devis, partagée entre la post-tension et les ventes directes : une seule série DEV par entité et par an.
/// </summary>
public interface INumerotationDevis
{
    /// <summary>Prochain numéro, de la forme DEV-00001-2026.</summary>
    Task<string> ProchainAsync(string entite, int annee, CancellationToken ct = default);
}

/// <summary>
/// Numérotation des livraisons, factures et avoirs, partagée entre la post-tension et les ventes directes :
/// une seule série par entité et par an pour chaque type.
/// </summary>
public interface INumerotationFacturation
{
    /// <param name="type">Un des types de <see cref="TypesNumero"/>.</param>
    Task<string> ProchainAsync(string type, string entite, int annee, CancellationToken ct = default);
}

public static class TypesNumero
{
    public const string BonLivraison = "bl";
    public const string Facture = "facture";
    public const string Avoir = "avoir";
}

/// <summary>
/// Numéros déjà portés par les factures et avoirs de vente directe (module Négoce) : une facture ou un avoir de la post-tension numéroté à la main
/// (société réglée sur « Factures émises sans numéro », 2026-12-17) ne reprend pas un numéro déjà utilisé par la société pour le même type de pièce.
/// </summary>
public interface INumerosVenteDirecte
{
    /// <param name="type"><see cref="TypesNumero.Facture"/> ou <see cref="TypesNumero.Avoir"/>.</param>
    /// <param name="numero">Numéro saisi, comparé sans tenir compte de la casse.</param>
    Task<bool> UtiliseAsync(string type, string entite, string numero, CancellationToken ct = default);
}

/// <summary>
/// Espèces encaissées auprès d'un client sur un mois civil. Le plafond légal de 5 000 DH vaut par client et par mois, toutes activités confondues :
/// chaque module qui encaisse en espèces fournit son total, et les autres modules l'ajoutent au leur avant d'accepter un nouveau règlement.
/// </summary>
public interface IEspecesClient
{
    /// <summary>Module qui fournit le total (pour qu'il ne compte pas deux fois ses propres encaissements).</summary>
    string Source { get; }

    Task<decimal> DuMoisAsync(Guid clientId, DateOnly date, CancellationToken ct = default);
}

/// <summary>Plafond légal des règlements en espèces, par client et par mois civil.</summary>
public static class PlafondEspecesClient
{
    public const decimal Montant = 5000m;
}

/// <summary>
/// Mise en page PDF d'un document de vente directe (devis, bon de livraison, facture, avoir). Le module Négoce fournit les données,
/// le module Facturation, qui porte les entités émettrices, le logo et le style des PDF, produit le document. Renvoie null si l'entité n'est pas paramétrée.
/// </summary>
public interface IRenduPdfVente
{
    Task<byte[]?> RendreAsync(DocumentVentePdf document, string lienVerification, CancellationToken ct = default);
}

/// <param name="Type">devis, commande, bl, facture ou avoir (la commande ne se signe pas : pas de QR code).</param>
/// <param name="Reference">Document parent à rappeler (facture d'un avoir, commande d'un bon), sinon null.</param>
public record DocumentVentePdf(string Type, string Numero, string Entite, DateOnly Date, DateOnly? Echeance, string ClientNom, string? ClientAdresse, string? ClientIdentifiants,
    string? ProjetCode, string? Reference, decimal TauxTva, IReadOnlyList<LigneVentePdf> Lignes, decimal TotalHt, decimal TotalTva, decimal TotalTtc,
    string? Notes, bool Annule, string? MotifAnnulation, string SignePar, DateTime SigneLe);

public record LigneVentePdf(string Code, string Designation, string Unite, decimal Quantite, decimal PrixUnitaire, decimal MontantHt);

/// <summary>
/// Pièce imprimable sans signature électronique (bon de commande fournisseur, ordre de fabrication...) : le module qui la tient en donne
/// le contenu, le module Facturation la met en page dans la charte des PDF et la couleur de la société émettrice.
/// </summary>
/// <param name="Type">Type en capitales (« BON DE COMMANDE ») ; un état final entre parenthèses (« (ANNULÉ) ») s'affiche sous le type.</param>
/// <param name="Pastille">Date principale de la pièce, dans la pastille de l'en-tête (« Du 14/12/2026 »).</param>
/// <param name="EtiquetteTiers">Intitulé du bloc de gauche (« Fournisseur », « Client ») ; null : pas de bloc tiers.</param>
/// <param name="Detail">Encadré sur fond gris « libellé : valeur » (titre <paramref name="TitreDetail"/>), facultatif.</param>
/// <param name="Cases">Cases de signature manuscrite et de cachet, apposés après impression.</param>
public record PiecePdf(string Entite, string Type, string Numero, string? Pastille, string? Complement,
    string? EtiquetteTiers, string? TiersNom, string? TiersAdresse, string? TiersIdentifiants,
    IReadOnlyList<KeyValuePair<string, string>> References, IReadOnlyList<TableauPiecePdf> Tableaux, TotauxPiecePdf? Totaux = null,
    string? TitreDetail = null, IReadOnlyList<KeyValuePair<string, string>>? Detail = null, string? Notes = null, string? Annulation = null,
    IReadOnlyList<string>? Cases = null);

/// <param name="ColonneGras">Colonne en demi-gras (montant), -1 : aucune.</param>
/// <param name="Vide">Texte d'une ligne unique quand le tableau n'a aucune ligne.</param>
public record TableauPiecePdf(string? Titre, IReadOnlyList<ColonnePiecePdf> Colonnes, IReadOnlyList<IReadOnlyList<string>> Lignes, int ColonneGras = -1, string? Vide = null);

/// <param name="Largeur">Largeur relative ; les colonnes sont mises à l'échelle de la page.</param>
/// <param name="Droite">Nombres alignés à droite.</param>
public record ColonnePiecePdf(string Titre, double Largeur, bool Droite = false);

/// <summary>Totaux à droite, total final en cartouche plein dans la couleur foncée de la société.</summary>
public record TotauxPiecePdf(IReadOnlyList<KeyValuePair<string, string>> Lignes, string Titre, string Total, string? AmorceLettres = null, decimal? MontantLettres = null);

/// <summary>Mise en page d'une <see cref="PiecePdf"/> (module Facturation). Renvoie null si la société émettrice n'est pas paramétrée.</summary>
public interface IRenduPdfPiece
{
    Task<byte[]?> RendreAsync(PiecePdf piece, CancellationToken ct = default);
}

/// <summary>
/// Besoin de stock d'une commande usine, désigné par son code de la logistique : « toron » (en mètres de toron), « gaine:4 » (en mètres),
/// « ancrage:4 » (à l'unité), « accessoire:identifiant » (dans l'unité de l'accessoire). Libellé et unité servent à créer l'article s'il manque.
/// </summary>
public record BesoinStock(string Code, decimal Quantite, string? Libelle = null, string? Unite = null);

/// <summary>
/// Stock unique tenu par le négoce, consommé par les commandes usine de la post-tension (décidé le 2026-12-12 : les tendons dans le stock).
/// </summary>
public interface IStockPostTension
{
    /// <summary>
    /// Fixe la consommation d'une commande usine : le stock de <paramref name="entite"/> doit avoir fourni exactement <paramref name="besoins"/>.
    /// Les écarts avec ce qui est déjà sorti pour cette commande s'enregistrent (sortie si la commande consomme plus, retour au stock sinon,
    /// y compris d'une autre entité si le projet a changé d'entité). Une hausse que le stock ne couvre pas est refusée en entier : la réponse est
    /// alors le message de refus, qui nomme chaque article manquant. Une liste vide remet au stock tout ce que la commande avait consommé.
    /// </summary>
    Task<string?> ConsommerAsync(string entite, Guid commandeId, string reference, IReadOnlyList<BesoinStock> besoins, string motif, string par, CancellationToken ct = default);

    /// <summary>
    /// Stock de post-tension d'une entité, pour la logistique : chaque article actif de la catégorie (toron, gaines, ancrages, accessoires)
    /// et ses derniers mouvements (30, ou 300 sur une période demandée).
    /// </summary>
    Task<EtatStockPostTension> EtatAsync(string entite, DateOnly? du, DateOnly? au, CancellationToken ct = default);

    /// <summary>Crée au catalogue les articles qui manquent (accessoires du paramétrage), pour qu'on puisse les approvisionner avant le premier envoi.</summary>
    Task DeclarerAsync(IReadOnlyList<BesoinStock> articles, CancellationToken ct = default);

    /// <summary>
    /// Suit l'état des accessoires du paramétrage (AN-08, recette du 2026-12-13) : l'article de stock d'un accessoire retiré ou désactivé
    /// est désactivé ; celui d'un accessoire réactivé redevient actif. Codes « accessoire:identifiant ».
    /// </summary>
    Task AccorderAccessoiresAsync(IReadOnlyCollection<string> desactives, IReadOnlyCollection<string> reactives, CancellationToken ct = default);

    /// <summary>Vrai si l'ancien stock de la logistique a déjà été repris dans le stock unique.</summary>
    Task<bool> RepriseFaiteAsync(CancellationToken ct = default);

    /// <summary>
    /// Reprise de l'ancien stock de la logistique (décidée le 2026-12-12), une seule fois, tout ou rien. Pour chaque entité et chaque article,
    /// une entrée égale au restant (ramené à zéro s'il était négatif) plus la consommation des commandes déjà envoyées, au coût saisi (obligatoire) ;
    /// puis la consommation de chacune de ces commandes, rattachée à elle. Le stock net égale le restant, et les corrections futures
    /// d'une commande ne font bouger que leur écart. Renvoie le message de refus, ou rien si la reprise est faite.
    /// </summary>
    Task<string?> ReprendreAsync(IReadOnlyList<LigneReprise> lignes, IReadOnlyList<CommandeReprise> commandes, IReadOnlyDictionary<string, decimal> couts, string par, CancellationToken ct = default);
}

/// <param name="Restant">Restant de l'ancien stock, dans l'unité de la logistique (mètres pour le toron) ; <paramref name="Seuil"/> aussi.</param>
public record LigneReprise(string Entite, BesoinStock Article, decimal Restant, decimal Seuil);

/// <summary>Commande usine envoyée avant le stock unique : sa consommation se rattache à elle à la reprise.</summary>
public record CommandeReprise(string Entite, Guid CommandeId, string Reference, IReadOnlyList<BesoinStock> Besoins);

/// <summary>Accessoires actifs du paramétrage des commandes usine, sous forme d'articles de stock à déclarer (quantité nulle).</summary>
public interface IAccessoiresCommande
{
    Task<IReadOnlyList<BesoinStock>> AccessoiresAsync(CancellationToken ct = default);
}

/// <param name="Code">Code de la logistique (« toron », « gaine:4 », « ancrage:4 », « accessoire:… »).</param>
/// <param name="Stock">Quantité dans l'unité du stock (tonnes pour le toron) ; <paramref name="Metres"/> en donne l'équivalent en mètres de toron.</param>
public record LigneStockPostTension(string Code, string Article, string Unite, decimal Stock, decimal? Metres, decimal Seuil, bool SousSeuil);

/// <param name="Piece">Commande usine, réception ou bon de livraison à l'origine du mouvement, s'il y en a une.</param>
public record MouvementStockPostTension(DateOnly Date, DateTime Le, string Article, string Type, decimal Quantite, string Unite, string? Piece, string? Motif, string Par);

public record EtatStockPostTension(string Entite, IReadOnlyList<LigneStockPostTension> Articles, IReadOnlyList<MouvementStockPostTension> Mouvements);

/// <summary>
/// Cession entre sociétés du groupe (lot 2 BECOMAR, décidé le 2026-12-12) : le vendeur cède ses articles à l'acheteur, qui les revend.
/// L'acheteur a une fiche client chez le vendeur et le vendeur une fiche fournisseur chez l'acheteur, tenues d'office depuis le Paramétrage.
/// </summary>
public static class CessionGroupe
{
    public const string Vendeur = Entites.Bbr;
    public const string Acheteur = Entites.Apt;
}

/// <summary>Identité légale d'une entité, telle que saisie dans Paramétrage > Entités.</summary>
public record IdentiteSociete(string Code, string RaisonSociale, string? Adresse, string? Ville, string? Telephone, string? Email,
    string? Ice, string? IdentifiantFiscal, string? Rc, string? Patente);

/// <summary>Lecture de l'identité des entités (module Facturation).</summary>
public interface ISocietesGroupe
{
    Task<IReadOnlyList<IdentiteSociete>> IdentitesAsync(CancellationToken ct = default);
}

/// <summary>
/// Fiche « société du groupe » tenue par un module : la fiche client de l'acheteur (Partenaires), la fiche fournisseur du vendeur (négoce).
/// Chaque module ignore l'entité qui ne le concerne pas. Appelé au démarrage et à chaque modification de l'identité d'une entité.
/// </summary>
public interface IFichesGroupe
{
    Task SynchroniserAsync(IdentiteSociete societe, CancellationToken ct = default);
}

/// <summary>Lot de production de l'usine (déclaration non annulée), vu depuis les projets : statut des essais du laboratoire compris.</summary>
public record LotProduction(Guid Id, string NumeroLot, Guid ArticleId, string Code, string Designation, string Unite, DateOnly DateProduction, decimal QuantiteBonne, string Statut);

/// <summary>Article produit à l'usine, proposé pour les activités hors post-tension.</summary>
public record ArticleProduit(Guid Id, string Code, string Designation, string Unite, bool Actif);

/// <summary>Lots et articles de la production (module Négoce), lus par le suivi des autres activités (lot 4, fabrication).</summary>
public interface ILotsProductionLookup
{
    /// <summary>Lots non annulés des articles donnés, les plus récents d'abord.</summary>
    Task<IReadOnlyList<LotProduction>> LotsAsync(IReadOnlyCollection<Guid> articleIds, CancellationToken ct = default);

    /// <summary>Lot non annulé, ou null.</summary>
    Task<LotProduction?> LotAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<ArticleProduit>> ArticlesProduitsAsync(CancellationToken ct = default);
}

/// <summary>Zone de projet à laquelle un lot de production est rattaché (fabrication des autres activités).</summary>
public record RattachementLot(Guid ProjetId, string Zone, decimal Quantite);

/// <summary>Rattachements des lots de production aux zones des projets (module Projets), lus par la production et le laboratoire.</summary>
public interface ILotsRattaches
{
    Task<IReadOnlyList<RattachementLot>> RattachementsAsync(Guid lotId, CancellationToken ct = default);
}

/// <summary>Quantité d'un article (unité de l'article).</summary>
public record ArticleQuantite(Guid ArticleId, decimal Quantite);

/// <summary>Zone d'un projet hors post-tension vue par le bon de livraison : livrable quand la livraison est son étape courante, avec les quantités de ses lots.</summary>
public record ZoneALivrer(Guid DalleId, bool Livrable, string Etat, IReadOnlyList<ArticleQuantite> Articles);

/// <summary>Suivi par zone des autres activités (module Projets), lu et mis à jour par le bon de livraison (lot 4, étape 5).</summary>
public interface ISuiviZones
{
    /// <summary>Zones du projet et leur situation de livraison ; null pour un projet de post-tension.</summary>
    Task<IReadOnlyList<ZoneALivrer>?> ZonesALivrerAsync(Guid projetId, CancellationToken ct = default);

    /// <summary>Marque faite l'étape de livraison des zones portées par le bon.</summary>
    Task MarquerLivreesAsync(Guid projetId, IReadOnlyCollection<Guid> dalles, string bonLivraison, string par, CancellationToken ct = default);
}

/// <summary>
/// Sortie du stock des lots livrés aux zones d'un projet (module Négoce) : du stock de l'usine (BECOMAR) ; pour un projet d'AFRICA PT, par une cession
/// BECOMAR vers AFRICA PT créée automatiquement (commande et bon de livraison au prix de vente BECOMAR), puis la sortie du stock d'AFRICA PT.
/// </summary>
public interface ILivraisonLots
{
    /// <summary>Motif de refus avant numérotation (stock insuffisant, prix de cession absent), ou null.</summary>
    Task<string?> VerifierAsync(string entiteProjet, IReadOnlyList<ArticleQuantite> articles, CancellationToken ct = default);

    /// <summary>Enregistre les mouvements (et la cession) ; motif de refus, ou null.</summary>
    Task<string?> LivrerAsync(ProjetResume projet, string bonLivraison, DateOnly date, IReadOnlyList<ArticleQuantite> articles, string par, CancellationToken ct = default);
}

/// <summary>
/// Société d'une pièce ouverte par son identifiant (devis, facture, avoir, bon, reçu, dépense, contrat, courrier, document de vente...).
/// Chaque module déclare ses familles de chemins ; le contrôle des droits s'en sert pour qu'une personne limitée à une société
/// ne puisse pas ouvrir, télécharger ni faire agir une pièce de l'autre société (décidé le 2026-12-12).
/// Une famille préfixée « cible: » ne vient d'aucun chemin : elle sert seulement à retrouver la société de la cible d'un fichier déposé.
/// </summary>
public interface IEntitesPieces
{
    /// <summary>
    /// Société de la pièce <paramref name="id"/> de la famille de chemins <paramref name="famille"/> (« factures », « negoce/devis »...),
    /// ou null si la famille n'est pas de ce module ou si la pièce n'existe pas.
    /// </summary>
    Task<string?> EntiteAsync(string famille, Guid id, CancellationToken ct = default);
}

// ---------------------------------------------------------------------------------------------------------------------------
// Activité commerciale (intégration d'Accroch', décidée le 2026-12-13, docs/PROPOSITION_COMMERCIAL.md, section 2.2).
// Contrats gelés après le lot 0 : un besoin de changement passe par le coordinateur entre deux paliers.
// Les contrats à plusieurs implémentations (Facturation et Négoce) se consomment par IEnumerable<>.
// Partout : les fiches « société du groupe » (cession de BECOMAR à AFRICA PT) sont exclues (décision D18).
// ---------------------------------------------------------------------------------------------------------------------------

/// <summary>Création de partenaires depuis l'activité commerciale, avec les contrôles de la fiche (module Partenaires, lot 1).</summary>
public interface IPartenairesEcriture
{
    /// <summary>
    /// Doublons d'un partenaire à créer : ICE ou CIN identique (bloquant) ; même nom sans accents, casse ni ponctuation, ou même téléphone
    /// sur ses neuf derniers chiffres (probable, non bloquant). Même règle que <c>/api/partenaires/doublons-probables</c>.
    /// </summary>
    Task<DoublonsPartenaire> DoublonsAsync(string? nom, string? telephone, string? ice, string? cin, CancellationToken ct = default);

    /// <summary>
    /// Crée le partenaire après les contrôles de la fiche (type, catégorie, identifiants). Refusé si un doublon bloquant existe, ou si un doublon
    /// probable existe et que <paramref name="malgreDoublonsProbables"/> est faux : le résultat porte alors les doublons et aucun identifiant.
    /// </summary>
    Task<CreationPartenaire> CreerAsync(NouveauPartenaire partenaire, bool malgreDoublonsProbables, string par, CancellationToken ct = default);

    /// <summary>Écrit un téléphone ou un courriel seulement s'il est vide sur la fiche (règle d'Accroch'). Renvoie le motif de refus ou null.</summary>
    Task<string?> CompleterCoordonneesAsync(Guid partenaireId, string? telephone, string? email, CancellationToken ct = default);

    /// <summary>Ajoute un contact à la fiche. Renvoie le motif de refus ou null.</summary>
    Task<string?> AjouterContactAsync(Guid partenaireId, ContactPartenaire contact, CancellationToken ct = default);
}

/// <param name="Type">Type de partenaire (client_final, entreprise_construction, architecte, bet, bct...).</param>
/// <param name="Nature">morale, physique ou autre (un nom suffit, aucun identifiant légal).</param>
public record NouveauPartenaire(string Type, string Nature, string Nom, string? Ice, string? Rc, string? IdentifiantFiscal, string? Patente, string? Cin,
    string? Adresse, string? Ville, string? Telephone, string? Email, IReadOnlyList<ContactPartenaire> Contacts);

/// <param name="Motif">ice, cin, nom ou telephone.</param>
public record DoublonPartenaire(Guid Id, string Nom, string Type, string? Ville, string Motif);

public record DoublonsPartenaire(IReadOnlyList<DoublonPartenaire> Bloquants, IReadOnlyList<DoublonPartenaire> Probables)
{
    public static readonly DoublonsPartenaire Aucun = new([], []);
}

/// <summary>Résultat d'une création : l'identifiant créé, ou les doublons et le motif du refus.</summary>
public record CreationPartenaire(Guid? Id, DoublonsPartenaire Doublons, string? Refus);

/// <summary>Sources des pièces lues par l'activité commerciale.</summary>
public static class SourcesPieces
{
    /// <summary>Post-tension et autres activités : devis du module Devis, bons et factures du module Facturation.</summary>
    public const string Projets = "projets";
    /// <summary>Ventes directes (module Négoce).</summary>
    public const string Negoce = "negoce";
}

/// <summary>Types de pièces qu'une affaire peut lier ou suivre.</summary>
public static class TypesPiece
{
    public const string Projet = "projet", Devis = "devis", DevisVente = "devis_vente", CommandeVente = "commande_vente", Facture = "facture", Avoir = "avoir",
        BonLivraison = "bl", BonNonFacture = "bl_non_facture";
}

/// <summary>État des devis liés à une affaire (Devis : devis d'un projet ; Négoce : devis et commandes de vente), lots 3 et 4.</summary>
public interface IPiecesAffaire
{
    /// <summary>Une des valeurs de <see cref="SourcesPieces"/>.</summary>
    string Source { get; }

    /// <summary>
    /// Pièces des cibles données : pour la source « projets », les devis des projets <paramref name="cibles"/> (toutes versions, état compris) ;
    /// pour « negoce », les devis et commandes de vente d'identifiants <paramref name="cibles"/>, et les commandes issues de ces devis.
    /// </summary>
    Task<IReadOnlyList<PieceAffaire>> PiecesAsync(IReadOnlyCollection<Guid> cibles, CancellationToken ct = default);

    /// <summary>
    /// Devis de vente d'un client chez une société, ni refusés ni annulés (candidats au lien d'une affaire) ; source « negoce » seulement,
    /// vide pour les autres sources. Cessions entre sociétés du groupe exclues.
    /// </summary>
    Task<IReadOnlyList<PieceAffaire>> DevisDuClientAsync(Guid clientId, string entite, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PieceAffaire>>([]);
}

/// <param name="CibleId">Projet (devis d'un projet) ou devis de vente d'origine (commande de vente), sinon la pièce elle-même.</param>
/// <param name="Etat">Devis : brouillon, envoye, expire, valide, annule (rejeté), remplace. Vente : ouvert, accepte, refuse, annule, emis.</param>
/// <param name="EnvoyeLe">Envoi au client ; pour un devis de vente, sa signature (il n'a pas d'état « envoyé »).</param>
public record PieceAffaire(string Source, string Type, Guid Id, Guid CibleId, string Numero, int Version, string Etat, string Entite, Guid ClientId,
    decimal MontantHT, decimal MontantTTC, DateTime? EnvoyeLe, DateTime? ValideLe);

/// <summary>Livré et facturé des projets (module Facturation, lot 2).</summary>
public interface ICarnetProjets
{
    Task<IReadOnlyList<LivraisonsProjet>> LivraisonsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default);
}

/// <param name="LivreHT">Bons de livraison et d'intervention non annulés, valorisés au prix net du devis validé.</param>
/// <param name="FactureHT">Factures non annulées moins avoirs, en net HT (acompte déduit).</param>
/// <param name="NonFactureTTC">Bons non facturés, valorisés en TTC (colonne « BL non facturés » de la balance).</param>
/// <param name="DallesLivrees">Dalles ou zones portées par un bon non annulé.</param>
public record LivraisonsProjet(Guid ProjetId, string Entite, decimal LivreHT, decimal FactureHT, decimal NonFactureTTC, IReadOnlyList<Guid> DallesLivrees);

/// <summary>Commandes de vente directe avec leur avancement (module Négoce, lot 3). Cessions entre sociétés du groupe exclues.</summary>
public interface ICarnetVentes
{
    /// <summary>Commandes demandées par identifiant, ou à défaut celles du client et de la société donnés ; annulées comprises (état « annule »).</summary>
    Task<IReadOnlyList<CommandeVenteResume>> CommandesAsync(IReadOnlyCollection<Guid>? commandeIds, Guid? clientId, string? entite, CancellationToken ct = default);
}

/// <param name="EntierementLivree">Toutes les lignes de la commande sont livrées par des bons non annulés (critère « concrétisée », décision D16).</param>
public record CommandeVenteResume(Guid Id, string Numero, string Entite, Guid ClientId, Guid? ProjetId, Guid? DevisId, DateOnly Date, string Etat,
    decimal TotalHT, decimal LivreHT, decimal FactureHT, bool EntierementLivree);

/// <summary>Chiffre d'affaires facturé (modules Facturation et Négoce, lots 2 et 3), pour le CA commercial HT (décision D1).</summary>
public interface IChiffreAffairesClients
{
    /// <summary>Une des valeurs de <see cref="SourcesPieces"/>.</summary>
    string Source { get; }

    /// <summary>
    /// Une ligne par facture non annulée datée de la période et une ligne par avoir non annulé daté de la période (l'avoir compte à sa propre
    /// date, montants négatifs). Cessions exclues.
    /// </summary>
    Task<IReadOnlyList<LigneChiffreAffaires>> LignesAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default);
}

/// <param name="Type">facture ou avoir (<see cref="TypesPiece"/>).</param>
/// <param name="MontantHT">Net HT : pour une facture de livraison, total HT moins l'acompte déjà facturé (<c>NetHT</c>), jamais <c>TotalHT</c>.</param>
/// <param name="Activite">Code de l'activité du projet (post_tension...), « vente_directe » pour le négoce.</param>
public record LigneChiffreAffaires(string Source, string Type, Guid PieceId, string Numero, string Entite, Guid ClientId, Guid? ProjetId, Guid? CommandeVenteId,
    string Activite, DateOnly Date, decimal MontantHT, decimal MontantTTC);

/// <summary>Pièces du recouvrement (modules Facturation et Négoce, lots 2 et 3), lues dans leur état du jour (décision D14). Cessions exclues.</summary>
public interface ICreancesClients
{
    string Source { get; }

    /// <summary>Factures au reste dû positif (un trop-perçu vaut zéro et n'apparaît pas), et bons non facturés.</summary>
    Task<IReadOnlyList<PieceOuverte>> PiecesOuvertesAsync(string? entite, CancellationToken ct = default);

    /// <summary>Chèques et effets retournés impayés, avec leur état de régularisation constaté (décision D15).</summary>
    Task<IReadOnlyList<RetourImpaye>> RetoursImpayesAsync(string? entite, CancellationToken ct = default);

    /// <summary>Règlements non annulés, hors remboursements, datés de la période.</summary>
    Task<IReadOnlyList<ReglementClient>> ReglementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default);
}

/// <param name="Type">facture ou bl_non_facture (<see cref="TypesPiece"/>).</param>
/// <param name="ResteTTC">Facturé moins avoirs moins réglé imputé (effets non échus compris dans le dû) ; pour un bon, sa valeur TTC.</param>
/// <param name="EffetsEnPortefeuille">Part du reste couverte par des effets non échus (« dont effets en portefeuille »).</param>
public record PieceOuverte(string Source, string Type, Guid PieceId, string Numero, string Entite, Guid ClientId, Guid? ProjetId, DateOnly Date, DateOnly? Echeance,
    decimal ResteTTC, decimal EffetsEnPortefeuille);

/// <param name="Regularise">Vrai quand les factures (ou dalles) que couvrait le règlement retourné sont soldées depuis (décision D15).</param>
public record RetourImpaye(string Source, Guid EncaissementId, string Entite, Guid ClientId, Guid? ProjetId, string Mode, string? Reference, decimal Montant,
    DateOnly DateReglement, DateOnly RetourneLe, string? Motif, bool Regularise);

/// <param name="Echeance">Échéance d'un effet de la post-tension (encaissé à cette date) ; nulle pour les autres modes et en vente directe.</param>
public record ReglementClient(string Source, Guid Id, string Entite, Guid ClientId, Guid? ProjetId, DateOnly Date, string Mode, decimal Montant,
    DateOnly? Echeance = null);

/// <summary>Événements des pièces liées à une affaire.</summary>
public static class EvenementsPiece
{
    public const string Envoye = "envoye", Signe = "signe", Valide = "valide", Rejete = "rejete", Remplace = "remplace", Annule = "annule",
        Supprime = "supprime", CommandeCreee = "commande_creee", Livre = "livre", Restaure = "restaure";
}

/// <param name="Type">Type de la pièce (<see cref="TypesPiece"/>).</param>
/// <param name="CibleId">Projet pour un devis de projet ; devis de vente d'origine pour une commande (nul pour une commande créée sans devis).</param>
/// <param name="RejetDOffice">Devis rejeté d'office par la validation d'un autre devis du même projet : il ne déclenche aucun avis.</param>
public record EvenementPiece(string Source, string Type, Guid? CibleId, Guid PieceId, string Evenement, bool RejetDOffice = false);

/// <summary>
/// Avancement des affaires poussé par les modules qui portent les pièces (Devis, Négoce). Simple accélérateur (réserve L10) : la lecture par
/// <see cref="IPiecesAffaire"/> reste la source de vérité, recalculée à l'ouverture d'une affaire et chaque nuit. Une panne n'interrompt jamais
/// l'action de l'appelant : l'appel se fait après l'enregistrement, erreurs journalisées.
/// </summary>
public interface ISuiviAffaires
{
    Task PieceChangeeAsync(EvenementPiece evenement, CancellationToken ct = default);
}

// ---------------------------------------------------------------------------------------------------------------------------
// Synthèse (décidée le 2026-12-17) : états de consultation et d'impression réservés au droit « synthese ». Le module Synthèse n'a
// aucune table : il lit tout par ces contrats et par ceux de l'activité commerciale (ICreancesClients, IChiffreAffairesClients,
// ICarnetProjets, ICarnetVentes, IPiecesAffaire).
// ---------------------------------------------------------------------------------------------------------------------------

/// <summary>Projets et avancement de leurs zones, pour les états de synthèse (module Projets). Projets supprimés exclus.</summary>
public interface ISyntheseProjets
{
    /// <param name="entite">Société des projets ; null : les deux.</param>
    Task<IReadOnlyList<ProjetSynthese>> ProjetsAsync(string? entite, CancellationToken ct = default);
}

/// <param name="Statut">cree, etude, realisation ou termine.</param>
/// <param name="Zones">Dalles de la post-tension ou zones des autres activités, avec leur avancement.</param>
public record ProjetSynthese(Guid Id, string Code, string Libelle, string Entite, Guid ClientId, string Statut, string StatutLibelle, string Activite, string ActiviteLibelle,
    bool Prestation, string? TypeLabel, string? Ville, Guid? CommercialId, string? CommercialNom, DateOnly DateCreation, bool Bloque, IReadOnlyList<ZoneSynthese> Zones)
{
    public decimal Surface => Zones.Sum(z => z.Surface);
}

/// <param name="EtapesFaites">Étapes faites : de 0 à 11 en post-tension ; étapes actives faites pour une autre activité.</param>
/// <param name="EtapesTotal">11 en post-tension ; nombre d'étapes actives de l'activité sinon.</param>
/// <param name="EtapeCourante">Libellé de la prochaine étape à faire, ou null quand toutes sont faites.</param>
public record ZoneSynthese(Guid Id, string Reference, string Emplacement, decimal Surface, int EtapesFaites, int EtapesTotal, string? EtapeCourante)
{
    public bool Commencee => EtapesFaites > 0;
    public bool Terminee => EtapesTotal > 0 && EtapesFaites >= EtapesTotal;
}

/// <summary>Situation financière des projets et dépenses, pour les états de synthèse (module Facturation). Mêmes règles que la fiche projet.</summary>
public interface ISituationsProjets
{
    Task<IReadOnlyList<SituationProjet>> SituationsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default);

    /// <summary>Dépenses générales et dépenses de dalle non annulées, datées de la période.</summary>
    Task<IReadOnlyList<DepenseSynthese>> DepensesAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default);
}

/// <summary>
/// Situation financière d'un projet (BUSINESS_RULES 9) : commandé = TTC des devis validés ; reste dû = commandé moins avoirs moins encaissé ;
/// l'encaissé ne compte pas les effets non échus et déduit les remboursements.
/// </summary>
/// <param name="FactureTTC">TTC de toutes les factures (une facture annulée par avoir total s'efface par son avoir).</param>
/// <param name="ResteSurFactures">Reste des factures non annulées (facturé moins avoirs moins réglé imputé), positif.</param>
/// <param name="Depenses">Dépenses non annulées du projet (dalles comprises).</param>
public record SituationProjet(Guid ProjetId, decimal CommandeTTC, decimal FactureTTC, decimal AvoirsTTC, decimal EncaisseTTC, decimal EffetsEnAttente,
    decimal ResteSurFactures, decimal Depenses)
{
    public decimal ResteDu => CommandeTTC - AvoirsTTC - EncaisseTTC;
    public decimal ResteAFacturer => Math.Max(0, CommandeTTC - FactureTTC);
}

public record DepenseSynthese(Guid Id, string Entite, DateOnly Date, string Libelle, string? Categorie, decimal Montant, string Mode, Guid? ProjetId, string? ProjetCode,
    string? DalleReference);

/// <summary>Stock et achats du négoce, pour les états de synthèse (module Négoce).</summary>
public interface ISyntheseNegoce
{
    /// <summary>Stock de chaque article actif chez chaque société (une ligne par article et par société).</summary>
    Task<IReadOnlyList<StockSynthese>> StockAsync(string? entite, CancellationToken ct = default);

    /// <summary>Commandes d'achat datées de la période, annulées comprises (état « annulee »), cessions entre sociétés du groupe comprises et signalées.</summary>
    Task<IReadOnlyList<AchatSynthese>> AchatsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default);

    /// <summary>Mouvements de stock datés de la période (Centre d'infos : entrées stock, sorties hors-ventes).</summary>
    Task<IReadOnlyList<MouvementSynthese>> MouvementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<MouvementSynthese>>([]);
}

/// <param name="Type">entree, production, sortie, inventaire ou correction.</param>
/// <param name="Quantite">Quantité signée : positive pour une entrée, négative pour une sortie.</param>
/// <param name="PieceType">Pièce d'origine : reception (achat), bl (vente directe), livraison_projet, commande_usine..., null pour une saisie.</param>
public record MouvementSynthese(Guid Id, string Entite, DateOnly Date, string Type, string Code, string Designation, string Famille, string Unite, decimal Quantite,
    decimal CoutUnitaire, string? Motif, string? PieceType, string? PieceNumero, string Par);

/// <summary>Ligne d'une commande d'achat (produit commandé).</summary>
public record LigneAchatSynthese(string Code, string Designation, string Famille, string Unite, decimal Quantite, decimal QuantiteRecue, decimal PrixUnitaire)
{
    public decimal Reste => Math.Max(0, Quantite - QuantiteRecue);
    public decimal MontantHT => Math.Round(Quantite * PrixUnitaire, 2, MidpointRounding.AwayFromZero);
}

public record StockSynthese(string Entite, string Code, string Designation, string Categorie, string Unite, decimal Quantite, decimal Seuil, decimal CoutMoyen, decimal PrixVente)
{
    public decimal Valeur => Math.Round(Quantite * CoutMoyen, 2);
    public bool SousSeuil => Seuil > 0 && Quantite < Seuil;
}

/// <param name="Etat">en_attente, partielle, recue ou annulee.</param>
/// <param name="Lignes">Produits commandés (Centre d'infos).</param>
public record AchatSynthese(Guid Id, string Numero, string Entite, string Fournisseur, DateOnly Date, string Etat, decimal TotalTTC, decimal Paye, bool Cession,
    IReadOnlyList<LigneAchatSynthese>? Lignes = null)
{
    public decimal Reste => Etat == "annulee" ? 0 : TotalTTC - Paye;
}

/// <summary>Demandes de devis, réclamations et suivi des impayés, pour les états de synthèse (module Commercial).</summary>
public interface ISyntheseCommercial
{
    /// <summary>Demandes de devis créées dans la période (bornes facultatives).</summary>
    Task<IReadOnlyList<DemandeDevisSynthese>> DemandesDevisAsync(DateOnly? du, DateOnly? au, string? entite, CancellationToken ct = default);

    /// <summary>Réclamations reçues dans la période (bornes facultatives).</summary>
    Task<IReadOnlyList<ReclamationSynthese>> ReclamationsAsync(DateOnly? du, DateOnly? au, string? entite, CancellationToken ct = default);

    /// <summary>Commentaires de suivi (relances) des chèques et effets retournés, par règlement retourné.</summary>
    Task<IReadOnlyDictionary<Guid, SuiviImpayeSynthese>> SuivisImpayesAsync(IReadOnlyCollection<Guid> encaissementIds, CancellationToken ct = default);
}

/// <param name="Statut">en_attente, validee ou annulee.</param>
/// <param name="EnRetard">En attente depuis plus que le délai de réponse réglé (3 jours par défaut).</param>
public record DemandeDevisSynthese(Guid Id, string Code, string Entite, DateTime CreeLe, string Libelle, string Tiers, Guid? PartenaireId, string CommercialNom,
    Guid CommercialId, decimal Surface, string Statut, string StatutLibelle, DateTime? DecideLe, string? DecideParNom, Guid? ProjetId, string? ProjetCode, decimal? EstimationHT,
    bool EnRetard)
{
    /// <summary>Délai de réponse en jours (décision moins création), arrondi à 0,1 ; null tant qu'elle n'est pas décidée.</summary>
    public decimal? DelaiJours => DecideLe is { } d ? Math.Round((decimal)(d - CreeLe).TotalDays, 1) : null;
}

/// <param name="Etape">identification, traitement, verification, analyse ou cloturee.</param>
public record ReclamationSynthese(Guid Id, string Numero, string Entite, DateOnly DateReception, string Tiers, Guid? PartenaireId, Guid? ProjetId, string? Projet,
    string Description, string Etape, string EtapeLibelle, string? ResponsableNom, DateTime? Echeance, int Relances, DateTime? ClotureeLe);

public record SuiviImpayeSynthese(int Nombre, DateTime? Dernier, string? DernierCommentaire);

/// <summary>
/// État de synthèse imprimé comme les états de l'ancien logiciel (« Centre d'infos », 2026-12-20) : titre en majuscules, « Edition le » et
/// « Page n / N » en tête de chaque page, rappel des critères, tableau quadrillé noir et blanc, totaux et sous-totaux ; sans en-tête de société.
/// </summary>
/// <param name="Entite">Société filtrée, ou null pour les deux.</param>
/// <param name="Filtres">Rappel des critères, un par ligne (« Client : ... », « Date du : ... Au : ... »).</param>
/// <param name="Paysage">A4 paysage pour un état large.</param>
public record EtatPdf(string? Entite, string Titre, IReadOnlyList<string> Filtres, string EditePar, bool Paysage, IReadOnlyList<KeyValuePair<string, string>> Indicateurs,
    IReadOnlyList<SectionEtatPdf> Sections);

/// <param name="Total">Ligne de total (même nombre de cellules que les colonnes), ou null.</param>
/// <param name="SousTotaux">Rang des lignes de sous-total (groupage par client ou par produit), imprimées en gras.</param>
public record SectionEtatPdf(string? Titre, IReadOnlyList<ColonneEtatPdf> Colonnes, IReadOnlyList<IReadOnlyList<string>> Lignes, IReadOnlyList<string>? Total, string Vide,
    IReadOnlySet<int>? SousTotaux = null);

/// <param name="Largeur">Largeur relative de la colonne.</param>
/// <param name="Centre">Valeur centrée (dates, numéros courts).</param>
public record ColonneEtatPdf(string Titre, double Largeur, bool Droite, bool Centre = false);

public interface IRenduPdfEtat
{
    Task<byte[]> RendreAsync(EtatPdf etat, CancellationToken ct = default);
}

// ---------------------------------------------------------------------------------------------------------------------------
// Centre d'infos (2026-12-20) : pièces détaillées des listes de l'ancien logiciel (factures et leurs lignes, avoirs, règlements de tous
// états, bons et leurs lignes, devis), lues dans la post-tension et les autres activités (module Facturation, module Devis) et dans les
// ventes directes (module Négoce). Un « produit » est une dalle (post-tension), une zone (autres activités) ou un article (négoce).
// Les cessions entre sociétés du groupe sont rendues et signalées (Cession) : le module Synthèse les écarte des états de créances (D18).
// ---------------------------------------------------------------------------------------------------------------------------

/// <summary>Factures, règlements et bons d'une source de pièces (<see cref="SourcesPieces"/>), pour le Centre d'infos.</summary>
public interface ISynthesePieces
{
    string Source { get; }

    /// <summary>Factures émises (annulées comprises), avec leurs avoirs, leurs lignes et le réglé imputé.</summary>
    Task<IReadOnlyList<FactureSynthese>> FacturesAsync(string? entite, CancellationToken ct = default);

    /// <summary>Règlements et remboursements de la période, annulés et retournés impayés compris.</summary>
    Task<IReadOnlyList<ReglementSynthese>> ReglementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default);

    /// <summary>Bons de livraison (et d'intervention) non annulés, avec leurs lignes valorisées.</summary>
    Task<IReadOnlyList<BonSynthese>> BonsAsync(string? entite, CancellationToken ct = default);
}

/// <param name="ProjetId">Projet de la facture ; null pour une vente directe sans projet.</param>
/// <param name="Annulee">Annulée : par un avoir total non annulé (post-tension), ou annulée avec un motif (vente directe).</param>
/// <param name="Regle">Réglé imputé (paiements des dalles en post-tension, paiements de la facture en vente directe).</param>
/// <param name="EffetsEnAttente">Effets reçus non échus imputés à la facture : elle reste due jusqu'à leur échéance (zéro en vente directe).</param>
/// <param name="TauxTva">Taux de TVA en pour cent (0 pour un client exonéré).</param>
public record FactureSynthese(string Source, Guid Id, string Numero, string Entite, Guid? ProjetId, string? ProjetCode, Guid ClientId, string ClientNom, DateOnly Date,
    DateOnly? Echeance, decimal NetHT, decimal TotalTTC, decimal Regle, decimal EffetsEnAttente, IReadOnlyList<AvoirSynthese> Avoirs, decimal TauxTva,
    IReadOnlyList<LigneFactureSynthese> Lignes, bool Annulee, bool Cession = false)
{
    /// <summary>Dalles ou zones facturées.</summary>
    public IEnumerable<Guid> Dalles => Lignes.Where(l => l.DalleId is not null).Select(l => l.DalleId!.Value);
    public decimal AvoirsTTC => Avoirs.Where(a => !a.Annule).Sum(a => a.TotalTTC);
    public decimal AvoirsHT => Avoirs.Where(a => !a.Annule).Sum(a => a.MontantHT);
    /// <summary>Dû après avoirs moins réglé ; négatif en cas de trop-perçu.</summary>
    public decimal Reste => TotalTTC - AvoirsTTC - Regle;
}

public record AvoirSynthese(string Numero, DateOnly Date, decimal MontantHT, decimal TotalTTC, bool Total, bool Annule);

/// <summary>
/// Ligne de facture : une dalle ou une zone (<paramref name="DalleId"/>), un article (vente directe, <paramref name="Article"/> = son code) ou une ligne
/// sans produit (acompte). Le montant HT est celui de la ligne, avant déduction d'un acompte.
/// </summary>
/// <param name="Unite">Unité de la quantité : null pour le m², sinon celle de la ligne (forfait, ml, u, ou l'unité de l'article).</param>
/// <param name="Famille">Famille de l'article (catégorie du catalogue), vente directe seulement.</param>
public record LigneFactureSynthese(Guid? DalleId, string Libelle, decimal? Quantite, decimal? PrixUnitaire, decimal MontantHT, string? Unite = null,
    string? Article = null, string? Famille = null);

/// <param name="Montant">Montant reçu, ou remboursé au client (<paramref name="Remboursement"/>).</param>
/// <param name="RetourneImpaye">Chèque ou effet retourné impayé par la banque : le règlement est annulé et reste visible comme impayé.</param>
/// <param name="FactureId">Facture réglée : celle d'un règlement d'avant le suivi par dalle, ou la facture payée en vente directe.</param>
/// <param name="Dalles">Dalles ou zones que le règlement paie (post-tension et autres activités).</param>
public record ReglementSynthese(string Source, Guid Id, string Entite, Guid? ProjetId, string? ProjetCode, Guid ClientId, string ClientNom, DateOnly Date, string Mode,
    decimal Montant, string? Reference, string? Banque, DateOnly? EcheanceEffet, string? NumeroRecu, bool Remboursement, bool Annule, bool RetourneImpaye,
    DateOnly? RetourneLe, string? Motif, Guid? FactureId, IReadOnlyList<Guid> Dalles, bool Cession = false)
{
    /// <summary>Un effet n'est encaissé qu'à sa date d'échéance.</summary>
    public bool EnAttente(DateOnly jour) => !Annule && !Remboursement && Mode == "effet" && EcheanceEffet > jour;

    /// <summary>Montant signé : un remboursement compte en négatif.</summary>
    public decimal Signe => Remboursement ? -Montant : Montant;
}

/// <param name="FactureId">Facture du bon (post-tension) ; null tant qu'il n'est pas facturé, et toujours en vente directe (facturation par commande).</param>
/// <param name="NonFacture">Bon livré non facturé : sans facture (post-tension), ou dont une quantité reste à facturer (vente directe).</param>
/// <param name="MontantHT">Valeur des lignes : au prix net du devis validé (post-tension et autres activités), au prix de la commande (vente directe).</param>
/// <param name="MontantTTC">Valeur TTC estimée au taux de la future facture (0 % pour un client exonéré).</param>
/// <param name="Intervention">Bon d'intervention d'une activité de service (numéro BI).</param>
public record BonSynthese(string Source, Guid Id, string Numero, string Entite, Guid? ProjetId, Guid ClientId, DateOnly Date, Guid? FactureId, bool NonFacture,
    decimal MontantHT, decimal MontantTTC, IReadOnlyList<LigneBonSynthese> Lignes, bool Intervention = false, bool Cession = false)
{
    /// <summary>Dalles ou zones du bon.</summary>
    public IReadOnlyList<Guid> Dalles => Lignes.Where(l => l.DalleId is not null).Select(l => l.DalleId!.Value).ToList();
    /// <summary>Surface livrée : somme des lignes au m².</summary>
    public decimal Surface => Lignes.Where(l => l.Unite is null).Sum(l => l.Quantite);
}

/// <param name="Quantite">Surface imprimée sur le bon (surface d'exécution figée à l'émission, celle de la dalle à défaut), quantité du devis pour une
/// ligne hors m², quantité livrée de l'article en vente directe.</param>
/// <param name="Unite">Null pour le m², sinon l'unité de la ligne.</param>
public record LigneBonSynthese(Guid? DalleId, string Article, string Produit, decimal Quantite, decimal PrixNet, decimal MontantHT, string? Unite = null,
    string? Famille = null);

/// <summary>Devis des projets (module Devis) ou des ventes directes (module Négoce), pour la liste des devis du Centre d'infos.</summary>
public interface ISyntheseDevis
{
    string Source { get; }

    /// <summary>Tous les devis, versions remplacées comprises (<see cref="DevisSynthese.Remplace"/>).</summary>
    Task<IReadOnlyList<DevisSynthese>> DevisAsync(string? entite, CancellationToken ct = default);
}

/// <param name="ClientId">Client d'un devis de vente directe ; null pour un devis de projet (le client est celui du projet).</param>
/// <param name="Etat">État propre à la source (brouillon, envoye, valide... ; ouvert, accepte, refuse, annule en vente directe).</param>
/// <param name="Confirme">Devis validé (projet) ou accepté (vente directe).</param>
/// <param name="Surface">Surface totale chiffrée (m²) ; zéro en vente directe.</param>
public record DevisSynthese(string Source, Guid Id, string Numero, int Version, string? Variante, string Entite, Guid? ProjetId, Guid? ClientId, string Etat,
    string EtatLibelle, bool Confirme, bool Remplace, DateOnly DateDevis, DateTime? EnvoyeLe, DateTime? ValideLe, decimal NetHT, decimal TotalTTC,
    string? CommercialNom, decimal Surface);
