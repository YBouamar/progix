using Progix.SharedKernel;

namespace Progix.Tests.Negoce;

/// <summary>Grille des droits du négoce validée le 22/11/2026, reprise dans le catalogue des fonctions dynamiques : profils, prix d'achat, routes.</summary>
public class NegoceHabilitationsTests
{
    private static int Niveau(string role, string code) => Droits.Origine(role).Niveau(code);

    private static readonly string[] FonctionnalitesNegoce =
    [
        Droits.NegoceArticles, Droits.NegocePrixAchat, Droits.NegoceGroupes, Droits.NegoceDevis, Droits.NegoceLivraisons, Droits.NegoceFactures,
        Droits.NegoceAnnulationVentes, Droits.NegoceFournisseurs, Droits.NegoceAchats, Droits.NegoceReceptions, Droits.NegocePaiementsFournisseurs,
        Droits.NegoceAnnulationAchats, Droits.NegoceStock,
    ];

    [Fact]
    public void Les_fonctionnalites_du_negoce_sont_groupees() =>
        Assert.All(FonctionnalitesNegoce, c => Assert.Equal(Droits.GroupeNegoce, Droits.Trouver(c)!.Groupe));

    [Theory]
    [InlineData(Roles.ResponsableAchats)]
    [InlineData(Roles.ResponsableVentesDirectes)]
    public void Les_fonctions_du_negoce_n_ont_aucune_fonctionnalite_de_post_tension(string role)
    {
        // La production de l'usine (lot 3) n'est pas de la post-tension : elle peut être consultée par les fonctions du négoce.
        var horsNegoce = Droits.Catalogue.Where(f => f.Groupe != Droits.GroupeNegoce && f.Groupe != Droits.GroupeProduction);
        Assert.All(horsNegoce, f => Assert.Equal(Droits.Aucun, Niveau(role, f.Code)));
        Assert.False(Roles.Find(role)!.VoitMontants);
    }

    [Fact]
    public void Les_fonctions_du_negoce_arrivent_avec_la_version_3_du_catalogue()
    {
        Assert.Equal(3, Droits.FonctionsAjoutees[Roles.ResponsableAchats]);
        Assert.Equal(3, Droits.FonctionsAjoutees[Roles.ResponsableVentesDirectes]);
        Assert.True(Droits.VersionCatalogue >= 3);
    }

    [Theory]
    [InlineData(Roles.ResponsableAchats, Droits.Suppression)]
    [InlineData(Roles.ResponsableAdministratif, Droits.Consultation)]
    [InlineData(Roles.ChefProjet, Droits.Consultation)]
    [InlineData(Roles.Directeur, Droits.Suppression)]
    [InlineData(Roles.ResponsableVentesDirectes, Droits.Aucun)]
    [InlineData(Roles.GestionnaireStock, Droits.Aucun)]
    [InlineData(Roles.Administrateur, Droits.Aucun)]
    [InlineData(Roles.AgentCommercial, Droits.Aucun)]
    public void Le_prix_d_achat_n_est_visible_que_de_quatre_fonctions(string role, int attendu) =>
        Assert.Equal(attendu, Niveau(role, Droits.NegocePrixAchat));

    [Fact]
    public void Le_responsable_de_ventes_directes_vend_sans_acheter()
    {
        Assert.Equal(Droits.Suppression, Niveau(Roles.ResponsableVentesDirectes, Droits.NegoceDevis));
        Assert.Equal(Droits.Modification, Niveau(Roles.ResponsableVentesDirectes, Droits.NegoceFactures));
        Assert.Equal(Droits.Suppression, Niveau(Roles.ResponsableVentesDirectes, Droits.NegoceGroupes));
        Assert.Equal(Droits.Autorise, Niveau(Roles.ResponsableVentesDirectes, Droits.NegoceAnnulationVentes));
        Assert.Equal(Droits.Aucun, Niveau(Roles.ResponsableVentesDirectes, Droits.NegoceAchats));
        Assert.Equal(Droits.Aucun, Niveau(Roles.ResponsableVentesDirectes, Droits.NegocePaiementsFournisseurs));
        Assert.Equal(Droits.Consultation, Niveau(Roles.ResponsableVentesDirectes, Droits.NegoceStock));
    }

