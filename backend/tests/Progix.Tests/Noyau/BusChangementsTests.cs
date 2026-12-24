using Progix.SharedKernel;

namespace Progix.Tests.Noyau;

/// <summary>
/// Actualisation automatique des écrans (décidé le 2026-12-02) : chaque enregistrement est diffusé à toutes les fenêtres ouvertes.
/// </summary>
public class BusChangementsTests
{
    [Fact]
    public async Task Chaque_abonne_recoit_le_changement_publie()
    {
        var bus = new BusChangements();
        var (a, lecteurA) = bus.Abonner();
        var (_, lecteurB) = bus.Abonner();
        bus.Publier(new Changement(["projet:1"], "u1", "fenetre-1"));
        Assert.Equal(["projet:1"], (await lecteurA.ReadAsync()).Sujets);
        Assert.Equal("fenetre-1", (await lecteurB.ReadAsync()).Origine);
        bus.Desabonner(a);
        bus.Publier(new Changement(["devis:2"], null));
        Assert.False(lecteurA.TryRead(out _));
        Assert.Equal(["devis:2"], (await lecteurB.ReadAsync()).Sujets);
    }

    [Fact]
    public void Un_changement_adresse_n_atteint_que_ses_destinataires()
    {
        var bus = new BusChangements();
        var moi = Guid.NewGuid();
        var (_, mien) = bus.Abonner(moi);
        var (_, autre) = bus.Abonner(Guid.NewGuid());
        var (_, inconnu) = bus.Abonner();
        bus.Publier(new Changement(["type:Tache"], null) { Destinataires = new HashSet<Guid> { moi } });
        Assert.True(mien.TryRead(out _));
        Assert.False(autre.TryRead(out _) || inconnu.TryRead(out _));
    }

    [Fact]
    public void Un_abonne_qui_ne_lit_pas_ne_bloque_pas_les_autres()
    {
        var bus = new BusChangements();
        var (_, lent) = bus.Abonner();
        for (var i = 0; i < 1000; i++) bus.Publier(new Changement([$"projet:{i}"], null));
        // Les plus anciens avis sont abandonnés : le dernier reste lisible.
        var dernier = "";
        while (lent.TryRead(out var c)) dernier = c.Sujets[0];
        Assert.Equal("projet:999", dernier);
    }
}
