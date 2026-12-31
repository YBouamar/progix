using System.Security.Claims;

namespace Progix.SharedKernel;

/// <summary>Accès en lecture aux clients et partenaires pour les autres modules.</summary>
public interface IPartenairesLookup
{
    Task<IReadOnlyDictionary<Guid, string>> NomsAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
    Task<IReadOnlyList<Guid>> RechercherAsync(string texte, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, PartenaireFiche>> FichesAsync(IEnumerable<Guid> ids, CancellationToken ct = default);

    /// <summary>Parmi ces fiches, celles qui sont supprimées : elles gardent leur nom sur l'existant, mais ne se choisissent plus.</summary>
    Task<IReadOnlyList<Guid>> SupprimesAsync(IEnumerable<Guid> ids, CancellationToken ct = default);

    /// <summary>Identité légale d'un client, pour les contrats et les factures.</summary>
    Task<PartenaireLegal?> LegalAsync(Guid id, CancellationToken ct = default);

    /// <summary>État civil ou identité de société, pour rédiger un contrat ou un courrier.</summary>
    Task<IReadOnlyDictionary<Guid, PartenaireIdentite>> IdentitesAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
}

/// <summary>Projets non supprimés où une fiche sert de client, de propriétaire ou d'intervenant : ils empêchent sa suppression.</summary>
public interface IProjetsDuPartenaire
{
    /// <summary>Codes de ces projets, triés.</summary>
    Task<IReadOnlyList<string>> CodesActifsAsync(Guid partenaireId, CancellationToken ct = default);
}

public record PartenaireIdentite(Guid Id, string Nom, string Nature, string? Adresse, string? Ville, string? Telephone, string? Rc, string? Ice,
    string? Civilite, string? Nationalite, DateOnly? DateNaissance, string? LieuNaissance, string? Cin);

/// <summary>Accès en lecture aux utilisateurs pour les autres modules.</summary>
public interface IUtilisateursLookup
{
    /// <summary>Utilisateurs actifs ayant l'un des rôles demandés, triés par nom.</summary>
    Task<IReadOnlyList<UtilisateurFiche>> ParRolesAsync(IEnumerable<string> roles, CancellationToken ct = default);

    /// <summary>Personnes ayant l'un des rôles demandés, comptes désactivés compris, avec leurs dates d'arrivée et de départ.</summary>
    Task<IReadOnlyList<Presence>> PresencesAsync(IEnumerable<string> roles, CancellationToken ct = default);

    /// <summary>Tous les comptes actifs, toutes fonctions, triés par nom, avec le libellé de leur fonction : pour taguer une personne.</summary>
    Task<IReadOnlyList<UtilisateurActif>> ActifsAsync(CancellationToken ct = default);

