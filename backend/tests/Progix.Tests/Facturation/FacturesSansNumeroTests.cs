using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Endpoints;
using Progix.Modules.Facturation.Pdf;

namespace Progix.Tests.Facturation;

/// <summary>
/// Décisions du 2026-12-17 : numérotation manuelle des factures et avoirs de BECOMAR, surface d'exécution du bon facturée par défaut,
/// réajustement de la surface à la facturation, impression sans information juridique.
/// </summary>
public class FacturesSansNumeroTests
{
    [Theory]
    [InlineData(null, "Saisissez le numéro de la facture.")]
    [InlineData("   ", "Saisissez le numéro de la facture.")]
    [InlineData("123456789012345678901", "Le numéro compte au plus 20 caractères.")]
    [InlineData("SN-00001-2026", "réservé")]
    [InlineData("  sn-12", "réservé")]
    [InlineData("F\t12", "non autorisé")]
    public void Numero_saisi_refuse(string? saisi, string attendu) =>
        Assert.Contains(attendu, NumerotationManuelle.Verifier(saisi));

    [Theory]
    [InlineData("2026/0145")]
    [InlineData("  FA-12  ")]
    [InlineData("12345678901234567890")]
    [InlineData("SNC-4")]
    public void Numero_saisi_accepte(string saisi) => Assert.Null(NumerotationManuelle.Verifier(saisi));

    [Fact]
    public void Message_pour_un_avoir() => Assert.Equal("Saisissez le numéro de l'avoir.", NumerotationManuelle.Verifier("", "l'avoir"));

    [Fact]
    public void Doublon_sans_casse_ni_espaces()
    {
        Assert.True(NumerotationManuelle.DejaUtilise(" fa-12 ", ["FA-11", "FA-12"]));
        Assert.True(NumerotationManuelle.DejaUtilise("SN-00003-2026", [null, "sn-00003-2026"]));
        Assert.False(NumerotationManuelle.DejaUtilise("FA-13", ["FA-11", "FA-12", null]));
        Assert.Equal("FA-12", NumerotationManuelle.Normaliser("  FA-12 "));
        Assert.Equal("Le numéro FA-12 est déjà utilisé par une autre facture de cette société.", NumerotationManuelle.MessageDoublon(" FA-12 "));
    }

    [Fact]
    public void Applicable_selon_l_option_de_la_societe()
    {
        Assert.False(NumerotationManuelle.Applicable(null));
        Assert.False(NumerotationManuelle.Applicable(new ParametresEntite { Code = "APT" }));
        Assert.True(NumerotationManuelle.Applicable(new ParametresEntite { Code = "BBR", FacturesSansNumero = true }));
        // Valeurs par défaut : BECOMAR cochée, Africa PT non.
        var defauts = ParametresEntite.Defauts();
        Assert.True(defauts.Single(e => e.Code == "BBR").FacturesSansNumero);
        Assert.False(defauts.Single(e => e.Code == "APT").FacturesSansNumero);
    }

    [Fact]
    public void References_internes_et_compteurs()
    {
        Assert.Equal("SN-00007-2026", NumerotationManuelle.ReferenceFacture(2026, 7));
        Assert.Equal("SN-AV-00012-2026", NumerotationManuelle.ReferenceAvoir(2026, 12));
        Assert.Equal("facture-sn:BBR:2026", NumerotationManuelle.CleFacture("BBR", 2026));
        Assert.Equal("avoir-sn:BBR:2026", NumerotationManuelle.CleAvoir("BBR", 2026));
        // Une référence interne tient dans la colonne Numero (20 caractères).
        Assert.True(NumerotationManuelle.ReferenceAvoir(2026, 99999).Length <= NumerotationManuelle.LongueurMax);
    }

    [Theory]
    [InlineData(300, null, 300)]
    [InlineData(300, 0.0, 300)]
    [InlineData(300, 320.5, 320.5)]
    [InlineData(300, 280.0, 280)]
    public void Surface_d_execution(decimal dalle, double? commandes, decimal attendu) =>
        Assert.Equal(attendu, SurfaceFacturation.Execution(dalle, commandes is null ? null : (decimal)commandes));

