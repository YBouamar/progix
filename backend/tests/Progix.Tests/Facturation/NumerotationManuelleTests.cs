using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Endpoints;
using Progix.SharedKernel;
using Xunit;

namespace Progix.Tests.Facturation;

/// <summary>
/// Décisions de Yassine du 2026-12-17 : surface facturée par défaut = surface du bon (exécution) ; numéro des factures et avoirs de BECOMAR
/// saisi à la main (unique par société et par type de pièce), les autres sociétés gardant le compteur.
/// </summary>
public class NumerotationManuelleTests
{
    [Fact]
    public void La_surface_facturee_par_defaut_est_celle_du_bon()
    {
        // Bon émis depuis la règle du BL : surface d'exécution (commandes usine), écart avec la dalle exposé.
        var l = new LigneLivraison { Surface = 180m, SurfaceExecution = 183.4m };
        Assert.Equal(183.4m, SurfaceFacturation.ParDefaut(l));
        Assert.Equal(3.4m, SurfaceFacturation.EcartDalle(l));
        Assert.Equal(-2m, SurfaceFacturation.EcartDalle(new LigneLivraison { Surface = 180m, SurfaceExecution = 178m }));

        // Bon plus ancien, sans surface d'exécution : sa surface imprimée vaut, sans écart.
        var ancien = new LigneLivraison { Surface = 180m };
        Assert.Equal(180m, SurfaceFacturation.ParDefaut(ancien));
        Assert.Equal(0m, SurfaceFacturation.EcartDalle(ancien));
    }

    [Fact]
    public void Seule_une_societe_reglee_sans_numero_numerote_a_la_main()
    {
        var defauts = ParametresEntite.Defauts();
        Assert.True(NumerotationManuelle.Applicable(defauts.Single(e => e.Code == Entites.Bbr)));
        Assert.False(NumerotationManuelle.Applicable(defauts.Single(e => e.Code == Entites.Apt)));
        Assert.False(NumerotationManuelle.Applicable(null));
    }

    [Theory]
    [InlineData("FAC-2026-0147")]
    [InlineData("F2026/0147")]
    [InlineData("  147  ")]
    [InlineData("12345678901234567890")]
    public void Numero_saisi_recevable(string saisi) => Assert.Null(NumerotationManuelle.Verifier(saisi));

    [Fact]
    public void Numero_saisi_refuse()
    {
        Assert.Equal("Saisissez le numéro de la facture.", NumerotationManuelle.Verifier("   "));
        Assert.Equal("Saisissez le numéro de l'avoir.", NumerotationManuelle.Verifier(null, "l'avoir"));
        Assert.Equal("Le numéro compte au plus 20 caractères.", NumerotationManuelle.Verifier("123456789012345678901"));
        Assert.StartsWith("Le préfixe « SN- » est réservé", NumerotationManuelle.Verifier("sn-00004-2026"));
        Assert.Equal("Le numéro contient un caractère non autorisé.", NumerotationManuelle.Verifier("F2026\t12"));
    }

    [Fact]
    public void Unicite_sans_tenir_compte_de_la_casse_ni_des_espaces()
    {
        string?[] existants = ["FAC-00001-2026", "f2026/0147", null, "SN-00003-2026"];
        Assert.True(NumerotationManuelle.DejaUtilise(" F2026/0147 ", existants));
        Assert.True(NumerotationManuelle.DejaUtilise("fac-00001-2026", existants));
        Assert.False(NumerotationManuelle.DejaUtilise("F2026/0148", existants));
        Assert.Equal("Le numéro F2026/0147 est déjà utilisé par une autre facture de cette société.", NumerotationManuelle.MessageDoublon(" F2026/0147"));
        Assert.Equal("F2026/0147", NumerotationManuelle.Normaliser("  F2026/0147 "));
    }

    [Fact]
    public void Reference_interne_d_un_avoir_sans_numero()
    {
        Assert.Equal("SN-AV-00003-2026", NumerotationManuelle.ReferenceAvoir(2026, 3));
        Assert.Equal("avoir-sn:BBR:2026", NumerotationManuelle.CleAvoir("BBR", 2026));
        // La référence interne tient dans la colonne et prend le préfixe réservé : un numéro saisi ne peut pas la reprendre.
        Assert.True(NumerotationManuelle.ReferenceAvoir(2026, 99999).Length <= NumerotationManuelle.LongueurMax);
        Assert.NotNull(NumerotationManuelle.Verifier(NumerotationManuelle.ReferenceAvoir(2026, 3)));
        Assert.NotNull(NumerotationManuelle.Verifier(FacturesEndpoints.ReferenceInterne("BBR", 2026, 4)));
    }

    [Fact]
    public void Nom_du_fichier_PDF_d_un_numero_saisi() => Assert.Equal("F2026-0147", PdfEndpoints.NomFichier("F2026/0147"));
}
