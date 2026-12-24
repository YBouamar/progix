using Progix.Modules.Fichiers.Domain;
using Progix.Modules.Messagerie.Domain;
using Progix.Modules.Messagerie.Endpoints;
using Progix.SharedKernel;

namespace Progix.Tests.Messagerie;

/// <summary>Règles de la messagerie entre utilisateurs (décidée le 2026-12-24) : visibilité, paire unique, gérance d'un groupe.</summary>
public class ConversationTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid(), D = Guid.NewGuid();

    private static Conversation Groupe(params (Guid Id, long Depuis)[] personnes) => new()
    {
        Nom = "Chantier", CreateurId = A, GerantId = A, Participants = [.. personnes.Select(p => new Participant { UserId = p.Id, DepuisNumero = p.Depuis })],
    };

    [Fact]
    public void Seuls_les_participants_voient_la_conversation_et_les_messages_d_apres_leur_arrivee()
    {
        var g = Groupe((A, 0), (B, 5));
        bool Voit(Guid qui) => Conversation.VisiblePour(qui).Compile()(g);
        bool Lit(Guid qui, long numero) => Message.VisiblePour(qui).Compile()(new Message { Conversation = g, Numero = numero, AuteurId = C });
        Assert.Equal((true, true, false), (Voit(A), Voit(B), Voit(C)));
        Assert.Equal((true, false, true), (Lit(A, 1), Lit(B, 5), Lit(B, 6)));
        // Avoir écrit un message ne suffit pas à le lire : une personne partie ne lit plus rien.
        Assert.False(Lit(C, 6));
    }

    [Fact]
    public void Une_paire_a_la_meme_cle_dans_les_deux_sens()
    {
        Assert.Equal(Conversation.CleDePaire(A, B), Conversation.CleDePaire(B, A));
        Assert.NotEqual(Conversation.CleDePaire(A, B), Conversation.CleDePaire(A, C));
        Assert.Equal(65, Conversation.CleDePaire(A, B).Length);
    }

    [Fact]
    public void Le_plus_ancien_participant_actif_remplace_le_gerant_parti_ou_desactive()
    {
        var g = Groupe((A, 0), (B, 3), (C, 1), (D, 2));
        Assert.Equal(A, g.GerantActuel(new HashSet<Guid> { A, B, C, D }));
        // Compte du gérant désactivé : la relève est provisoire, la gérance ne change pas.
        Assert.Equal(C, g.GerantActuel(new HashSet<Guid> { B, C, D }));
        g.RemplacerGerant(new HashSet<Guid> { B, C, D });
        Assert.Equal(A, g.GerantId);
        g.Participants.RemoveAll(p => p.UserId == A);
        g.RemplacerGerant(new HashSet<Guid> { B, D });
        Assert.Equal(D, g.GerantId);
        g.Participants.Clear();
        g.RemplacerGerant(new HashSet<Guid>());
        Assert.Null(g.GerantId);
    }

    [Fact]
    public void L_extrait_tient_sur_une_ligne_et_ne_rend_rien_d_un_message_supprime()
    {
        Assert.Equal("a b", VuesMessagerie.Extrait(new Message { Texte = "a\n\n  b" }));
        Assert.Equal("Fichier joint", VuesMessagerie.Extrait(new Message { Texte = "", Fichiers = 1 }));
        Assert.Equal("3 fichiers joints", VuesMessagerie.Extrait(new Message { Texte = "", Fichiers = 3 }));
        var long_ = VuesMessagerie.Extrait(new Message { Texte = new string('x', 139) + "😀😀" });
        Assert.DoesNotContain(long_, char.IsSurrogate);
        var m = new Message { Texte = "secret", Fichiers = 2 };
        m.Effacer();
        Assert.Equal((null, 0, "Message supprimé"), (m.Texte, m.Fichiers, VuesMessagerie.Extrait(m)));
    }

    [Fact]
    public void Un_fichier_de_la_messagerie_est_reserve_les_autres_non()
    {
        Assert.True(new Fichier { Contexte = ContextesReserves.Messagerie }.Reservee);
        Assert.False(new Fichier { Contexte = "dalle" }.Reservee);
    }
}