    [Fact]
    public void Surface_facturee_par_defaut_celle_du_bon()
    {
        var recente = new LigneLivraison { Surface = 300, SurfaceExecution = 320 };
        Assert.Equal(320, SurfaceFacturation.ParDefaut(recente));
        Assert.Equal(20, SurfaceFacturation.EcartDalle(recente));
        // Bon émis avant la règle : sa surface imprimée vaut, sans écart.
        var ancienne = new LigneLivraison { Surface = 300 };
        Assert.Equal(300, SurfaceFacturation.ParDefaut(ancienne));
        Assert.Equal(0, SurfaceFacturation.EcartDalle(ancienne));
        Assert.Equal(300, new BonLivraison { Surface = 300 }.SurfaceAffichee);
        Assert.Equal(310, new BonLivraison { Surface = 300, SurfaceExecution = 310 }.SurfaceAffichee);
    }

    [Fact]
    public void Reajustements_controles()
    {
        var d1 = Guid.NewGuid();
        var dalles = new HashSet<Guid> { d1 };
        Assert.Null(Reajustements.Verifier(null, dalles));
        Assert.Null(Reajustements.Verifier([new(d1, 290, TypesReajustement.DemandeClient, "Plan validé")], dalles));
        Assert.Contains("une dalle absente", Reajustements.Verifier([new(Guid.NewGuid(), 290, TypesReajustement.Autre, "X")], dalles)!.ToLowerInvariant());
        Assert.Contains("qu'un réajustement", Reajustements.Verifier([new(d1, 290, TypesReajustement.Autre, "X"), new(d1, 280, TypesReajustement.Autre, "Y")], dalles));
        Assert.Contains("Type de réajustement inconnu", Reajustements.Verifier([new(d1, 290, "erreur", "X")], dalles));
        Assert.Contains("motif", Reajustements.Verifier([new(d1, 290, TypesReajustement.Interne, "  ")], dalles));
        Assert.Contains("500", Reajustements.Verifier([new(d1, 290, TypesReajustement.Interne, new string('x', 501))], dalles));
        Assert.Contains("supérieure à zéro", Reajustements.Verifier([new(d1, 0, TypesReajustement.Interne, "X")], dalles));
        Assert.Contains("trop grande", Reajustements.Verifier([new(d1, 2_000_000, TypesReajustement.Interne, "X")], dalles));
    }

    [Fact]
    public void Ecart_d_un_reajustement() =>
        Assert.Equal(-20, new ReajustementSurface { SurfaceOrigine = 320, SurfaceReajustee = 300 }.Ecart);

    [Theory]
    [InlineData("2026/0145", "2026-0145")]
    [InlineData("FA:12*?", "FA-12--")]
    [InlineData("FAC-00001-2026", "FAC-00001-2026")]
    public void Nom_de_fichier_tire_du_numero(string numero, string attendu) => Assert.Equal(attendu, PdfEndpoints.NomFichier(numero));

    private static Facture FactureBbr(bool sansNumero) => new()
    {
        Numero = sansNumero ? "SN-00001-2026" : "2026/0145", SansNumero = sansNumero, ReferenceInterne = "SN-00001-2026", Entite = "BBR",
        ProjetCode = "BBR-2026-00001", ProjetLibelle = "Résidence test", ClientNom = "Client SARL", DateFacture = new DateOnly(2026, 12, 17), Echeance = new DateOnly(2027, 1, 16),
        Origine = "BL-00001-2026", TotalHT = 64000, NetHT = 64000, TauxTva = 20, Tva = 12800, TotalTTC = 76800, SignePar = "Directeur", SigneLe = DateTime.UtcNow,
        Lignes = [new() { Libelle = "BBR-2026-00001-A1 · A · Niveau 1", DalleId = Guid.NewGuid(), Surface = 300, SurfaceOrigine = 320, PrixM2 = 213.33m, MontantHT = 64000 }],
        Reajustements = [new() { Reference = "BBR-2026-00001-A1", SurfaceOrigine = 320, SurfaceReajustee = 300, Type = TypesReajustement.DemandeClient, Motif = "Motif non imprimé" }],
    };

    [Fact]
    public void PDF_de_la_facture_et_de_l_avoir_sans_numero_puis_numerotes()
    {
        var e = ParametresEntite.Defauts().Single(x => x.Code == "BBR");
        foreach (var sansNumero in new[] { true, false })
        {
            var f = FactureBbr(sansNumero);
            Assert.True(DocumentsPdf.Facture(f, e, [], "http://localhost/verification/x").Length > 1000);
            var a = new Avoir { Numero = sansNumero ? "SN-AV-00001-2026" : "AV-2026/9", SansNumero = sansNumero, DateAvoir = f.DateFacture, Motif = "Geste", MontantHT = 100, TauxTva = 20, Tva = 20, TotalTTC = 120 };
            Assert.True(DocumentsPdf.Avoir(a, f, e, "http://localhost/verification/y").Length > 1000);
        }
    }
}
