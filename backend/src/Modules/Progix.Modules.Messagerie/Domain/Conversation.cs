using System.Linq.Expressions;

namespace Progix.Modules.Messagerie.Domain;

/// <summary>
/// Conversation entre utilisateurs (décidée le 2026-12-24) : à deux, ou en groupe. Seuls ses participants la lisent : ni le directeur ni
/// l'administrateur ne la voient s'ils n'en sont pas.
/// </summary>
public class Conversation
{
    public const int NomMax = 100;
    /// <summary>Créateur compris.</summary>
    public const int GroupeMin = 3;

    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Conversation à deux : les deux identifiants, toujours dans le même ordre. Unique en base. Absente pour un groupe.</summary>
    public string? Paire { get; set; }
    public string? Nom { get; set; }

    public Guid CreateurId { get; set; }
    /// <summary>Clé donnée par l'écran à la création d'un groupe : un double clic n'en crée pas un second.</summary>
    public Guid CleCreation { get; set; } = Guid.NewGuid();
    /// <summary>Personne qui gère le groupe : le créateur, puis le plus ancien participant après son départ.</summary>
    public Guid? GerantId { get; set; }

    /// <summary>Numéro du dernier message : l'ordre du fil ne dépend pas d'une horloge.</summary>
    public long DernierNumero { get; set; }
    public List<Participant> Participants { get; set; } = [];

    public bool EstGroupe => Paire is null;

    public static string CleDePaire(Guid a, Guid b) => a.CompareTo(b) < 0 ? $"{a:N}:{b:N}" : $"{b:N}:{a:N}";

    /// <summary>La règle de visibilité d'une conversation : en être participant aujourd'hui.</summary>
    public static Expression<Func<Conversation, bool>> VisiblePour(Guid moi) => c => c.Participants.Any(p => p.UserId == moi);

    /// <summary>Gérant du moment : le gérant désigné, ou le plus ancien participant actif si son compte est désactivé.</summary>
    public Guid? GerantActuel(IReadOnlySet<Guid> actifs) =>
        GerantId is { } g && actifs.Contains(g) && Participants.Any(p => p.UserId == g) ? g : PlusAncien(Participants.Where(p => actifs.Contains(p.UserId)));

    /// <summary>À appeler après le départ d'un participant : s'il gérait le groupe, le plus ancien le remplace, compte actif d'abord.</summary>
    public void RemplacerGerant(IReadOnlySet<Guid> actifs)
    {
        if (Participants.All(p => p.UserId != GerantId)) GerantId = GerantActuel(actifs) ?? PlusAncien(Participants);
    }

    private static Guid? PlusAncien(IEnumerable<Participant> parmi) => parmi.OrderBy(p => p.DepuisNumero).ThenBy(p => p.ArriveLe).ThenBy(p => p.UserId).FirstOrDefault()?.UserId;
}

/// <summary>Participant actuel. Une personne partie ou retirée n'a plus de ligne ; revenue, elle lit à partir de son retour.</summary>
public class Participant
{
    public Guid ConversationId { get; set; }
    public Guid UserId { get; set; }
    /// <summary>Nom gardé : un compte désactivé ensuite reste affiché.</summary>
    public string UserNom { get; set; } = "";
    public DateTime ArriveLe { get; set; } = DateTime.UtcNow;
    /// <summary>La personne lit les messages de numéro supérieur, eux seuls.</summary>
    public long DepuisNumero { get; set; }
    public long LuNumero { get; set; }
    public bool Sourdine { get; set; }
}

/// <summary>Message d'une conversation, ou ligne du fil (« evenement ») : création, arrivée, départ, nouveau nom.</summary>
public class Message
{
    public const int TexteMax = 4000;
    public const int FichiersMax = 10;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public Conversation? Conversation { get; set; }
    public long Numero { get; set; }
    public bool Evenement { get; set; }
    public Guid AuteurId { get; set; }
    public string AuteurNom { get; set; } = "";
    public string? Texte { get; set; }
    public int Fichiers { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Message supprimé par son auteur : texte et fichiers sont effacés, la place reste.</summary>
    public DateTime? SupprimeLe { get; set; }
    /// <summary>Identifiant d'envoi donné par l'appareil : le même envoi répété ne crée pas un second message.</summary>
    public Guid Cle { get; set; } = Guid.NewGuid();

    /// <summary>La règle de visibilité d'un message : être participant de sa conversation, et arrivé avant lui.</summary>
    public static Expression<Func<Message, bool>> VisiblePour(Guid moi) => m => m.Conversation!.Participants.Any(p => p.UserId == moi && m.Numero > p.DepuisNumero);

    public void Effacer()
    {
        Texte = null;
        Fichiers = 0;
        SupprimeLe = DateTime.UtcNow;
    }
}

/// <summary>Fichiers déposés avant l'envoi de leur message, visibles de leur seul auteur. À l'envoi, le message en reprend l'identifiant.</summary>
public class DepotFichiers
{
    public static readonly TimeSpan Conservation = TimeSpan.FromDays(2);

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AuteurId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