    [Fact]
    public void Le_responsable_d_achats_achete_et_paie_sans_vendre()
    {
        Assert.Equal(Droits.Modification, Niveau(Roles.ResponsableAchats, Droits.NegoceFournisseurs));
        Assert.Equal(Droits.Modification, Niveau(Roles.ResponsableAchats, Droits.NegoceAchats));
        Assert.Equal(Droits.Suppression, Niveau(Roles.ResponsableAchats, Droits.NegocePaiementsFournisseurs));
        Assert.Equal(Droits.Autorise, Niveau(Roles.ResponsableAchats, Droits.NegoceAnnulationAchats));
        Assert.Equal(Droits.Aucun, Niveau(Roles.ResponsableAchats, Droits.NegoceDevis));
        Assert.Equal(Droits.Aucun, Niveau(Roles.ResponsableAchats, Droits.NegoceFactures));
        Assert.Equal(Droits.Aucun, Niveau(Roles.ResponsableAchats, Droits.NegoceGroupes));
    }

    [Fact]
    public void Le_gestionnaire_de_stock_gere_le_stock_recoit_et_livre_sans_voir_les_paiements()
    {
        Assert.Equal(Droits.Modification, Niveau(Roles.GestionnaireStock, Droits.NegoceStock));
        Assert.Equal(Droits.Modification, Niveau(Roles.GestionnaireStock, Droits.NegoceReceptions));
        Assert.Equal(Droits.Modification, Niveau(Roles.GestionnaireStock, Droits.NegoceLivraisons));
        Assert.Equal(Droits.Consultation, Niveau(Roles.GestionnaireStock, Droits.NegoceAchats));
        Assert.Equal(Droits.Aucun, Niveau(Roles.GestionnaireStock, Droits.NegocePaiementsFournisseurs));
        Assert.Equal(Droits.Aucun, Niveau(Roles.GestionnaireStock, Droits.NegoceFactures));
    }

    [Theory]
    [InlineData(Roles.ResponsableAdministratif)]
    [InlineData(Roles.Administrateur)]
    public void Le_responsable_administratif_et_l_administrateur_font_aussi_les_ventes_directes(string role)
    {
        Assert.Equal(Droits.Suppression, Niveau(role, Droits.NegoceDevis));
        Assert.Equal(Droits.Modification, Niveau(role, Droits.NegoceLivraisons));
        Assert.Equal(Droits.Modification, Niveau(role, Droits.NegoceFactures));
        Assert.Equal(Droits.Suppression, Niveau(role, Droits.NegoceGroupes));
    }

    [Fact]
    public void Seul_le_responsable_administratif_paie_les_fournisseurs_parmi_les_fonctions_de_gestion()
    {
        Assert.Equal(Droits.Suppression, Niveau(Roles.ResponsableAdministratif, Droits.NegocePaiementsFournisseurs));
        Assert.Equal(Droits.Aucun, Niveau(Roles.Administrateur, Droits.NegocePaiementsFournisseurs));
    }

    [Fact]
    public void Les_annulations_restent_a_ceux_qui_ecrivaient_sur_les_documents()
    {
        foreach (var role in Roles.All.Select(r => r.Code).Where(r => r != Roles.Directeur))
        {
            var ecritVentes = new[] { Droits.NegoceDevis, Droits.NegoceLivraisons, Droits.NegoceFactures }.Any(c => Niveau(role, c) >= Droits.Modification);
            var ecritAchats = new[] { Droits.NegoceAchats, Droits.NegocePaiementsFournisseurs }.Any(c => Niveau(role, c) >= Droits.Modification);
            Assert.Equal(ecritVentes, Niveau(role, Droits.NegoceAnnulationVentes) == Droits.Autorise);
            Assert.Equal(ecritAchats, Niveau(role, Droits.NegoceAnnulationAchats) == Droits.Autorise);
        }
    }

