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
}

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

    /// <summary>Vérifie le mot de passe d'un utilisateur, pour les signatures.</summary>
    Task<bool> VerifierMotDePasseAsync(Guid userId, string motDePasse);

    /// <summary>Fonctions existantes (code et libellé), pour choisir qui réalise une étape d'activité.</summary>
    Task<IReadOnlyList<FonctionResume>> FonctionsAsync(CancellationToken ct = default);
}

public record FonctionResume(string Code, string Label);

public record UtilisateurFiche(Guid Id, string Nom, string Role);

/// <summary>Présence d'une personne dans l'entreprise : sert au calcul des mois travaillés.</summary>
public record Presence(Guid Id, string Nom, string Role, bool Actif, DateOnly? Arrivee, DateOnly? Depart);

/// <summary>Résumé d'un partenaire : nom, type et contact principal.</summary>
/// <param name="EntiteGroupe">Code de l'entité du groupe que représente la fiche (cession entre sociétés), sinon null.</param>
public record PartenaireFiche(Guid Id, string Nom, string Type, string? Contact, bool ExonereTva, string? EntiteGroupe = null);

/// <summary>
/// Identité légale d'un client. <c>Manques</c> liste les mentions obligatoires absentes pour facturer ou établir un contrat (ICE, registre de commerce) ;
/// l'identifiant fiscal et la patente (ITP) n'empêchent ni l'un ni l'autre. <c>Type</c> : type du partenaire (client_final, bet, sous_traitant...).
/// </summary>
public record PartenaireLegal(Guid Id, string Nom, string Nature, string? Identifiants, string? Adresse, bool ExonereTva, IReadOnlyList<string> Manques, string? Type = null);

/// <summary>Accès en lecture aux devis validés pour la facturation.</summary>
public interface IDevisLookup
{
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

/// <param name="PrixNet">Prix net au m² par dalle : prix du devis moins la remise au m².</param>
/// <param name="TotalTTC">Montant TTC du devis : c'est le « commandé » du reste dû.</param>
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
    /// <summary>Projets non supprimés absents de la liste donnée (ceux qui ont déjà un devis), les plus récents d'abord : les devis à créer.</summary>
    Task<IReadOnlyList<ProjetSansDevis>> SansDevisAsync(IReadOnlyCollection<Guid> avecDevis, CancellationToken ct = default);
    /// <summary>Vrai si la personne suit aujourd'hui le chantier du projet : chef de chantier affecté, ou chef de région d'un chef de chantier affecté.</summary>
    Task<bool> AccesChantierAsync(Guid projetId, Guid userId, CancellationToken ct = default);
    /// <summary>Vrai si la personne est l'ingénieur en charge du projet (ingénieur de réalisation de l'équipe), qui pilote les services (lot 5).</summary>
    Task<bool> IngenieurEnChargeAsync(Guid projetId, Guid userId, CancellationToken ct = default) => Task.FromResult(false);
    /// <summary>Projets d'une activité (supprimés compris), pour filtrer tableaux de bord et listes par activité.</summary>
    Task<IReadOnlyCollection<Guid>> ProjetsDeActiviteAsync(string activite, CancellationToken ct = default) => Task.FromResult<IReadOnlyCollection<Guid>>([]);
    /// <summary>Maîtrise d'œuvre du projet : bureau d'études, bureau de contrôle, architecte, laboratoire.</summary>
    Task<IReadOnlyList<Intervenant>> IntervenantsAsync(Guid projetId, CancellationToken ct = default);
}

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

    /// <summary>Vrai si seules les images sont acceptées (photos de chantier).</summary>
    bool ImagesSeulement => false;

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
}

/// <summary>Accès en lecture aux fichiers déposés pour les autres modules.</summary>
public interface IFichiersLookup
{
    /// <summary>Catégories ayant au moins un fichier pour cette cible.</summary>
    Task<IReadOnlyList<string>> CategoriesAsync(string contexte, Guid cibleId, CancellationToken ct = default);
    Task<int> NombreAsync(string contexte, Guid cibleId, CancellationToken ct = default);
}

/// <summary>Contenu des fichiers pour les autres modules : lire une pièce déposée, déposer une pièce produite par l'application.</summary>
public interface IFichiersContenu
{
    /// <summary>Fichiers complets et non supprimés d'une cible, les plus récents d'abord.</summary>
    Task<IReadOnlyList<FichierResume>> ListerAsync(string contexte, Guid cibleId, string? categorie, CancellationToken ct = default);

    /// <summary>Contenu d'un fichier, copié en mémoire, ou null s'il n'existe pas dans ce contexte.</summary>
    Task<(FichierResume Fichier, MemoryStream Contenu)?> LireAsync(string contexte, Guid id, CancellationToken ct = default);