    /// <summary>Vérifie le mot de passe d'un utilisateur, pour les signatures.</summary>
    Task<bool> VerifierMotDePasseAsync(Guid userId, string motDePasse);
}

public record UtilisateurFiche(Guid Id, string Nom, string Role);

/// <param name="Fonction">Libellé de la fonction, y compris une fonction créée.</param>
public record UtilisateurActif(Guid Id, string Nom, string Fonction);

/// <summary>Présence d'une personne dans l'entreprise : sert au calcul des mois travaillés.</summary>
public record Presence(Guid Id, string Nom, string Role, bool Actif, DateOnly? Arrivee, DateOnly? Depart);

/// <summary>Résumé d'un partenaire : nom, type et contact principal.</summary>
public record PartenaireFiche(Guid Id, string Nom, string Type, string? Contact, bool ExonereTva);

/// <summary>
/// Identité légale d'un client. <c>Manques</c> liste les mentions obligatoires absentes pour facturer ou établir un contrat (ICE, registre de commerce) ;
/// l'identifiant fiscal et la patente (ITP) n'empêchent ni l'un ni l'autre.
/// </summary>
public record PartenaireLegal(Guid Id, string Nom, string Nature, string? Identifiants, string? Adresse, bool ExonereTva, IReadOnlyList<string> Manques);

/// <summary>Accès en lecture aux devis validés pour la facturation.</summary>
public interface IDevisLookup
{
    /// <summary>Projets dont un devis en cours ou validé (ni remplacé, ni annulé) désigne cette personne comme ingénieur du devis.</summary>
    Task<IReadOnlyList<Guid>> ProjetsDeLIngenieurAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<DevisValide>> ValidesAsync(Guid projetId, CancellationToken ct = default);
    /// <summary>Projets apportés par un agent commercial : ceux dont un devis non annulé le désigne.</summary>
    Task<IReadOnlyList<Guid>> ProjetsDuCommercialAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Devis envoyé, expiré ou validé (dernière version, non annulée) qui chiffre la dalle sur une autre surface : « DEV-00001-2026 v2 », ou null.
    /// Une modification de surface impose alors une nouvelle version du devis.
    /// </summary>
    Task<string?> DevisSurAutreSurfaceAsync(Guid dalleId, decimal surface, CancellationToken ct = default);
}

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

/// <summary>
/// Ce qui empêche de changer le type d'ouvrage d'un projet (décidé le 2026-12-31) : côté devis, un devis ou une pré-exécution déjà chiffrés.
/// La réponse est une phrase prête à afficher, ou null.
/// </summary>
public interface IVerrouTypeOuvrage
{
    Task<string?> RefusAsync(Guid projetId, CancellationToken ct = default);
}

/// <summary>Ce qui retient un élément paramétré dans un module : un libellé prêt à afficher après le nombre (« projet(s) ») et un nombre.</summary>
public record UsageReferentiel(string Libelle, int Nombre);

/// <summary>
/// Usage d'un commercial dans un module (projets, devis...) : sert à refuser sa suppression, qu'on remplace par une désactivation.
/// Chaque module qui référence un commercial l'implémente ; la liste est vide si le module n'en porte aucun.
/// </summary>
public interface IUsagesCommercial
{
    Task<IReadOnlyList<UsageReferentiel>> UsagesAsync(Guid commercialId, CancellationToken ct = default);
}

/// <param name="PrixNet">Prix unitaire net par dalle : prix du devis moins la remise de la dalle. Au m², ou pour la dalle entière si elle est au forfait.</param>
/// <param name="TotalTTC">Montant TTC du devis : c'est le « commandé » du reste dû.</param>
/// <param name="AuForfait">Dalles chiffrées par leurs poutres (projet Poutre) : livrées et facturées quantité 1, quelle que soit leur surface.</param>
public record DevisValide(Guid Id, string Numero, int Version, DateTime ValideLe, decimal NetHT, IReadOnlyDictionary<Guid, decimal> PrixNet, decimal TotalTTC = 0,
    IReadOnlySet<Guid>? AuForfait = null)
{
    public bool Forfaitaire(Guid dalleId) => AuForfait?.Contains(dalleId) == true;

    /// <summary>Quantité à valoriser au prix net : la surface, ou 1 pour une dalle au forfait.</summary>
    public decimal Quantite(Guid dalleId, decimal surface) => Forfaitaire(dalleId) ? 1 : surface;
}

/// <summary>Accès en lecture aux projets et à leurs dalles pour les autres modules.</summary>
public interface IProjetsLookup
{
    Task<ProjetResume?> ProjetAsync(Guid id, bool avecDalles = false, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, ProjetResume>> ProjetsAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
    /// <summary>Projets non supprimés d'un client, avec leurs dalles (fiche 360° du client).</summary>
    Task<IReadOnlyList<ProjetResume>> ParClientAsync(Guid clientId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ProjetResume>>([]);
    Task<IReadOnlyList<Guid>> RechercherAsync(string texte, CancellationToken ct = default);
    /// <summary>Projets non supprimés absents de la liste donnée (ceux qui ont déjà un devis), les plus récents d'abord : les devis à créer.</summary>
    Task<IReadOnlyList<ProjetSansDevis>> SansDevisAsync(IReadOnlyCollection<Guid> avecDevis, CancellationToken ct = default);
    /// <summary>Vrai si la personne suit aujourd'hui le chantier du projet : chef de chantier affecté, ou chef de région d'un chef de chantier affecté.</summary>
    Task<bool> AccesChantierAsync(Guid projetId, Guid userId, CancellationToken ct = default);
    /// <summary>Projets dont la personne est de l'équipe, comme ingénieur d'étude ou d'exécution : ce qu'un ingénieur suit dans ses avis.</summary>
    Task<IReadOnlySet<Guid>> SuivisAsync(Guid userId, CancellationToken ct = default);
    /// <summary>Maîtrise d'œuvre du projet : bureau d'études, bureau de contrôle, architecte, laboratoire.</summary>
    Task<IReadOnlyList<Intervenant>> IntervenantsAsync(Guid projetId, CancellationToken ct = default);
}

/// <summary>
/// Projets qu'une personne peut consulter, selon ses habilitations : tous avec le menu Projets ; avec le seul menu Chantier, tous aussi,
/// sauf pour un chef de chantier ou de région, limité à ses chantiers.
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

    /// <summary>Faux : pour cette personne, la cible et ses fichiers n'existent pas (404). Par défaut, tout utilisateur connecté les voit.</summary>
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
}

/// <summary>
/// Demande du planning dont vient un projet, tenue par le module Projets (décidé le 2026-12-23) : le module Devis la prévient de l'envoi d'un devis.
/// Sans demande liée, rien ne se passe.
/// </summary>
public interface IDemandesPlanning
{
    /// <summary>Un devis du projet vient d'être envoyé : la demande en cours passe à « Envoyée ». Une demande annulée ou déjà envoyée ne bouge pas.</summary>
    Task DevisEnvoyeAsync(Guid projetId, string par, CancellationToken ct = default);
}

/// <param name="CommercialId">Agent commercial du projet, choisi sur le projet ; les devis le reprennent.</param>
/// <param name="ChantierCommence">Réception du coffrage faite sur au moins une dalle.</param>
public record ProjetResume(Guid Id, string Code, string Libelle, string Entite, Guid ClientId, string TypeConstruction,
    bool Supprime, IReadOnlyList<DalleResume> Dalles, bool Bloque = false, string? Ville = null,
    Guid? CommercialId = null, string? CommercialNom = null, string? TypeLabel = null, decimal? ForfaitPropre = null, decimal? ForfaitType = null, string? Statut = null, bool ChantierCommence = false,
    string TypeOuvrage = TypesOuvrage.PostTension)
{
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
/// La case s'applique partout où l'on propose un nombre d'ancrages : lecture des exports ADAPT, aperçu des plans de câblage
/// et import d'un fichier de tendons sans colonne d'ancrages.
/// </summary>
public static class AncragesDalle
{
    public static int ParTendon(bool doubler) => doubler ? 2 : 1;
}

/// <summary>
/// Écarts entre le devis validé et la pré-exécution d'un projet (décidé le 2026-12-17), tenus par le module Devis.
/// Le module Projets le prévient quand une dalle change (surface, ancrages, exports ADAPT) : les écarts sont relevés, les dépassements signalés.
/// </summary>
public interface IControleEcarts
{
    Task SynchroniserAsync(Guid projetId, CancellationToken ct = default);
}

/// <summary>
/// Dépassements du devis en pré-exécution (décidé le 2026-12-25), tenus par le module Devis : une dalle plus chère que son devis validé
/// attend l'accord du responsable administratif ou du chef de projet. Le module Projets l'interroge avant de la laisser passer à l'exécution ;
/// une erreur de lecture remonte, elle ne vaut jamais accord.
/// </summary>
public interface IDepassementsDevis
{
    /// <summary>Dalles du projet dont le dépassement attend un accord, d'après les montants du moment.</summary>
    Task<IReadOnlySet<Guid>> AValiderAsync(Guid projetId, CancellationToken ct = default);
}

public record PersonneEtude(Guid Id, string Nom);

/// <summary>Ingénieur d'étude d'un projet, tenu par le module Projets (2026-12-26) : c'est l'ingénieur de ses devis en brouillon.</summary>
public interface IIngenieurEtude
{
    /// <summary>
    /// Ingénieur d'étude du projet, ou null. À la création du premier devis d'un projet qui n'en a pas, l'ingénieur qui le crée le devient ;
    /// à défaut, le premier ingénieur encore actif de la demande du planning dont vient le projet.
    /// </summary>
    Task<PersonneEtude?> ActuelAsync(Guid projetId, bool premierDevis, Guid createurId, string createur, CancellationToken ct = default);
}

/// <summary>Où en est une dalle avec ses devis : le plus avancé de ceux qui la chiffrent, ni rejetés ni remplacés. Un devis expiré cède la place à un brouillon.</summary>
public enum DevisDeDalle { Aucun, Expire, EnCours, Envoye, Valide }

/// <summary>Devis et pré-exécution d'un projet, pour suivre son étude (2026-12-26). Une dalle absente n'est dans aucun devis en cours ou validé.</summary>
/// <param name="ValideLe">Dernière acceptation d'un devis encore validé, et qui l'a enregistrée.</param>
/// <param name="ChiffrageValide">Pré-exécution validée.</param>
/// <param name="Depassements">Dalles plus chères que leur devis, sans accord valable.</param>
public record EtudeDevis(IReadOnlyDictionary<Guid, DevisDeDalle> Dalles, DateTime? ValideLe, string? ValidePar, bool ChiffrageValide, IReadOnlySet<Guid> Depassements)
{
    public static readonly EtudeDevis Aucun = new(new Dictionary<Guid, DevisDeDalle>(), null, null, false, new HashSet<Guid>());
}

/// <summary>Étude des projets vue du module Devis (2026-12-26) : l'état des devis en lot pour la page Étude, et l'ingénieur d'étude repris sur les brouillons.</summary>
public interface IEtudesDevis
{
    /// <summary>État de plusieurs projets en une fois. Un projet sans devis est absent.</summary>
    /// <param name="projets">Projets et leurs dalles.</param>
    Task<IReadOnlyDictionary<Guid, EtudeDevis>> EtatsAsync(IReadOnlyDictionary<Guid, IReadOnlyList<DalleResume>> projets, CancellationToken ct = default);

    /// <summary>L'ingénieur d'étude du projet a changé : ses devis en brouillon le reprennent, relecture gardée ; les autres devis gardent le leur.</summary>
    Task SuivreIngenieurAsync(Guid projetId, Guid? userId, string? nom, string par, CancellationToken ct = default);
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
    bool AncienCalcul = false,
    bool ParPoutres = false)
{
    /// <summary>Remise par dalle à montrer ligne par ligne (2026-12-24) : au moins une dalle remisée, hors devis à l'ancien calcul.</summary>
    public bool RemiseParDalle => !AncienCalcul && Lignes.Any(l => l.RemiseM2 > 0);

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
public record DevisDocumentLigne(string Reference, string Emplacement, decimal Surface, decimal RatioActif, decimal RatioPassif, int PrixM2, decimal MontantHT, decimal? RatioPassifMoyen = null, bool EtageCommun = true,
    decimal RemiseM2 = 0, decimal PrixNet = 0, decimal MontantNet = 0, IReadOnlyList<PoutreDocument>? Poutres = null);

/// <summary>Poutre d'une dalle sur le devis remis au client : son nom et son prix.</summary>
public record PoutreDocument(string Nom, decimal Prix);

/// <summary>
/// Lecture d'un PTTotal d'ADAPT pour une poutre (un fichier par poutre), tenue par le module Projets : poids des aciers, puis par type
/// les ancrages (colonne « Stressing ends ») et la gaine (« Tendon/Duct Length »). Séparée de la saisie pour qu'une autre source puisse s'y brancher.
/// </summary>
public interface ILecturePoutre
{
    PoutreLueFichier Lire(string rtf);
}

/// <param name="Erreur">Motif de refus du fichier ; renseigné, le reste ne vaut rien.</param>
public record PoutreLueFichier(decimal Poids, IReadOnlyList<SystemeAdaptResume> Systemes, string? Erreur = null);

/// <summary>Fiches de chantier d'une dalle (auto-contrôle, mise en tension, injection), prêtes à imprimer.</summary>
public interface IFichesChantier
{
    Task<FicheChantier?> FicheAsync(Guid dalleId, string type, CancellationToken ct = default);
}

/// <param name="Figee">Vrai une fois l'étape validée : la fiche ne change plus et peut être signée.</param>
/// <param name="Lignes">Lignes du tableau ; une ligne d'une seule cellule est un titre de section.</param>
public record FicheChantier(string Type, string Titre, Guid DalleId, Guid ProjetId, string Reference, string Emplacement, int Etape, bool Figee, string? FaitPar, DateTime? FaitLe,
    string? Remarque, IReadOnlyList<KeyValuePair<string, string>> Entete, IReadOnlyList<string> Colonnes, IReadOnlyList<IReadOnlyList<string>> Lignes,
    IReadOnlyList<KeyValuePair<string, string>> Synthese, string? ClientNom, string? ClientSignature, IReadOnlyList<string> RolesSignature);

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
/// l'écran la lit par <c>GET /api/entites/themes</c>, les PDF la lisent ici.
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

// ---------------------------------------------------------------------------------------------------------------------------
// Synthèse (décidée le 2026-12-17) : états de consultation et d'impression réservés au directeur, au chef de projet et au responsable
// administratif (Policies.Synthese). Le module Synthèse n'a aucune table : il lit les autres modules par ces contrats.
// ---------------------------------------------------------------------------------------------------------------------------

/// <summary>Projets et avancement de leurs dalles, pour les états de synthèse (module Projets). Projets supprimés exclus.</summary>
public interface ISyntheseProjets
{
    /// <param name="entite">Société des projets ; null : les deux.</param>
    Task<IReadOnlyList<ProjetSynthese>> ProjetsAsync(string? entite, CancellationToken ct = default);
}

/// <param name="Statut">cree, etude, realisation ou termine.</param>
public record ProjetSynthese(Guid Id, string Code, string Libelle, string Entite, Guid ClientId, string Statut, string StatutLibelle, string? TypeLabel, string? Ville,
    Guid? CommercialId, string? CommercialNom, DateOnly DateCreation, bool Bloque, IReadOnlyList<DalleSynthese> Dalles)
{
    public decimal Surface => Dalles.Sum(d => d.Surface);
}

/// <param name="EtapesFaites">Étapes du suivi faites, de 0 à <paramref name="EtapesTotal"/> (11).</param>
/// <param name="EtapeCourante">Libellé de la prochaine étape à faire, ou null quand toutes sont faites.</param>
public record DalleSynthese(Guid Id, string Reference, string Emplacement, decimal Surface, int EtapesFaites, int EtapesTotal, string? EtapeCourante)
{
    public bool Commencee => EtapesFaites > 0;
    public bool Terminee => EtapesTotal > 0 && EtapesFaites >= EtapesTotal;
}

/// <summary>Devis et commandes des projets, pour les états de synthèse (module Devis).</summary>
public interface ISyntheseDevis
{
    /// <summary>Devis des projets donnés, toutes versions et tous états.</summary>
    Task<IReadOnlyList<DevisSynthese>> DevisAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default);

    /// <summary>Commande de chaque projet qui a au moins un devis validé : la somme de ses devis validés et le prix net de chaque dalle.</summary>
    Task<IReadOnlyDictionary<Guid, CommandeProjet>> CommandesAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default);
}

/// <param name="Etat">brouillon, envoye, expire, valide, annule (affiché « Rejeté ») ou remplace.</param>
public record DevisSynthese(Guid Id, string Numero, int Version, string? Variante, string Entite, Guid ProjetId, string Etat, DateOnly DateDevis, DateTime? EnvoyeLe,
    DateTime? ValideLe, DateTime? AnnuleLe, decimal NetHT, decimal TotalTTC, string? CommercialNom, decimal Surface = 0);

/// <summary>
/// Commande d'un projet : ses devis validés (le « commandé » du reste dû). <paramref name="PrixNet"/> donne le prix net au m² de chaque dalle commandée,
/// pris dans le devis validé le plus récent qui la contient (même règle que la facture).
/// </summary>
public record CommandeProjet(Guid ProjetId, decimal NetHT, decimal TotalTTC, DateTime PremiereValidation, IReadOnlyDictionary<Guid, decimal> PrixNet,
    IReadOnlySet<Guid>? AuForfait = null)
{
    public bool Forfaitaire(Guid dalleId) => AuForfait?.Contains(dalleId) == true;

    /// <summary>Quantité à valoriser au prix net : la surface, ou 1 pour une dalle au forfait.</summary>
    public decimal Quantite(Guid dalleId, decimal surface) => Forfaitaire(dalleId) ? 1 : surface;

    public IReadOnlyCollection<Guid> DallesCommandees => PrixNet.Keys.ToList();
}

/// <summary>Factures, règlements, bons de livraison, dépenses et situation financière des projets, pour les états de synthèse (module Facturation).</summary>
public interface ISyntheseFacturation
{
    /// <summary>Situation financière de chaque projet, mêmes règles que le bloc « Situation financière » de la fiche projet.</summary>
    Task<IReadOnlyList<SituationProjet>> SituationsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default);

