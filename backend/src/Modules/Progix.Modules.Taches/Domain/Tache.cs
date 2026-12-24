using System.Linq.Expressions;
using Progix.SharedKernel;

namespace Progix.Modules.Taches.Domain;

public static class EtatsTache
{
    public const string EnAttente = "en_attente";
    public const string EnCours = "en_cours";
    public const string Realisee = "realisee";
    public const string Annulee = "annulee";

    /// <summary>Ni réalisée ni annulée : seules ces tâches ont des alertes et se modifient.</summary>
    public static readonly string[] Ouvertes = [EnAttente, EnCours];

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [EnAttente] = "En attente", [EnCours] = "En cours", [Realisee] = "Réalisée", [Annulee] = "Annulée",
    };
}

public static class PrioritesTache
{
    public const string Basse = "basse";
    public const string Normale = "normale";
    public const string Haute = "haute";

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string> { [Haute] = "Haute", [Normale] = "Normale", [Basse] = "Basse" };
}

/// <summary>Alerte sur l'échéance, au jour et à l'heure du Maroc. « Proche » : aujourd'hui ou demain.</summary>
public static class AlerteTache
{
    public const string Aucune = "aucune";
    public const string Proche = "proche";
    public const string Retard = "retard";

    public static string Pour(DateOnly? echeance, TimeOnly? heure, string etat, DateTime maintenant)
    {
        if (echeance is not { } e || !EtatsTache.Ouvertes.Contains(etat)) return Aucune;
        var jour = DateOnly.FromDateTime(maintenant);
        return e < jour || (e == jour && heure < TimeOnly.FromDateTime(maintenant)) ? Retard : e <= jour.AddDays(1) ? Proche : Aucune;
    }

    /// <summary>Moment où l'alerte a commencé : la veille de l'échéance, ou l'instant où elle est dépassée.</summary>
    public static DateTime DebutUtc(string alerte, DateOnly echeance, TimeOnly? heure) =>
        alerte != Retard ? HeureMaroc.DebutUtc(echeance.AddDays(-1))
        : heure is { } h ? HeureMaroc.InstantUtc(echeance, h)
        : HeureMaroc.DebutUtc(echeance.AddDays(1));
}

/// <summary>
/// Tâche d'un utilisateur (décidé le 2026-12-24). Elle n'est visible que de son créateur, de son responsable et de ses acteurs secondaires :
/// ni le directeur ni l'administrateur ne la voient s'ils n'en sont pas. Rien ne s'efface : une tâche s'annule.
/// </summary>
public class Tache : Entity
{
    public const int TitreMax = 200;
    public const int TexteMax = 2000;
    public const int MotifMax = 500;

    /// <summary>Temps laissé à qui vient de cocher une tâche pour revenir en arrière.</summary>
    public static readonly TimeSpan DelaiRetour = TimeSpan.FromMinutes(1);

    public string Titre { get; set; } = "";
    public string? Description { get; set; }
    public Guid? ProjetId { get; set; }
    public DateOnly? Echeance { get; set; }
    public TimeOnly? Heure { get; set; }
    /// <summary>Moment où cette échéance a été fixée : un avis n'est jamais plus ancien qu'elle.</summary>
    public DateTime? EcheanceFixeeLe { get; set; }
    public string Priorite { get; set; } = PrioritesTache.Normale;
    public string Etat { get; set; } = EtatsTache.EnAttente;

    public Guid CreateurId { get; set; }
    public string CreateurNom { get; set; } = "";
    public Guid ResponsableId { get; set; }
    public string ResponsableNom { get; set; } = "";
    public DateTime DesigneLe { get; set; } = DateTime.UtcNow;
    public Guid DesigneParId { get; set; }
    public string DesignePar { get; set; } = "";
    public List<ActeurTache> Acteurs { get; set; } = [];
    public List<CommentaireTache> Commentaires { get; set; } = [];

