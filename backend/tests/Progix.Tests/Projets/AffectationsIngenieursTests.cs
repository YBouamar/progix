using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Projets;

/// <summary>Deux rôles d'ingénieur par projet (décidé le 2026-12-14) : le devis, puis la pré-exécution et l'exécution.</summary>
public class AffectationsIngenieursTests
{
    private static readonly Guid Projet = Guid.NewGuid();
    private static readonly Guid Amine = Guid.NewGuid();
    private static readonly Guid Sara = Guid.NewGuid();

    private static Affectation A(string fonction, Guid userId, DateOnly? fin = null) =>
        new() { ProjetId = Projet, Fonction = fonction, UserId = userId, UserNom = userId == Amine ? "Amine" : "Sara", Debut = new DateOnly(2026, 12, 1), Fin = fin };

    [Fact]
    public void Les_deux_roles_sont_des_ingenieurs_de_qualite_ingenieur()
    {
        Assert.Equal([Fonctions.IngenieurDevis, Fonctions.Ingenieur], Fonctions.Ingenieurs);
        Assert.All(Fonctions.Ingenieurs, f => Assert.Equal(Droits.QualiteIngenieur, Fonctions.Qualite(f)));
        Assert.True(Fonctions.EstIngenieur(Fonctions.IngenieurDevis));
        Assert.False(Fonctions.EstIngenieur(Fonctions.ChefChantier));
        Assert.Null(Fonctions.Qualite("inconnue"));
    }

    [Fact]
    public void Les_affectations_d_avant_gardent_le_role_pre_execution_et_execution()
    {
        // Le code « ingenieur » des affectations existantes désigne désormais le rôle de pré-exécution et d'exécution.
        Assert.Equal("ingenieur", Fonctions.Ingenieur);
        Assert.Equal("Ingénieur de pré-exécution et d'exécution", Fonctions.Labels[Fonctions.Ingenieur]);
        Assert.True(Fonctions.IngenieurDevis.Length <= 20, "La colonne fonction est limitée à 20 caractères.");
    }

    [Fact]
    public void Un_seul_ingenieur_par_role_le_nouveau_remplace_le_precedent()
    {
        var actives = new[] { A(Fonctions.IngenieurDevis, Amine), A(Fonctions.Ingenieur, Amine) };
        var aClore = Fonctions.AClore(actives, Fonctions.IngenieurDevis, Sara).ToList();
        Assert.Single(aClore);
        Assert.Equal(Fonctions.IngenieurDevis, aClore[0].Fonction);
    }

    [Fact]
    public void Les_roles_sont_independants_le_meme_ingenieur_tient_les_deux()
    {
        var actives = new[] { A(Fonctions.IngenieurDevis, Amine) };
        Assert.Empty(Fonctions.AClore(actives, Fonctions.Ingenieur, Amine));
        Assert.Null(Fonctions.RefusAffecter(actives, Fonctions.Ingenieur, Amine, "Amine"));
    }

    [Fact]
    public void Deja_dans_le_role_refuse()
    {
        var actives = new[] { A(Fonctions.Ingenieur, Amine) };
        Assert.Equal("Amine est déjà ingénieur de pré-exécution et d'exécution.", Fonctions.RefusAffecter(actives, Fonctions.Ingenieur, Amine, "Amine"));
        // Une affectation close ne compte plus.
        Assert.Null(Fonctions.RefusAffecter([A(Fonctions.Ingenieur, Amine, new DateOnly(2026, 12, 5))], Fonctions.Ingenieur, Amine, "Amine"));
    }

    [Fact]
    public void Plusieurs_chefs_de_chantier_et_techniciens_restent_possibles()
    {
        var actives = new[] { A(Fonctions.ChefChantier, Amine), A(Fonctions.Technicien, Amine) };
        Assert.Empty(Fonctions.AClore(actives, Fonctions.ChefChantier, Sara));
        Assert.Empty(Fonctions.AClore(actives, Fonctions.Technicien, Sara));
        Assert.Equal("Amine est déjà sur ce projet.", Fonctions.RefusAffecter(actives, Fonctions.ChefChantier, Amine, "Amine"));
    }
}