    /// <summary>Factures émises, avec leurs avoirs et le réglé imputé par les paiements des dalles.</summary>
    Task<IReadOnlyList<FactureSynthese>> FacturesAsync(string? entite, CancellationToken ct = default);

    /// <summary>Règlements et remboursements (annulés et retournés impayés compris), datés de la période.</summary>
    Task<IReadOnlyList<ReglementSynthese>> ReglementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default);

    /// <summary>Bons de livraison émis, valorisés au prix net des devis validés.</summary>
    Task<IReadOnlyList<BonSynthese>> BonsAsync(string? entite, CancellationToken ct = default);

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
    decimal ResteSurFactures, decimal Depenses = 0)
{
    public decimal ResteDu => CommandeTTC - AvoirsTTC - EncaisseTTC;
    public decimal ResteAFacturer => Math.Max(0, CommandeTTC - FactureTTC);
}

/// <param name="Regle">Réglé imputé par les paiements des dalles (factures les plus anciennes d'abord).</param>
/// <param name="EffetsEnAttente">Effets reçus non échus, imputés de même : la facture reste due jusqu'à leur échéance.</param>
/// <param name="TauxTva">Taux de TVA de la facture, en pour cent (0 pour un client exonéré).</param>
/// <param name="Lignes">Lignes de la facture (une par dalle, ou la ligne d'acompte), pour les états par produit.</param>
public record FactureSynthese(Guid Id, string Numero, string Entite, Guid ProjetId, string ProjetCode, Guid ClientId, string ClientNom, DateOnly Date, DateOnly Echeance,
    decimal NetHT, decimal TotalTTC, decimal Regle, decimal EffetsEnAttente, IReadOnlyList<AvoirSynthese> Avoirs, decimal TauxTva = 0,
    IReadOnlyList<LigneFactureSynthese>? Lignes = null)
{
    /// <summary>Dalles facturées.</summary>
    public IEnumerable<Guid> Dalles => (Lignes ?? []).Where(l => l.DalleId is not null).Select(l => l.DalleId!.Value);

    /// <summary>Annulée par un avoir total non annulé.</summary>
    public bool Annulee => Avoirs.Any(a => a.Total && !a.Annule);
    public decimal AvoirsTTC => Avoirs.Where(a => !a.Annule).Sum(a => a.TotalTTC);
    public decimal AvoirsHT => Avoirs.Where(a => !a.Annule).Sum(a => a.MontantHT);
    /// <summary>Dû après avoirs moins réglé ; négatif en cas de trop-perçu.</summary>
    public decimal Reste => TotalTTC - AvoirsTTC - Regle;
}

