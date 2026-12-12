using System.Security.Claims;
using Progix.SharedKernel;

namespace Progix.Tests.Noyau;

/// <summary>Personne d'une seule société (décidé le 2026-12-12) : elle ne voit que les documents de sa société.</summary>
public class EntiteImposeeTests
{
    private static ClaimsPrincipal Personne(string? entite) =>
        new(new ClaimsIdentity(entite is null ? [] : [new Claim(Droits.ClaimEntite, entite)], "test"));

    [Fact]
    public void Sans_societe_imposee_tout_est_visible()
    {
        var u = Personne(null);
        Assert.Null(u.EntiteImposee());
        Assert.Equal(Entites.Bbr, u.FiltreEntite(Entites.Bbr));
        Assert.True(u.VoitEntite(Entites.Apt) && u.VoitEntite(Entites.Bbr));
    }

    [Fact]
    public void La_societe_imposee_l_emporte_sur_le_filtre_demande()
    {
        var u = Personne(Entites.Apt);
        Assert.Equal(Entites.Apt, u.FiltreEntite(Entites.Bbr));
        Assert.Equal(Entites.Apt, u.FiltreEntite(null));
        Assert.True(u.VoitEntite(Entites.Apt));
        Assert.False(u.VoitEntite(Entites.Bbr));
    }
    [Theory]
    [InlineData("/api/factures/0b8f5d2e-3c1a-4f6b-9d7e-1a2b3c4d5e6f", "factures")]
    [InlineData("/api/factures/0b8f5d2e-3c1a-4f6b-9d7e-1a2b3c4d5e6f/pdf", "factures")]
    [InlineData("/api/devis/0b8f5d2e-3c1a-4f6b-9d7e-1a2b3c4d5e6f/nouvelle-version", "devis")]
    [InlineData("/api/negoce/achats/0b8f5d2e-3c1a-4f6b-9d7e-1a2b3c4d5e6f/factures/1b8f5d2e-3c1a-4f6b-9d7e-1a2b3c4d5e6f", "negoce/achats")]
    [InlineData("/api/execution/dossiers/0b8f5d2e-3c1a-4f6b-9d7e-1a2b3c4d5e6f/terminer", "execution/dossiers")]
    public void La_piece_visee_est_le_premier_identifiant_du_chemin(string chemin, string famille)
    {
        var piece = ControleDroits.PieceVisee(chemin);
        Assert.NotNull(piece);
        Assert.Equal(famille, piece.Value.Famille);
        Assert.Equal(Guid.Parse("0b8f5d2e-3c1a-4f6b-9d7e-1a2b3c4d5e6f"), piece.Value.Id);
    }

    [Theory]
    [InlineData("/api/factures")]
    [InlineData("/api/factures/situation")]
    [InlineData("/api/verification/abc123")]
    public void Sans_identifiant_aucune_piece_n_est_visee(string chemin) => Assert.Null(ControleDroits.PieceVisee(chemin));

    [Fact]
    public void Une_piece_de_l_autre_societe_est_cachee_a_un_compte_limite()
    {
        Assert.True(ControleDroits.PieceCachee(Personne(Entites.Bbr), Entites.Apt));
        Assert.False(ControleDroits.PieceCachee(Personne(Entites.Bbr), Entites.Bbr));
        Assert.False(ControleDroits.PieceCachee(Personne(null), Entites.Apt));
        // Pièce introuvable : le point d'accès répond lui-même.
        Assert.False(ControleDroits.PieceCachee(Personne(Entites.Bbr), null));
    }

    [Fact]
    public void Le_message_de_refus_d_un_projet_nomme_les_deux_societes()
    {
        var m = RefusEntite.MessageProjet(Entites.Apt, Entites.Bbr);
        Assert.Equal($"Ce projet appartient à {Entites.Labels[Entites.Apt]} : votre compte est limité à {Entites.Labels[Entites.Bbr]}.", m);
    }

    [Fact]
    public void Le_message_de_refus_d_une_piece_nomme_les_deux_societes()
    {
        var m = RefusEntite.MessagePiece(Entites.Apt, Entites.Bbr);
        Assert.Equal($"Cette pièce relève de {Entites.Labels[Entites.Apt]} : votre compte est limité à {Entites.Labels[Entites.Bbr]}.", m);
    }

    [Fact]
    public void Le_message_garde_le_code_d_une_societe_inconnue() =>
        Assert.Contains("ZZZ", RefusEntite.MessagePiece("ZZZ", Entites.Bbr));

    [Fact]
    public void Le_refus_ne_vise_que_l_autre_societe()
    {
        var bbr = Personne(Entites.Bbr);
        Assert.NotNull(bbr.RefusPiece(Entites.Apt));
        Assert.Null(bbr.RefusPiece(Entites.Bbr));
        Assert.Null(bbr.RefusPiece(null));
        Assert.Null(Personne(null).RefusPiece(Entites.Apt));
    }
}
