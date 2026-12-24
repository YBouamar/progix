using Progix.Modules.Taches.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Taches;

/// <summary>Mes tâches (décidé le 2026-12-24) : visibilité, droits selon la place dans la tâche, états et alertes.</summary>
public class TacheTests
{
    private static readonly Guid Createur = Guid.NewGuid(), Responsable = Guid.NewGuid(), Acteur = Guid.NewGuid(), Tiers = Guid.NewGuid();
    private static readonly DateTime Midi = new(2026, 12, 24, 12, 0, 0);
    private static readonly DateOnly Jour = new(2026, 12, 24);

    private static Tache Nouvelle(string etat = EtatsTache.EnAttente) => new()
    {
        Titre = "Relancer le client", CreateurId = Createur, ResponsableId = Responsable, Etat = etat, Acteurs = [new() { UserId = Acteur }],
    };

    [Fact]
    public void Seules_les_personnes_de_la_tache_la_voient()
    {
        var visible = (Guid moi) => Tache.VisiblePour(moi).Compile()(Nouvelle());
        Assert.True(visible(Createur) && visible(Responsable) && visible(Acteur));
        Assert.False(visible(Tiers));
        Assert.Equal(3, Nouvelle().Concernes().Count);
    }

    [Theory]
    [InlineData(EtatsTache.EnAttente, true, false)]
    [InlineData(EtatsTache.EnCours, true, true)]
    [InlineData(EtatsTache.Realisee, true, true)]
    [InlineData(EtatsTache.Annulee, true, false)]
    public void L_acteur_secondaire_ne_fait_que_commencer_et_realiser(string vers, bool gerant, bool acteur)
    {
        var t = Nouvelle();
        Assert.Equal(gerant, t.PeutPasser(Createur, vers));
        Assert.Equal(gerant, t.PeutPasser(Responsable, vers));
        Assert.Equal(acteur, t.PeutPasser(Acteur, vers));
        Assert.False(t.PeutPasser(Tiers, vers));
        Assert.True(t.Gere(Createur) && t.Gere(Responsable));
        Assert.False(t.Gere(Acteur) || t.Gere(Tiers));
    }

    [Theory]
    [InlineData(EtatsTache.EnAttente, EtatsTache.EnCours, true)]
    [InlineData(EtatsTache.EnAttente, EtatsTache.Realisee, true)]
    [InlineData(EtatsTache.EnAttente, EtatsTache.Annulee, true)]
    [InlineData(EtatsTache.EnCours, EtatsTache.EnAttente, true)]
    [InlineData(EtatsTache.Realisee, EtatsTache.EnAttente, true)]
    [InlineData(EtatsTache.Annulee, EtatsTache.EnAttente, true)]
    [InlineData(EtatsTache.Realisee, EtatsTache.EnCours, false)]
    [InlineData(EtatsTache.Realisee, EtatsTache.Annulee, false)]
    [InlineData(EtatsTache.Annulee, EtatsTache.Realisee, false)]
    [InlineData(EtatsTache.EnAttente, "autre", false)]
    public void Une_tache_terminee_se_rouvre_avant_tout_autre_changement(string de, string vers, bool permis) =>
        Assert.Equal(permis, Nouvelle(de).RefusPasser(vers) is null);

    [Fact]
    public void Une_tache_terminee_ne_se_modifie_plus_et_la_reouverture_efface_sa_fin()
    {
        var t = Nouvelle();
        Assert.Null(t.RefusModifier());
        t.Passer(EtatsTache.Annulee, Createur, "Créateur", "Plus utile");
        Assert.NotNull(t.RefusModifier());
        Assert.Equal(("Plus utile", "Créateur"), (t.AnnulationMotif, t.TermineePar));
        t.Passer(EtatsTache.EnAttente, Createur, "Créateur");
        Assert.Null(t.RefusModifier());
        Assert.Null(t.TermineeLe);
        Assert.Null(t.TermineeParId);
        Assert.Null(t.AnnulationMotif);
    }

    [Fact]
    public void Le_retour_en_arriere_rend_l_etat_d_avant_a_son_auteur_pendant_un_court_delai()
    {
        var t = Nouvelle(EtatsTache.EnCours);
        t.Passer(EtatsTache.Realisee, Acteur, "Acteur");
        var fin = t.TermineeLe!.Value;
        Assert.True(t.PeutRevenir(Acteur, fin.AddSeconds(10)));
        Assert.False(t.PeutRevenir(Createur, fin.AddSeconds(10)));
        Assert.False(t.PeutRevenir(Acteur, fin + Tache.DelaiRetour + TimeSpan.FromSeconds(1)));
        t.Revenir();
        Assert.Equal(EtatsTache.EnCours, t.Etat);
        Assert.Null(t.TermineeLe);
        Assert.False(t.PeutRevenir(Acteur, fin));
    }

    [Theory]
    [InlineData(null, null, AlerteTache.Aucune)]
    [InlineData(-1, null, AlerteTache.Retard)]
    [InlineData(0, null, AlerteTache.Proche)]
    [InlineData(0, 11, AlerteTache.Retard)]
    [InlineData(0, 13, AlerteTache.Proche)]
    [InlineData(1, 8, AlerteTache.Proche)]
    [InlineData(2, null, AlerteTache.Aucune)]
    public void L_alerte_suit_le_jour_puis_l_heure(int? ecart, int? heure, string attendue)
    {
        DateOnly? jour = ecart is int e ? Jour.AddDays(e) : null;
        TimeOnly? h = heure is int x ? new TimeOnly(x, 0) : null;
        Assert.Equal(attendue, AlerteTache.Pour(jour, h, EtatsTache.EnCours, Midi));
        Assert.Equal(AlerteTache.Aucune, AlerteTache.Pour(jour, h, EtatsTache.Realisee, Midi));
        Assert.Equal(AlerteTache.Aucune, AlerteTache.Pour(jour, h, EtatsTache.Annulee, Midi));
    }

    [Fact]
    public void L_alerte_commence_la_veille_puis_au_moment_du_retard()
    {
        Assert.Equal(HeureMaroc.DebutUtc(Jour.AddDays(-1)), AlerteTache.DebutUtc(AlerteTache.Proche, Jour, null));
        Assert.Equal(HeureMaroc.DebutUtc(Jour.AddDays(1)), AlerteTache.DebutUtc(AlerteTache.Retard, Jour, null));
        // GMT au Maroc en décembre : 11 h est aussi 11 h en temps universel.
        Assert.Equal(new DateTime(2026, 12, 24, 11, 0, 0, DateTimeKind.Utc), AlerteTache.DebutUtc(AlerteTache.Retard, Jour, new TimeOnly(11, 0)));
    }
}