public record AvoirSynthese(string Numero, DateOnly Date, decimal MontantHT, decimal TotalTTC, bool Total, bool Annule);

/// <summary>Ligne de facture : une dalle (surface, prix au m², montant HT) ou une ligne sans dalle (acompte).</summary>
public record LigneFactureSynthese(Guid? DalleId, string Libelle, decimal? Surface, decimal? PrixM2, decimal MontantHT);

/// <param name="Montant">Montant reçu, ou remboursé au client (<paramref name="Remboursement"/>).</param>
/// <param name="RetourneImpaye">Chèque ou effet retourné impayé par la banque : le règlement est annulé et reste visible comme impayé.</param>
public record ReglementSynthese(Guid Id, string Entite, Guid ProjetId, string ProjetCode, Guid ClientId, string ClientNom, DateOnly Date, string Mode, decimal Montant,
    string? Reference, string? Banque, DateOnly? EcheanceEffet, string? NumeroRecu, bool Remboursement, bool Annule, bool RetourneImpaye, DateOnly? RetourneLe, string? Motif,
    Guid? FactureId = null, IReadOnlyList<Guid>? Dalles = null)
{
    /// <summary>Un effet n'est encaissé qu'à sa date d'échéance.</summary>
    public bool EnAttente(DateOnly jour) => !Annule && !Remboursement && Mode == "effet" && EcheanceEffet > jour;

    /// <summary>Montant signé : un remboursement compte en négatif.</summary>
    public decimal Signe => Remboursement ? -Montant : Montant;
}