    /// <summary>Dépose un fichier produit par l'application, au nom de la personne qui l'a demandé. Les droits sont vérifiés par l'appelant.</summary>
    Task<FichierResume> DeposerAsync(string contexte, Guid cibleId, string? categorie, string nom, string contentType, MemoryStream contenu, ClaimsPrincipal par, CancellationToken ct = default);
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
    /// Surface d'une dalle modifiée depuis un devis en brouillon : la dalle reste la seule source de la surface.
    /// Renvoie le motif de refus (projet supprimé, surface invalide, dalle chiffrée dans un autre devis émis), ou null si la surface est enregistrée.
    /// </summary>
    Task<string?> ModifierSurfaceDalleAsync(Guid projetId, Guid dalleId, decimal surface, CancellationToken ct = default);

    /// <summary>Reprise : le commercial choisi jusqu'ici sur un devis devient celui du projet, si le projet n'en a pas encore.</summary>
    Task DefinirCommercialSiAbsentAsync(Guid projetId, Guid commercialId, string commercialNom, CancellationToken ct = default);
}

/// <param name="CommercialId">Agent commercial du projet, choisi sur le projet ; les devis le reprennent.</param>
public record ProjetResume(Guid Id, string Code, string Libelle, string Entite, Guid ClientId, string TypeConstruction,
    bool Supprime, IReadOnlyList<DalleResume> Dalles, bool Bloque = false, string? Ville = null,
    Guid? CommercialId = null, string? CommercialNom = null, string? TypeLabel = null, decimal? ForfaitPropre = null, decimal? ForfaitType = null, string? Statut = null,
    string Activite = "post_tension", string? ActiviteLibelle = null, bool Prestation = false)
{
    /// <summary>Projet d'une activité hors post-tension (lot 4 BECOMAR) : son devis a un prix au m² saisi par zone, sans données ADAPT.</summary>
    public bool HorsPostTension => Activite != "post_tension";

    /// <summary>Projet lancé : en réalisation ou terminé. Un devis peut encore s'y ajouter, en variante, et être validé par le client.</summary>
    public bool Lance => Statut is "realisation" or "termine";

    /// <summary>Forfait imposé au devis (DH/m²) : celui du projet, sinon celui de son type de construction ; null si la grille par surface s'applique.</summary>
    public decimal? ForfaitImpose => ForfaitPropre is > 0 ? ForfaitPropre : ForfaitType is > 0 ? ForfaitType : null;
}

/// <param name="Conforme">Avis de conformité d'une dalle réalisée : vrai, faux, ou null tant qu'il n'est pas donné.</param>
/// <param name="SurfaceCommande">Surface totale saisie sur la commande usine : celle du bon de livraison et de la facture.</param>
/// <param name="AdaptPreExecution">Exports ADAPT de la pré-exécution, distincts de ceux du devis.</param>
public record DalleResume(Guid Id, string Reference, string Emplacement, decimal Surface, int EtapesFaites = 0, bool? Conforme = null,
    AdaptResume? Adapt = null, decimal? SurfaceCommande = null, AdaptResume? AdaptPreExecution = null);

/// <summary>Données ADAPT d'une dalle, telles qu'un devis les reprend.</summary>
/// <param name="AvecPt">PTTotal lu : ratio actif et câbles connus. Les deux exports peuvent arriver séparément.</param>
/// <param name="AvecRebar">RebarTotal lu : ratio passif connu.</param>
public record AdaptResume(decimal RatioActif, decimal RatioPassif, IReadOnlyList<SystemeAdaptResume> Systemes, bool AvecPt = true, bool AvecRebar = true);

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
    string? Activite = null, string RemiseType = "m2", decimal RemiseValeur = 0)
{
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
public record DevisDocumentLigne(string Reference, string Emplacement, decimal Surface, decimal RatioActif, decimal RatioPassif, decimal PrixM2, decimal MontantHT, decimal? RatioPassifMoyen = null, bool EtageCommun = true,
    string Unite = "m²", decimal? Quantite = null);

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

/// <param name="Type">devis, bl, facture ou avoir.</param>
/// <param name="Reference">Document parent à rappeler (facture d'un avoir, commande d'un bon), sinon null.</param>
public record DocumentVentePdf(string Type, string Numero, string Entite, DateOnly Date, DateOnly? Echeance, string ClientNom, string? ClientAdresse, string? ClientIdentifiants,
    string? ProjetCode, string? Reference, decimal TauxTva, IReadOnlyList<LigneVentePdf> Lignes, decimal TotalHt, decimal TotalTva, decimal TotalTtc,
    string? Notes, bool Annule, string? MotifAnnulation, string SignePar, DateTime SigneLe);

public record LigneVentePdf(string Code, string Designation, string Unite, decimal Quantite, decimal PrixUnitaire, decimal MontantHt);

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
