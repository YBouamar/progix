using Progix.Modules.Devis.Domain;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;
using R = Progix.Modules.Devis.Domain.IngenieurDuDevis;

namespace Progix.Tests.Devis;

/// <summary>Ingénieur choisi sur un devis lié à l'ingénieur du devis du projet (décidé le 2026-12-14) : le projet est la source de vérité.</summary>
public class IngenieurDuDevisTests
{
    private static readonly Guid Projet = Guid.NewGuid(), Autre = Guid.NewGuid();
    private static readonly Guid Amine = Guid.NewGuid(), Sara = Guid.NewGuid();

    private static Affectation A(string fonction, Guid userId) =>
        new() { ProjetId = Projet, Fonction = fonction, UserId = userId, UserNom = userId == Amine ? "Amine" : "Sara", Debut = new DateOnly(2026, 12, 1) };

    [Fact]
    public void Un_nouveau_devis_reprend_l_ingenieur_du_devis_du_projet()
    {
        var projet = new PersonneAffectee(Amine, "Amine");
        var createur = new PersonneAffectee(Sara, "Sara");
        Assert.Equal(projet, R.PourNouveau(projet, createur));
        Assert.Equal(createur, R.PourNouveau(null, createur));
        Assert.Null(R.PourNouveau(null, null));
    }

    [Fact]
    public void Choisir_un_ingenieur_sur_un_devis_remplace_celui_du_projet()
    {
        var devisAmine = A(Fonctions.IngenieurDevis, Amine);
        var exeSara = A(Fonctions.Ingenieur, Sara);
        var (aClore, ajouter) = Fonctions.ChoixIngenieurDevis([devisAmine, exeSara], Sara);
        Assert.Equal([devisAmine], aClore); // le rôle de pré-exécution et d'exécution n'est pas touché
        Assert.True(ajouter);

        (aClore, ajouter) = Fonctions.ChoixIngenieurDevis([devisAmine], Amine);
        Assert.Empty(aClore); // déjà en place : rien ne change
        Assert.False(ajouter);

        (aClore, ajouter) = Fonctions.ChoixIngenieurDevis([devisAmine, exeSara], null);
        Assert.Equal([devisAmine], aClore); // ingénieur retiré du devis : retiré du projet
        Assert.False(ajouter);
    }

    [Fact]
    public void La_reprise_retient_l_ingenieur_du_devis_le_plus_recent()
    {
        var lignes = new[]
        {
            new R.LigneReprise(Projet, Sara, "Sara", new DateTime(2026, 10, 1), EtatsDevis.Valide),
            new R.LigneReprise(Projet, Amine, "Amine", new DateTime(2026, 11, 5), EtatsDevis.Envoye),
            new R.LigneReprise(Projet, Amine, "Amine", new DateTime(2026, 12, 2), EtatsDevis.Brouillon),
            new R.LigneReprise(Projet, Sara, "Sara", new DateTime(2026, 12, 10), EtatsDevis.Annule), // rejeté : ignoré
            new R.LigneReprise(Autre, Sara, "Sara", new DateTime(2026, 9, 1), EtatsDevis.Annule),
        };
        var r = R.Reprendre(lignes);
        var seule = Assert.Single(r);
        Assert.Equal(new R.Reprise(Projet, Amine, "Amine", new DateOnly(2026, 11, 5)), seule);
    }

    [Fact]
    public void La_colonne_ingenieurs_distingue_les_deux_roles()
    {
        Assert.Equal("Devis : Amine · Exécution : Sara", Fonctions.TexteIngenieurs(["Amine"], ["Sara"]));
        Assert.Equal("Exécution : Sara", Fonctions.TexteIngenieurs([], ["Sara"]));
        Assert.Equal("Devis : Amine", Fonctions.TexteIngenieurs(["Amine"], []));
        Assert.Equal("", Fonctions.TexteIngenieurs([], []));
    }
}