/// <param name="FactureId">Facture du bon, ou null tant qu'il n'est pas facturé (un avoir total le libère).</param>
/// <param name="MontantHT">Valeur au prix net du devis validé le plus récent de chaque dalle.</param>
/// <param name="MontantTTC">Valeur TTC estimée (TVA de 20 %, sauf client exonéré), comme la future facture.</param>
/// <param name="Lignes">Dalles du bon, chacune valorisée comme le bon.</param>
public record BonSynthese(Guid Id, string Numero, string Entite, Guid ProjetId, Guid ClientId, DateOnly Date, decimal Surface, Guid? FactureId,
    IReadOnlyList<Guid> Dalles, decimal MontantHT, decimal MontantTTC, IReadOnlyList<LigneBonSynthese>? Lignes = null);

/// <param name="Surface">Surface livrée : celle imprimée sur le bon (surface d'exécution figée à l'émission, celle de la dalle à défaut).</param>
/// <param name="MontantHT">Surface livrée au prix net de la dalle dans le devis validé le plus récent qui la contient.</param>
public record LigneBonSynthese(Guid DalleId, string Reference, string Emplacement, decimal Surface, decimal PrixNet, decimal MontantHT, bool AuForfait = false);

public record DepenseSynthese(Guid Id, string Entite, DateOnly Date, string Libelle, string? Categorie, decimal Montant, string Mode, Guid? ProjetId, string? ProjetCode,
    string? DalleReference);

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
