using Progix.SharedKernel;

namespace Progix.Tests;

/// <summary>Contrôle des accès par chemin : chaque requête relève d'une fonctionnalité et d'un niveau.</summary>
public class ControleDroitsTests
{
    private const string P = "3f2a6c1e-0b7d-4a55-9c2e-1d2f3a4b5c6d";
    private const string D = "7a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d";

    [Theory]
    [InlineData("GET", "/api/devis", Droits.Devis, Droits.Consultation)]
    [InlineData("POST", "/api/devis/3f2a/valider", Droits.Devis, Droits.Modification)]
    [InlineData("DELETE", "/api/devis/3f2a", Droits.Devis, Droits.Suppression)]
    [InlineData("PUT", "/api/partenaires/3f2a", Droits.Clients, Droits.Modification)]
    [InlineData("GET", "/api/planning", Droits.Planning, Droits.Consultation)]
    [InlineData("PUT", "/api/planning/3f2a/affectation", Droits.Planning, Droits.Modification)]
    [InlineData("GET", "/api/factures/3f2a/pdf", Droits.Factures, Droits.Consultation)]
    [InlineData("POST", "/api/encaissements/3f2a/annuler", Droits.Paiements, Droits.Modification)]
    [InlineData("GET", "/api/tresorerie/export.xlsx", Droits.Tresorerie, Droits.Consultation)]
    [InlineData("POST", "/api/etudes/3f2a/fond-plan/deposer", Droits.Etudes, Droits.Modification)]
    [InlineData("POST", "/api/chantier/projets/3f2a/chefs", Droits.Chantier, Droits.Modification)]
    [InlineData("GET", "/api/repartition/ingenieurs", Droits.ChargeIngenieurs, Droits.Consultation)]
    [InlineData("POST", "/api/pre-execution/projet/3f2a/valider", Droits.PreExecution, Droits.Modification)]
    [InlineData("POST", "/api/projets/" + P + "/dalles", Droits.Dalles, Droits.Modification)]
    [InlineData("DELETE", "/api/projets/" + P + "/dalles/" + D, Droits.Dalles, Droits.Suppression)]
    [InlineData("POST", "/api/projets", Droits.ProjetsFiche, Droits.Modification)]
    [InlineData("GET", "/api/projets/" + P, Droits.Projets, Droits.Consultation)]
    [InlineData("GET", "/api/projets/" + P + "/dalles", Droits.Projets, Droits.Consultation)]
    [InlineData("POST", "/api/projets/" + P + "/dalles/" + D + "/etapes/3/realiser", Droits.Projets, Droits.Modification)]
    [InlineData("POST", "/api/projets/" + P + "/depenses", Droits.Depenses, Droits.Modification)]
    [InlineData("PUT", "/api/parametres/niveaux", Droits.Niveaux, Droits.Modification)]
    [InlineData("PUT", "/api/parametres/tension", Droits.ParametresTension, Droits.Modification)]
    [InlineData("PUT", "/api/parametres/devis", Droits.DevisParametres, Droits.Modification)]
    [InlineData("PUT", "/api/parametres/accessoires", Droits.Parametrage, Droits.Modification)]
    // Fonctionnalité de consultation : une écriture n'exige que la consultation, le point d'accès décide du reste.
    [InlineData("PUT", "/api/statistiques/performance/ingenieurs", Droits.PerformanceIngenieurs, Droits.Consultation)]
    public void Chaque_requete_releve_de_sa_fonctionnalite(string methode, string chemin, string fonctionnalite, int requis) =>
        Assert.Equal((fonctionnalite, requis), ControleDroits.Resoudre(methode, chemin));

    [Theory]
    [InlineData("GET", "/api/parametres/niveaux")]
    [InlineData("GET", "/api/auth/me")]
    [InlineData("POST", "/api/fichiers/envois")]
    [InlineData("GET", "/api/tableau-de-bord/projets")]
    [InlineData("GET", "/api/parametres/forfaits")]
    [InlineData("GET", "/api/commerciaux")]
    [InlineData("GET", "/api/devisement")]
    [InlineData("GET", "/api/notifications/planning")]
    [InlineData("GET", "/api/notifications/informations")]
    public void Les_listes_de_parametres_et_les_familles_hors_catalogue_ne_dependent_d_aucune_fonctionnalite(string methode, string chemin) =>
        Assert.Null(ControleDroits.Resoudre(methode, chemin));

