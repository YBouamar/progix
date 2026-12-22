using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>
/// Envoi des plans d'exécution d'une dalle au bureau de contrôle technique (décidé le 2026-12-22) : déclaré à partir d'un bordereau signé,
/// il attend la réponse du bureau (rapport joint, validé ou non). Une dalle a autant d'envois que nécessaire jusqu'à la validation,
/// un seul en attente à la fois. Rien ne s'efface : un envoi déclaré par erreur s'annule avec son motif.
/// </summary>
public class EnvoiBct : Entity
{
    /// <summary>Contexte de dépôt du rapport du bureau de contrôle, rattaché à l'envoi.</summary>
    public const string ContexteRapport = "rapport_bct";
    public const string Valide = "valide";
    public const string NonValide = "non_valide";
    public const int MotifMax = 1000;

    public Guid DalleId { get; set; }
    /// <summary>Rang de l'envoi pour la dalle : 1, 2, 3...</summary>
    public int Numero { get; set; }
    /// <summary>Bordereau envoyé (courrier du module Facturation) ; null pour un envoi repris d'avant le circuit.</summary>
    public Guid? BordereauId { get; set; }
    /// <summary>Version des plans envoyée.</summary>
    public char Lettre { get; set; }
    public DateOnly EnvoyeLe { get; set; }
    public string DeclarePar { get; set; } = "";
    /// <summary>Envoi noté avant le 2026-12-22 sur le dossier de plans : ni bordereau, ni rapport.</summary>
    public bool Repris { get; set; }

    // Réponse du bureau de contrôle.
    public string? Reponse { get; set; }
    public DateOnly? ReponseLe { get; set; }
    public string? Motif { get; set; }
    /// <summary>Fichier du rapport ; le même pour les dalles d'un bordereau qui ont reçu une réponse commune.</summary>
    public Guid? RapportId { get; set; }
    public string? ReponsePar { get; set; }
    public DateTime? ReponseSaisieLe { get; set; }

    public DateTime? AnnuleLe { get; set; }
    public string? AnnulePar { get; set; }
    public string? AnnuleMotif { get; set; }

    public bool EnAttente => Reponse is null && AnnuleLe is null;
}

/// <summary>Règles du circuit du bureau de contrôle, testables sans base.</summary>
public static class CircuitPlansBct
{
    public const string AGenerer = "a_generer";
    public const string ASigner = "a_signer";
    public const string Pret = "pret";
    public const string Envoyee = "envoyee";
    public const string NonValidee = "non_validee";
    public const string Validee = "validee";

    /// <param name="Label">Libellé prêt à afficher.</param>
    public record Situation(string Code, string Label);

    /// <summary>Bordereau au bureau de contrôle qui porte la dalle, avec la version des plans qu'il annonce.</summary>
    public record BordereauDalle(Guid Id, bool Signe, bool Annule, char? Lettre);

    /// <summary>L'étape 2 ne se valide plus à la main.</summary>
    public const string EtapeParReponse = "La validation du bureau de contrôle ne se coche plus : enregistrez sa réponse et son rapport dans l'onglet Exécution, l'étape se fait alors d'elle-même.";

    /// <summary>
    /// Bordereaux qui peuvent encore servir à un envoi de la dalle : ni annulés, ni déjà envoyés, et pour la version actuelle de ses plans.
    /// </summary>
    public static IReadOnlyList<BordereauDalle> Utilisables(char? version, IEnumerable<EnvoiBct> envois, IEnumerable<BordereauDalle> bordereaux)
    {
        var pris = envois.Where(e => e.AnnuleLe is null && e.BordereauId is not null).Select(e => e.BordereauId!.Value).ToHashSet();
        return bordereaux.Where(b => !b.Annule && !pris.Contains(b.Id) && b.Lettre == version).ToList();
    }

