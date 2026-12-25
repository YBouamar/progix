using Progix.Modules.Identity.Infrastructure;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Projets;

/// <summary>Les 11 étapes du suivi de chantier et leurs validations (Projets/Domain/Etape.cs).</summary>
public class EtapesTests
{
    [Theory]
    [InlineData(false, false, new[] { 0, 0 }, StatutsProjet.Cree)]
    [InlineData(true, false, new[] { 0, 2 }, StatutsProjet.EnEtude)]
    [InlineData(true, false, new[] { 0, 3 }, StatutsProjet.EnRealisation)] // Réception du coffrage.
    [InlineData(true, true, new[] { 0, 0 }, StatutsProjet.EnRealisation)] // Contrat non annulé, chantier pas commencé.
    [InlineData(true, true, new int[0], StatutsProjet.EnRealisation)]
    [InlineData(true, true, new[] { 11, 11 }, StatutsProjet.Termine)]
    [InlineData(true, true, new[] { 11, 10 }, StatutsProjet.EnRealisation)]
    public void Statut_du_projet_selon_le_devis_le_contrat_et_les_etapes(bool demarre, bool contrat, int[] etapes, string attendu) =>
        Assert.Equal(attendu, StatutsProjet.Calculer(demarre, contrat, etapes));

    [Fact]
    public void Un_projet_est_lance_par_son_chantier_pas_par_son_contrat()
    {
        ProjetResume P(string statut, bool chantier) => new(Guid.NewGuid(), "APT-2026-00001", "P", "APT", Guid.NewGuid(), "immeuble", false, [], Statut: statut, ChantierCommence: chantier);
        Assert.False(P(StatutsProjet.EnRealisation, false).Lance);
        Assert.True(P(StatutsProjet.EnRealisation, true).Lance);
        Assert.True(P(StatutsProjet.Termine, false).Lance);
    }

    [Fact]
    public void Onze_etapes_numerotees_dans_l_ordre()
    {
        Assert.Equal(Etapes.Total, Etapes.All.Count);
        Assert.Equal(Enumerable.Range(1, 11), Etapes.All.Select(e => e.Numero));
    }

    [Fact]
    public void Etapes_a_validations()
    {
        Assert.Equal([Etapes.CommandeUsine, Etapes.MiseEnTension, Etapes.Injection], Etapes.All.Where(e => e.DoubleValidation).Select(e => e.Numero));
        // Commande usine : validations après la saisie, sans validation chantier.
        Assert.False(Etapes.Get(Etapes.CommandeUsine).ValidationAvant);
        Assert.False(Etapes.Get(Etapes.CommandeUsine).ValidationChantier);
        // Mise en tension et injection : trois validations avant la saisie.
        Assert.All(new[] { Etapes.MiseEnTension, Etapes.Injection }, n =>
        {
            Assert.True(Etapes.Get(n).ValidationAvant);
            Assert.True(Etapes.Get(n).ValidationChantier);
        });
    }

    [Fact]
    public void Fonctions_par_etape()
    {
        Assert.True(Droits.Origine(Roles.ResponsableLogistique).Niveau(Droits.Etape(Etapes.CommandeUsine)) > 0);
        Assert.Equal(0, Droits.Origine(Roles.ChefChantier).Niveau(Droits.Etape(Etapes.CommandeUsine)));
        Assert.True(Droits.Origine(Roles.Dessinateur).Niveau(Droits.Etape(1)) > 0);
        Assert.True(Droits.Origine(Roles.ResponsableAdministratif).Niveau(Droits.Etape(11)) > 0);
    }

    [Fact]
    public void Le_responsable_logistique_realise_la_reception_du_coffrage_et_la_commande_usine_seulement()
    {
        static IEnumerable<int> Realise(Droits.Profil p) => Etapes.All.Where(e => p.Niveau(Droits.Etape(e.Numero)) > Droits.Aucun).Select(e => e.Numero);
        Assert.Equal([Etapes.ReceptionCoffrage, Etapes.CommandeUsine], Realise(Droits.Origine(Roles.ResponsableLogistique)));
        Assert.Empty(Realise(Droits.Origine(Roles.GestionnaireStock)));
        // Les fonctions de chantier gardent l'étape 3.
        foreach (var role in new[] { Roles.ChefProjet, Roles.ResponsableChantier, Roles.ChefChantier, Roles.ChefRegion })
            Assert.Contains(Etapes.ReceptionCoffrage, Realise(Droits.Origine(role)));
    }

    [Fact]
    public void La_version_19_donne_l_etape_3_au_responsable_logistique_deja_regle_sans_la_rendre_a_un_autre()
    {
        var etape = (Droits.Etape(Etapes.ReceptionCoffrage), Droits.Autorise);
        Assert.True(Droits.VersionCatalogue >= 19);
        Assert.Equal([etape], DroitsFonctions.Completements(Roles.ResponsableLogistique, 18));
        Assert.Empty(DroitsFonctions.Completements(Roles.ResponsableLogistique, 19));
        // Un chef de chantier à qui l'étape a été retirée à la main ne la retrouve pas.
        Assert.DoesNotContain(etape, DroitsFonctions.Completements(Roles.ChefChantier, 18));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(Habilitations.Ecriture, true)]
    [InlineData(Habilitations.Lecture, false)]
    [InlineData(Habilitations.Aucun, false)]
    public void Une_fonction_creee_sur_le_responsable_logistique_suit_son_module_logistique(int? logistique, bool attendu) =>
        Assert.Equal(attendu, Droits.Reprise(Roles.ResponsableLogistique, m => m == Habilitations.Logistique ? logistique : null).Niveau(Droits.Etape(3)) > Droits.Aucun);

    [Fact]
    public void Une_fonction_creee_sur_le_gestionnaire_de_stock_ne_receptionne_pas()
    {
        Assert.Equal(Droits.Aucun, Droits.Reprise(Roles.GestionnaireStock, _ => null).Niveau(Droits.Etape(3)));
    }

    private static EtapeDalle Etape(int n, bool fait = true, bool technique = false, bool administrative = false, bool chantier = false)
    {
        var maintenant = DateTime.UtcNow;
        return new EtapeDalle
        {
            Numero = n, FaitLe = fait ? maintenant : null,
            ValidationTechniqueLe = technique ? maintenant : null, ValidationAdministrativeLe = administrative ? maintenant : null,
            ValidationChantierLe = chantier ? maintenant : null,
        };
    }

    [Fact]
    public void Etape_simple_terminee_des_qu_elle_est_faite() => Assert.True(Etape(3).Terminee);

    [Fact]
    public void Commande_usine_terminee_apres_les_deux_validations()
    {
        Assert.False(Etape(Etapes.CommandeUsine).Terminee);
        Assert.False(Etape(Etapes.CommandeUsine, technique: true).Terminee);
        Assert.True(Etape(Etapes.CommandeUsine, technique: true, administrative: true).Terminee);
    }

    [Theory]
    [InlineData(Etapes.MiseEnTension)]
    [InlineData(Etapes.Injection)]
    public void Tension_et_injection_exigent_la_validation_chantier(int n)
    {
        Assert.False(Etape(n, technique: true, administrative: true).Validee);
        Assert.True(Etape(n, technique: true, administrative: true, chantier: true).Validee);
        Assert.False(Etape(n, fait: false, technique: true, administrative: true, chantier: true).Terminee);
    }
}
