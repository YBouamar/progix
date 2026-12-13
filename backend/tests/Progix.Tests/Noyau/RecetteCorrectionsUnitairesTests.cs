using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Endpoints;
using Progix.Modules.Projets.Endpoints;
using Progix.SharedKernel;
using Xunit;

namespace Progix.Tests.Noyau;

/// <summary>Règles unitaires des corrections de la recette du 2026-12-13.</summary>
public class RecetteCorrectionsUnitairesTests
{
    private const string E = FormatFr.Espace;

    /// <summary>AN-11 : montants des messages au format français, quelle que soit la culture du serveur.</summary>
    [Theory]
    [InlineData(6000, "6" + E + "000,00" + E + "DH")]
    [InlineData(6234, "6" + E + "234,00" + E + "DH")]
    [InlineData(1382047.2, "1" + E + "382" + E + "047,20" + E + "DH")]
    [InlineData(0.5, "0,50" + E + "DH")]
    [InlineData(-3037.22, "-3" + E + "037,22" + E + "DH")]
    public void Les_montants_des_messages_sont_au_format_francais(double montant, string attendu)
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            // Même sous une culture anglaise, le format reste français.
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            Assert.Equal(attendu, FormatFr.DH((decimal)montant));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
    }

    [Fact]
    public void Le_nombre_seul_a_deux_decimales_et_une_virgule() => Assert.Equal("12" + E + "345,60", FormatFr.Nombre(12345.6m));

    /// <summary>Décision du 2026-12-13 : le responsable des chantiers a la page Interventions par défaut, sans les projets.</summary>
    [Fact]
    public void Le_responsable_des_chantiers_a_les_interventions_par_defaut()
    {
        var rc = Droits.Origine(Roles.ResponsableChantier);
        Assert.Equal(Droits.Consultation, rc.Niveau(Droits.Interventions));
        Assert.Equal(Droits.Aucun, rc.Niveau(Droits.Projets));
        Assert.Equal(Droits.Consultation, Droits.Origine(Roles.Technicien).Niveau(Droits.Interventions));
        Assert.Equal(Droits.Aucun, Droits.Origine(Roles.ChefChantier).Niveau(Droits.Interventions));
        Assert.True(Droits.VersionCatalogue >= 8);
    }

    /// <summary>Filtre de période des interventions : bornes comprises, une zone sans date sort dès qu'une borne est donnée.</summary>
    [Fact]
    public void La_periode_des_interventions_porte_sur_la_date_prevue()
    {
        var d = new DateOnly(2026, 12, 20);
        Assert.True(InterventionsEndpoints.DansPeriode(null, null, null));
        Assert.True(InterventionsEndpoints.DansPeriode(d, d, d));
        Assert.True(InterventionsEndpoints.DansPeriode(d, d.AddDays(-1), null));
        Assert.False(InterventionsEndpoints.DansPeriode(d, d.AddDays(1), null));
        Assert.False(InterventionsEndpoints.DansPeriode(d, null, d.AddDays(-1)));
        Assert.False(InterventionsEndpoints.DansPeriode(null, d, null));
    }

    /// <summary>AN-13 : une facture issue de bons d'intervention nomme ses bons « Bon(s) d'intervention ».</summary>
    [Theory]
    [InlineData("BI-00002-2026", "Bon(s) d'intervention")]
    [InlineData("2 BI : BI-00002-2026, BI-00003-2026", "Bon(s) d'intervention")]
    [InlineData("BL-00012-2026", "Bon(s) de livraison")]
    [InlineData("2 BL : BL-00012-2026, BL-00013-2026", "Bon(s) de livraison")]
    public void Le_libelle_des_bons_suit_leur_nature(string origine, string attendu) => Assert.Equal(attendu, Facture.LibelleBons(origine));

    /// <summary>AN-05 : seul un client (fiche client final, ou client d'un projet) a une situation financière.</summary>
    [Fact]
    public void Seul_un_client_a_une_situation_financiere()
    {
        Assert.True(ClientSyntheseEndpoints.EstClient("client_final", 0));
        Assert.True(ClientSyntheseEndpoints.EstClient("entreprise_construction", 2));
        Assert.False(ClientSyntheseEndpoints.EstClient("bet", 0));
        Assert.False(ClientSyntheseEndpoints.EstClient("sous_traitant", 0));
    }
}