    private const string Id = "00000000-0000-0000-0000-000000000001";

    [Theory]
    [InlineData("GET", "/api/negoce/articles", Droits.NegoceArticles, Droits.Consultation)]
    [InlineData("POST", "/api/negoce/articles", Droits.NegoceArticles, Droits.Modification)]
    [InlineData("GET", "/api/negoce/articles/prix", Droits.NegoceArticles, Droits.Consultation)]
    [InlineData("PUT", "/api/negoce/prix-achat", Droits.NegocePrixAchat, Droits.Modification)]
    [InlineData("DELETE", "/api/negoce/prix-achat/" + Id, Droits.NegocePrixAchat, Droits.Suppression)]
    [InlineData("GET", "/api/negoce/groupes/" + Id + "/membres", Droits.NegoceGroupes, Droits.Consultation)]
    [InlineData("POST", "/api/negoce/devis/" + Id + "/dupliquer", Droits.NegoceDevis, Droits.Modification)]
    [InlineData("DELETE", "/api/negoce/devis/" + Id, Droits.NegoceDevis, Droits.Suppression)]
    [InlineData("POST", "/api/negoce/commandes", Droits.NegoceDevis, Droits.Modification)]
    [InlineData("POST", "/api/negoce/livraisons", Droits.NegoceLivraisons, Droits.Modification)]
    [InlineData("POST", "/api/negoce/factures", Droits.NegoceFactures, Droits.Modification)]
    [InlineData("POST", "/api/negoce/avoirs", Droits.NegoceFactures, Droits.Modification)]
    [InlineData("POST", "/api/negoce/encaissements", Droits.NegoceFactures, Droits.Modification)]
    [InlineData("GET", "/api/negoce/fournisseurs", Droits.NegoceFournisseurs, Droits.Consultation)]
    [InlineData("POST", "/api/negoce/achats", Droits.NegoceAchats, Droits.Modification)]
    [InlineData("POST", "/api/negoce/achats/" + Id + "/receptions", Droits.NegoceReceptions, Droits.Modification)]
    [InlineData("POST", "/api/negoce/achats/" + Id + "/paiements", Droits.NegocePaiementsFournisseurs, Droits.Modification)]
    [InlineData("GET", "/api/negoce/achats/" + Id + "/factures", Droits.NegocePaiementsFournisseurs, Droits.Consultation)]
    [InlineData("GET", "/api/negoce/achats/" + Id, Droits.NegoceAchats, Droits.Consultation)]
    [InlineData("GET", "/api/negoce/stock", Droits.NegoceStock, Droits.Consultation)]
    [InlineData("POST", "/api/negoce/mouvements", Droits.NegoceStock, Droits.Modification)]
    [InlineData("GET", "/api/negoce/tableau-de-bord", Droits.NegoceArticles, Droits.Consultation)]
    [InlineData("GET", "/api/negoce/inconnu", Droits.NegoceArticles, Droits.Consultation)]
    public void Chaque_route_du_negoce_depend_de_sa_fonctionnalite(string methode, string chemin, string code, int requis) =>
        Assert.Equal((code, requis), ControleDroits.Resoudre(methode, chemin));

    [Fact]
    public void Les_routes_de_la_post_tension_ne_changent_pas()
    {
        Assert.Equal((Droits.Factures, Droits.Consultation), ControleDroits.Resoudre("GET", "/api/factures"));
        Assert.Equal((Droits.Livraisons, Droits.Modification), ControleDroits.Resoudre("POST", "/api/livraisons"));
        Assert.Equal((Droits.Devis, Droits.Consultation), ControleDroits.Resoudre("GET", "/api/devis"));
    }
}