    [Theory]
    [InlineData("/api/projets/" + P + "/dalles/" + D + "/etapes/3/realiser", true)]
    [InlineData("/api/projets/" + P + "/dalles/" + D + "/tension", true)]
    [InlineData("/api/projets/" + P, false)]
    [InlineData("/api/projets/" + P + "/dalles", false)]
    [InlineData("/api/projets/" + P + "/equipe", false)]
    public void Le_suivi_des_chantiers_ouvre_le_suivi_d_une_dalle_pas_le_reste_du_projet(string chemin, bool ouvert)
    {
        Assert.Equal(ouvert, ControleDroits.EstSuiviDeChantier(chemin));
        Assert.Equal(Guid.Parse(P), ControleDroits.ProjetVise(chemin));
    }

    /// <summary>Seuls les deux points d'accès du lien de saisie échappent au contrôle ; tout voisin y reste soumis.</summary>
    [Theory]
    [InlineData("/api/public/informations/ouvrir", true)]
    [InlineData("/api/public/informations/envoyer", true)]
    [InlineData("/API/Public/Informations/Ouvrir/", true)]
    [InlineData("/api/public/informations", false)]
    [InlineData("/api/public/informations/ouvrir/3f2a", false)]
    [InlineData("/api/public/informations/ouvrir\n", false)]
    [InlineData("/api/public/informations/ouvrir/../../../partenaires", false)]
    [InlineData("/api/public/autre", false)]
    [InlineData("/x/api/public/informations/ouvrir", false)]
    [InlineData("/api/partenaires/informations/liens", false)]
    public void Seuls_les_deux_points_d_acces_publics_echappent_au_controle(string chemin, bool attendu) => Assert.Equal(attendu, ControleDroits.EstSaisieAnonyme(chemin));

    [Fact]
    public void Le_refus_dit_s_il_manque_l_acces_ou_seulement_l_ecriture()
    {
        Assert.Contains("n'a pas accès", ControleDroits.Refus(Droits.Devis, Droits.Aucun, Droits.Consultation));
        Assert.Contains("seulement de consulter", ControleDroits.Refus(Droits.Devis, Droits.Consultation, Droits.Modification));
        Assert.Contains("supprimer", ControleDroits.Refus(Droits.Devis, Droits.Modification, Droits.Suppression));
    }

    [Theory]
    [InlineData("/api/projets/0b6c6f1e-1111-4a6b-9c55-2f2a5d0e9a01/suivi-activite", true)]
    [InlineData("/api/projets/0b6c6f1e-1111-4a6b-9c55-2f2a5d0e9a01/suivi-activite/lots-disponibles", true)]
    [InlineData("/api/projets/0b6c6f1e-1111-4a6b-9c55-2f2a5d0e9a01/suivi-activite/zones/0b6c6f1e-1111-4a6b-9c55-2f2a5d0e9a01/besoins", true)]
    [InlineData("/api/projets/0b6c6f1e-1111-4a6b-9c55-2f2a5d0e9a01/suivi-activite/zones/0b6c6f1e-1111-4a6b-9c55-2f2a5d0e9a01/lots/0b6c6f1e-1111-4a6b-9c55-2f2a5d0e9a01", true)]
    [InlineData("/api/projets/0b6c6f1e-1111-4a6b-9c55-2f2a5d0e9a01/suivi-activite/zones/0b6c6f1e-1111-4a6b-9c55-2f2a5d0e9a01/pdf", true)]
    [InlineData("/api/projets/0b6c6f1e-1111-4a6b-9c55-2f2a5d0e9a01/suivi-activite/0b6c6f1e-1111-4a6b-9c55-2f2a5d0e9a01/faire", false)]
    [InlineData("/api/projets/0b6c6f1e-1111-4a6b-9c55-2f2a5d0e9a01/dalles", false)]
    public void La_production_entre_seulement_dans_la_fabrication_des_zones(string chemin, bool attendu) =>
        Assert.Equal(attendu, ControleDroits.EstSuiviFabrication(chemin));
}