    /// <summary>Réalisation ou annulation : quand, par qui, et l'état d'avant pour le retour en arrière.</summary>
    public DateTime? TermineeLe { get; set; }
    public Guid? TermineeParId { get; set; }
    public string? TermineePar { get; set; }
    public string? EtatAvant { get; set; }
    public string? AnnulationMotif { get; set; }

    /// <summary>Clé donnée par l'écran à la création : un double clic ou un nouvel essai ne crée pas une seconde tâche.</summary>
    public Guid CleCreation { get; set; } = Guid.NewGuid();
    /// <summary>Avance à chaque modification : une saisie faite sur une version dépassée est refusée.</summary>
    public int Version { get; set; } = 1;

    /// <summary>La seule règle de visibilité : toute lecture de tâche passe par elle.</summary>
    public static Expression<Func<Tache, bool>> VisiblePour(Guid moi) =>
        t => t.CreateurId == moi || t.ResponsableId == moi || t.Acteurs.Any(a => a.UserId == moi);

    /// <summary>Personnes à prévenir d'un changement : elles seules.</summary>
    public HashSet<Guid> Concernes() => [CreateurId, ResponsableId, .. Acteurs.Select(a => a.UserId)];

    public bool Gere(Guid moi) => CreateurId == moi || ResponsableId == moi;

    /// <summary>Le créateur et le responsable font tout changement d'état ; un acteur secondaire commence ou réalise.</summary>
    public bool PeutPasser(Guid moi, string vers) =>
        Gere(moi) || (vers is EtatsTache.EnCours or EtatsTache.Realisee && Acteurs.Any(a => a.UserId == moi));

    public string? RefusModifier() => Etat switch
    {
        EtatsTache.Realisee => "Cette tâche est réalisée : rouvrez-la avant de la modifier.",
        EtatsTache.Annulee => "Cette tâche est annulée : rouvrez-la avant de la modifier.",
        _ => null,
    };

    public string? RefusPasser(string vers) =>
        !EtatsTache.Labels.ContainsKey(vers) ? "État inconnu." : vers == EtatsTache.EnAttente ? null : RefusModifier();

    public void Passer(string vers, Guid parId, string par, string? motif = null)
    {
        var termine = !EtatsTache.Ouvertes.Contains(vers);
        EtatAvant = termine ? Etat : null;
        Etat = vers;
        TermineeLe = termine ? DateTime.UtcNow : null;
        TermineeParId = termine ? parId : null;
        TermineePar = termine ? par : null;
        AnnulationMotif = vers == EtatsTache.Annulee ? motif : null;
    }

    public bool PeutRevenir(Guid moi, DateTime maintenantUtc) =>
        Etat == EtatsTache.Realisee && TermineeParId == moi && EtatAvant is not null && maintenantUtc - TermineeLe <= DelaiRetour;

    public void Revenir() => Passer(EtatAvant ?? EtatsTache.EnAttente, Guid.Empty, "");
}

/// <summary>Acteur secondaire d'une tâche. Son nom est gardé : un compte désactivé ensuite reste affiché.</summary>
public class ActeurTache
{
    public Guid TacheId { get; set; }
    public Guid UserId { get; set; }
    public string UserNom { get; set; } = "";
    public DateTime AjouteLe { get; set; } = DateTime.UtcNow;
    public Guid AjouteParId { get; set; }
    public string AjoutePar { get; set; } = "";
}

/// <summary>Commentaire : ni modifié ni supprimé.</summary>
public class CommentaireTache
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TacheId { get; set; }
    public Guid AuteurId { get; set; }
    public string AuteurNom { get; set; } = "";
    public string Texte { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Dernière ouverture d'une tâche par une personne : ses avis plus anciens s'effacent de la cloche.</summary>
public class LectureTache
{
    public Guid TacheId { get; set; }
    public Guid UserId { get; set; }
    public DateTime LuLe { get; set; } = DateTime.UtcNow;
}
