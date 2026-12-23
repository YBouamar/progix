using System.Security.Cryptography;
using System.Text;
using Progix.SharedKernel;

namespace Progix.Modules.Partenaires.Domain;

public static class EtatsLien
{
    public const string EnAttente = "en_attente";
    public const string Rempli = "rempli";
    public const string Annule = "annule";
    /// <summary>Calculé d'après la date, jamais enregistré.</summary>
    public const string Expire = "expire";
}

/// <summary>
/// Lien envoyé à un client pour qu'il saisisse ses informations sans compte (décidé le 2026-12-23) : valable sept jours, un seul envoi.
/// Le jeton n'est jamais enregistré, seule son empreinte l'est : la base ne permet pas de reconstituer un lien.
/// </summary>
public class DemandeInformations : Entity
{
    public const int JoursDeValidite = 7;

    public string Empreinte { get; set; } = "";
    /// <summary>Repère interne (« Villa Modèle »), jamais montré au client.</summary>
    public string? Repere { get; set; }
    /// <summary>Fiche à compléter ; null pour un nouveau client.</summary>
    public Guid? PartenaireId { get; set; }
    public string Etat { get; set; } = EtatsLien.EnAttente;
    public DateTime ExpireLe { get; set; }
    public Guid CreeParId { get; set; }
    public string CreePar { get; set; } = "";
    public DateTime? RempliLe { get; set; }
    public DateTime? AnnuleLe { get; set; }
    public string? AnnulePar { get; set; }

    public string EtatAu(DateTime maintenant) => Etat == EtatsLien.EnAttente && ExpireLe <= maintenant ? EtatsLien.Expire : Etat;

    /// <summary>Jeton de 32 octets aléatoires, en base64url.</summary>
    public static string NouveauJeton() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string EmpreinteDe(string jeton) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(jeton))).ToLowerInvariant();
}

public static class EtatsReception
{
    /// <summary>L'ICE ou la CIN reçu appartient déjà à une autre fiche : rien n'a été créé ni modifié.</summary>
    public const string Doublon = "doublon";
    /// <summary>Des différences attendent d'être acceptées ou refusées.</summary>
    public const string Propositions = "propositions";
    public const string Traitee = "traitee";
    public const string Ecartee = "ecartee";

    public static readonly string[] ATraiter = [Doublon, Propositions];
}

/// <summary>Ce qu'un client a envoyé par son lien, et ce qu'il en a été fait.</summary>
public class ReceptionInformations : Entity
{
    /// <summary>Contenu et propositions s'effacent ce nombre de jours après le traitement.</summary>
    public const int JoursDeConservation = 30;

    public Guid DemandeId { get; set; }
    public string Etat { get; set; } = EtatsReception.Traitee;
    /// <summary>Informations reçues, null une fois effacées.</summary>
    public InformationsRecues? Contenu { get; set; }
    public List<Proposition> Propositions { get; set; } = [];
    public List<FicheConcernee> Fiches { get; set; } = [];
    public DateTime? TraiteeLe { get; set; }
    /// <summary>Null quand la réception n'a demandé aucun geste.</summary>
    public string? TraiteePar { get; set; }
}

/// <summary>Fiche créée, complétée ou rapprochée par une réception.</summary>
public sealed record FicheConcernee(Guid PartenaireId, string Action)
{
    public const string Creee = "creee";
    public const string Completee = "completee";
    public const string Rapprochee = "rapprochee";
}

/// <summary>Valeur reçue qui diffère de la fiche : une personne l'accepte ou la refuse.</summary>
public sealed record Proposition(Guid Id, Guid PartenaireId, string Champ, string Valeur, string Etat = Proposition.EnAttente, string? Par = null, DateTime? Le = null)
{
    public const string EnAttente = "en_attente";
    public const string Acceptee = "acceptee";
    public const string Refusee = "refusee";
    /// <summary>Catégorie et identité d'un bloc : passer d'une personne physique à une société change tous ces champs ensemble.</summary>
    public const string Identite = "identite";
}

/// <summary>Partenaire cité par le client : un nom et des coordonnées, aucun identifiant légal.</summary>
public sealed record PartenaireRecu(string? Nom = null, string? Adresse = null, string? Telephone = null, string? Email = null);

/// <summary>
/// Liste fermée de ce que le formulaire public peut envoyer. Le type de client, l'exonération de TVA, son attestation, l'archivage et les
/// contacts n'y figurent pas : ils ne viennent jamais du client.
/// </summary>
public sealed record InformationsRecues(string? Nature = null,
    string? RaisonSociale = null, string? Ice = null, string? Rc = null, string? IdentifiantFiscal = null, string? Patente = null,
    string? Civilite = null, string? NomFamille = null, string? Prenom = null, string? Cin = null, string? Nationalite = null, DateOnly? DateNaissance = null, string? LieuNaissance = null,
    string? Adresse = null, string? Ville = null, string? Telephone = null, string? Email = null,
    PartenaireRecu? BureauEtudes = null, PartenaireRecu? BureauControle = null, PartenaireRecu? Architecte = null, PartenaireRecu? Laboratoire = null);