    /// <summary>Où en est la dalle avec le bureau de contrôle.</summary>
    public static Situation Etat(int etapesFaites, char? version, IReadOnlyCollection<EnvoiBct> envois, IEnumerable<BordereauDalle> bordereaux)
    {
        if (etapesFaites >= Etapes.ValidationBct) return new(Validee, "Validée par le BCT");
        if (envois.FirstOrDefault(e => e.EnAttente) is { } attente) return new(Envoyee, $"Envoyée au BCT le {attente.EnvoyeLe:dd/MM/yyyy}");
        var utilisables = Utilisables(version, envois, bordereaux);
        if (utilisables.Any(b => b.Signe)) return new(Pret, "Bordereau prêt");
        if (utilisables.Count > 0) return new(ASigner, "Bordereau à signer");
        // Une validation suivie d'un déverrouillage de l'étape 2 demande un nouvel envoi : la dalle repart du bordereau.
        return envois.Where(e => e.AnnuleLe is null).MaxBy(e => e.Numero) is { Reponse: EnvoiBct.NonValide } refus
            ? new(NonValidee, $"Non validée (n° {refus.Numero})") : new(AGenerer, "Bordereau à générer");
    }

    /// <summary>Situation d'une version des plans d'après son dernier envoi, ou null si elle n'est jamais partie.</summary>
    public static Situation? EtatVersion(char lettre, IEnumerable<EnvoiBct> envois) =>
        envois.Where(e => e.AnnuleLe is null && e.Lettre == lettre).MaxBy(e => e.Numero) switch
        {
            null => null,
            { Reponse: EnvoiBct.Valide } => new(Validee, "Validée par le BCT"),
            { Reponse: EnvoiBct.NonValide } e => new(NonValidee, $"Non validée (n° {e.Numero})"),
            var e => new(Envoyee, $"Envoyée au BCT le {e.EnvoyeLe:dd/MM/yyyy}"),
        };

    /// <summary>Un bordereau ne se génère que pour une dalle qui peut encore être envoyée.</summary>
    public static string? RefusBordereau(int etapesFaites, EnvoiBct? enAttente) =>
        etapesFaites >= Etapes.ValidationBct ? "ses plans sont déjà validés par le bureau de contrôle"
        : enAttente is not null ? $"l'envoi n° {enAttente.Numero} attend encore la réponse du bureau de contrôle"
        : null;

    /// <summary>Les plans envoyés ne changent pas tant que le bureau de contrôle n'a pas répondu.</summary>
    public static string PlansPartis(EnvoiBct attente) =>
        $"Les plans {attente.Lettre} sont au bureau de contrôle (envoi n° {attente.Numero}) : enregistrez sa réponse avant de les reprendre, ou annulez l'envoi s'il a été déclaré par erreur.";

    /// <summary>Date d'un envoi : pas dans le futur, pas avant celle du bordereau.</summary>
    public static string? RefusDateEnvoi(DateOnly? date, DateOnly bordereau, DateOnly aujourdhui) =>
        date is not { } d ? "La date d'envoi est obligatoire."
        : d > aujourdhui ? "La date d'envoi ne peut pas être dans le futur."
        : d < bordereau ? $"La date d'envoi ne peut pas précéder celle du bordereau ({bordereau:dd/MM/yyyy})."
        : null;

    /// <summary>Refus d'enregistrer la réponse d'un envoi, ou null. Le rapport se contrôle à part.</summary>
    public static string? RefusReponse(EnvoiBct e, bool valide, string? motif, DateOnly? date, DateOnly aujourdhui) =>
        e.AnnuleLe is not null ? $"L'envoi n° {e.Numero} est annulé."
        : e.Reponse is not null ? $"L'envoi n° {e.Numero} a déjà reçu sa réponse."
        : date is not { } d ? "La date de la réponse est obligatoire."
        : d > aujourdhui ? "La date de la réponse ne peut pas être dans le futur."
        : d < e.EnvoyeLe ? $"La réponse ne peut pas précéder l'envoi ({e.EnvoyeLe:dd/MM/yyyy})."
        : !valide && string.IsNullOrWhiteSpace(motif) ? "Le motif est obligatoire quand les plans ne sont pas validés."
        : motif?.Trim().Length > EnvoiBct.MotifMax ? $"Le motif ne dépasse pas {EnvoiBct.MotifMax} caractères."
        : null;
}
