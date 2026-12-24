using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Progix.Modules.Devis.Domain;
using Progix.Modules.Devis.Endpoints;
using Progix.SharedKernel;

namespace Progix.Tests.Devis;

/// <summary>Remise par dalle, en DH/m² sur le prix unitaire (décidée le 2026-12-24) : le devis et la facture portent le même prix net, au centime.</summary>
public class RemiseParDalleTests
{
    private static readonly List<TrancheForfait> Grille = [new() { APartirDe = 0, Prix = 100 }];

    private static LigneDevis Ligne(decimal surface, decimal remise = 0, decimal ratioActif = 3.45m, string reference = "APT-2026-00001-01A") => new()
    {
        DalleId = Guid.NewGuid(), Reference = reference, Emplacement = "1er étage", Surface = surface, RatioActif = ratioActif, RemiseM2 = remise,
        Systemes = [new SystemeLigne { Torons = 4, Ancrages = 12, Gaine = 240.5m }],
    };

    private static DevisEntete Devis(params LigneDevis[] lignes)
    {
        for (var i = 0; i < lignes.Length; i++) lignes[i].Ordre = i;
        var d = new DevisEntete { Numero = "DEV-00001-2026", Lignes = [.. lignes] };
        Calcul.Recalculer(d, Grille, exonereTva: false);
        return d;
    }

    [Fact]
    public void Total_ht_egal_a_la_somme_des_lignes_nettes_au_centime()
    {
        decimal[] surfaces = [412.37m, 318.45m, 1250.05m, 96.33m, 745.15m, 503.71m, 287.99m, 0.5m];
        decimal[] remises = [25m, 12.35m, 0m, 7.77m, 30.01m, 0.05m, 99.99m, 0.5m];
        var d = Devis(surfaces.Select((s, i) => Ligne(s, remises[i])).ToArray());
        // Mêmes opérations que la facture : prix net × surface, arrondi au centime, ligne par ligne.
        Assert.Equal(d.Lignes.Sum(l => Math.Round((l.PrixM2 - l.RemiseM2) * l.Surface, 2)), d.NetHT);
        Assert.Equal(d.Lignes.Sum(l => l.MontantNet), d.NetHT);
        Assert.Equal(d.TotalHT - d.NetHT, d.RemiseTotale);
        Assert.Equal(Math.Round(d.NetHT * 0.2m, 2), d.Tva);
        Assert.Equal(d.NetHT + d.Tva, d.TotalTTC);
    }

    [Fact]
    public void Prix_au_m2_et_montant_avant_remise_ne_bougent_pas()
    {
        var sans = Devis(Ligne(412.37m), Ligne(96.33m));
        var avec = Devis(Ligne(412.37m, 25), Ligne(96.33m, 12.35m));
        Assert.Equal(sans.Lignes.Select(l => (l.PrixM2, l.MontantHT)), avec.Lignes.Select(l => (l.PrixM2, l.MontantHT)));
        Assert.Equal(sans.TotalHT, avec.TotalHT);
        Assert.Equal(sans.TotalHT, sans.NetHT);
        Assert.Equal(0, sans.RemiseTotale);
        Assert.Equal(avec.Lignes[0].PrixM2 - 25m, avec.Lignes[0].PrixNet);
    }

    [Fact]
    public void Remise_egale_au_prix_donne_un_montant_nul()
    {
        var prix = Devis(Ligne(100)).Lignes[0].PrixM2;
        var d = Devis(Ligne(100, prix));
        Assert.Empty(Remises.Refus(d));
        Assert.Equal((0m, 0m), (d.NetHT, d.TotalTTC));
    }

    [Fact]
    public void Remise_negative_ou_au_dessus_du_prix_refusee_en_nommant_la_dalle()
    {
        var d = Devis(Ligne(100, 25), Ligne(100, 5000, reference: "APT-2026-00001-02A"), Ligne(100, -1, reference: "APT-2026-00001-03A"));
        var refus = Remises.Refus(d);
        Assert.Equal(2, refus.Count);
        Assert.Contains("APT-2026-00001-02A", refus[0]);
        Assert.Contains("5 000,00 DH/m²", refus[0]);
        Assert.Contains($"{d.Lignes[1].PrixM2} DH/m²", refus[0]);
        Assert.Contains("APT-2026-00001-03A", refus[1]);
        Assert.Contains("négative", refus[1]);
    }

    [Fact]
    public void Dalle_sans_surface_garde_sa_remise_en_attendant_son_prix()
    {
        var d = Devis(Ligne(100, 25), Ligne(0, 25));
        Assert.Empty(Remises.Refus(d));
        Assert.Empty(Remises.Ramener(d));
        Assert.Equal((25m, 0m, 0m), (d.Lignes[1].RemiseM2, d.Lignes[1].PrixNet, d.Lignes[1].MontantNet));
    }

    [Fact]
    public void Recalcul_automatique_ramene_la_remise_au_prix_et_le_dit()
    {
        var d = Devis(Ligne(100, 25), Ligne(100, 5000, reference: "APT-2026-00001-02A"));
        var texte = Assert.Single(Remises.Ramener(d));
        Assert.Contains("APT-2026-00001-02A", texte);
        Assert.Equal(d.Lignes[1].PrixM2, d.Lignes[1].RemiseM2);
        Assert.Equal(25, d.Lignes[0].RemiseM2);
        Assert.Equal(d.Lignes.Sum(l => l.MontantNet), d.NetHT);
        Assert.Equal(d.TotalHT - d.NetHT, d.RemiseTotale);
        Assert.Empty(Remises.Ramener(d));
    }

    [Fact]
    public void Le_texte_du_recalcul_tient_dans_l_historique()
    {
        var d = Devis(Enumerable.Range(1, 60).Select(i => Ligne(100, 5000, reference: $"APT-2026-00001-{i:00}A-TRES-LONG")).ToArray());
        var texte = Remises.Journal(Remises.Ramener(d));
        Assert.True(texte!.Length <= 600, texte.Length.ToString());
        Assert.Contains("autre", texte);
        Assert.Null(Remises.Journal([]));
    }

    [Fact]
    public void Un_devis_a_l_ancien_calcul_recalcule_passe_a_la_remise_par_dalle()
    {
        var d = new DevisEntete { AncienCalcul = true, RemiseM2 = 25, Lignes = [Ligne(412.37m, 25), Ligne(96.33m, 25)] };
        Calcul.Recalculer(d, Grille, false);
        Assert.False(d.AncienCalcul);
        Assert.Equal(0, d.RemiseM2);
        Assert.Equal(d.Lignes.Sum(l => l.MontantNet), d.NetHT);
    }

    [Fact]
    public void Dalle_supprimee_d_un_devis_envoye_a_l_ancien_calcul()
    {
        var (a, b, c) = (Ligne(412.37m, 25), Ligne(96.33m, 25), Ligne(318.45m, 25));
        var d = new DevisEntete { AncienCalcul = true, RemiseM2 = 25, Etat = EtatsDevis.Envoye, Lignes = [a, b, c] };
        var journal = new List<string>();
        Assert.True(RetraitDalle.Retirer(d, b.DalleId, Grille, false, null, journal));
        Assert.Equal((EtatsDevis.Brouillon, false, 0m), (d.Etat, d.AncienCalcul, d.RemiseM2));
        Assert.All(d.Lignes, l => Assert.Equal(25, l.RemiseM2));
        Assert.Equal(a.MontantNet + c.MontantNet, d.NetHT);
        Assert.Empty(journal);
    }

    [Fact]
    public void Dalle_supprimee_qui_fait_baisser_le_forfait_ramene_la_remise()
    {
        // 90 DH/m² sous 1 000 m², 200 au-delà : sans la grande dalle, le prix de la petite passe sous sa remise.
        List<TrancheForfait> grille = [new() { APartirDe = 0, Prix = 90 }, new() { APartirDe = 1000, Prix = 200 }];
        var (petite, grande) = (Ligne(500, 190, 0), Ligne(900, 0, 0));
        petite.Systemes = [];
        var d = new DevisEntete { Lignes = [petite, grande] };
        Calcul.Recalculer(d, grille, false);
        Assert.Empty(Remises.Refus(d));
        var journal = new List<string>();
        RetraitDalle.Retirer(d, grande.DalleId, grille, false, null, journal);
        Assert.Equal((91m, 91m), (petite.PrixM2, petite.RemiseM2));
        Assert.Contains(petite.Reference, Assert.Single(journal));
        Assert.Equal(0, d.NetHT);
    }

    [Fact]
    public void Changer_une_seule_remise_change_le_contenu_relu()
    {
        var d = Devis(Ligne(100, 25), Ligne(100, 25));
        var avant = ValidationDevis.Contenu(d);
        // Même total : seule la répartition entre les dalles change.
        (d.Lignes[0].RemiseM2, d.Lignes[1].RemiseM2) = (20, 30);
        Calcul.Recalculer(d, Grille, false);
        Assert.NotEqual(avant, ValidationDevis.Contenu(d));
        (d.Lignes[0].RemiseM2, d.Lignes[1].RemiseM2) = (25.00m, 25.0m);
        Calcul.Recalculer(d, Grille, false);
        Assert.Equal(avant, ValidationDevis.Contenu(d));
    }

    [Fact]
    public void Comparaison_avec_la_pre_execution_inchangee_par_les_remises()
    {
        var sans = Devis(Ligne(412.37m), Ligne(96.33m));
        var dalles = sans.Lignes.Select(l => new DalleResume(l.DalleId, l.Reference, l.Emplacement, l.Surface, 0)).ToList();
        var pre = PreExecutions.Initialiser(sans, Guid.NewGuid(), dalles, "test");
        Assert.Empty(ComparaisonExecution.Ecarts(ComparaisonExecution.Comparer(sans, pre, dalles)));
        foreach (var l in sans.Lignes) l.RemiseM2 = 33.33m;
        Calcul.Recalculer(sans, Grille, false);
        Assert.Empty(ComparaisonExecution.Ecarts(ComparaisonExecution.Comparer(sans, pre, dalles)));
        Assert.All(PreExecutions.Ecarts(pre, sans.Lignes), e => Assert.Equal(0, e.Ecart));
        Assert.Equal(sans.TotalHT, pre.TotalHT);
    }

    // ----- Trame Excel

    private static readonly string[] Colonnes = ["Prix au m² (calculé)", "Remise (DH/m²)", "Prix net (calculé)", "Montant HT (calculé)"];

    private static int Colonne(IXLWorksheet ws, string titre) => ws.Row(1).CellsUsed().First(c => c.GetString() == titre).Address.ColumnNumber;

    private static JsonElement Importer(XLWorkbook wb, DevisEntete d, bool avecRemise = true)
    {
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        var r = DevisImportEndpoints.Analyser(new FormFile(ms, 0, ms.Length, "fichier", "trame.xlsx"), d.Lignes, avecRemise);
        return JsonSerializer.SerializeToElement(Assert.IsAssignableFrom<IValueHttpResult>(r).Value);
    }

    [Fact]
    public void Trame_avec_remises_les_formules_donnent_les_totaux_du_devis()
    {
        // 100,50 m² × un prix net finissant par ,25 ou ,75 : des demi-centimes, arrondis comme sur le serveur.
        var d = Devis(Ligne(412.37m, 25), Ligne(100.5m, 12.25m), Ligne(100.5m, 12.75m), Ligne(96.33m), Ligne(0, 25), Ligne(100.1m, 7.25m), Ligne(100.3m, 7.25m), Ligne(100.7m, 7.25m), Ligne(100.9m, 7.75m));
        using var wb = new XLWorkbook(new MemoryStream(DevisImportEndpoints.TrameCalcul(d, null, null, Grille)));
        var ws = wb.Worksheet("Dalles");
        var titres = ws.Row(1).CellsUsed().Select(c => c.GetString()).ToList();
        Assert.Equal(Colonnes, titres.TakeLast(4));
        int net = Colonne(ws, "Prix net (calculé)"), montant = Colonne(ws, "Montant HT (calculé)");
        for (var i = 0; i < d.Lignes.Count; i++)
        {
            Assert.Equal((double)d.Lignes[i].PrixNet, ws.Cell(i + 2, net).GetDouble(), 6);
            Assert.Equal((double)d.Lignes[i].MontantNet, ws.Cell(i + 2, montant).GetDouble(), 6);
        }
        var sy = wb.Worksheet("Synthèse");
        double Valeur(string libelle) => sy.Column(1).CellsUsed().First(c => c.GetString().StartsWith(libelle)).CellRight().GetDouble();
        Assert.Equal((double)d.TotalHT, Valeur("Total HT avant remise"), 4);
        Assert.Equal((double)d.RemiseTotale, Valeur("Remise totale"), 4);
        Assert.Equal((double)d.NetHT, Valeur("Total HT (DH)"), 4);
        Assert.Equal((double)d.Tva, Valeur("TVA"), 4);
        Assert.Equal((double)d.TotalTTC, Valeur("Total TTC"), 4);
    }

    [Fact]
    public void Import_avec_la_colonne_remise()
    {
        var d = Devis(Ligne(412.37m, 25), Ligne(100.5m, 12.25m, reference: "R2"), Ligne(100.5m, 5, reference: "R3"), Ligne(100.5m, 5, reference: "R4"), Ligne(100.5m, 5, reference: "R5"));
        using var wb = new XLWorkbook(new MemoryStream(DevisImportEndpoints.TrameCalcul(d, null, null, Grille)));
        var ws = wb.Worksheet("Dalles");
        var col = Colonne(ws, "Remise (DH/m²)");
        ws.Cell(3, col).Value = "18,756"; ws.Cell(4, col).Value = Blank.Value; ws.Cell(5, col).Value = -2; ws.Cell(6, col).Value = "abc";
        var r = Importer(wb, d);
        Assert.Empty(r.GetProperty("colonnesIgnorees").EnumerateArray());
        var l = r.GetProperty("lignes");
        Assert.Equal(25m, l[0].GetProperty("remiseM2").GetDecimal());
        Assert.Equal(18.76m, l[1].GetProperty("remiseM2").GetDecimal());
        // Case vidée dans une colonne présente : plus de remise.
        Assert.Equal(0m, l[2].GetProperty("remiseM2").GetDecimal());
        Assert.Contains("Remise négative", l[3].GetProperty("message").GetString());
        Assert.Contains("Remise illisible", l[4].GetProperty("message").GetString());
        Assert.False(l[3].GetProperty("valide").GetBoolean() || l[4].GetProperty("valide").GetBoolean());
    }

    [Fact]
    public void Import_sans_la_colonne_ne_dit_rien_des_remises()
    {
        var d = Devis(Ligne(412.37m, 25));
        using var wb = new XLWorkbook(new MemoryStream(DevisImportEndpoints.TrameCalcul(d, null, null, Grille)));
        var ws = wb.Worksheet("Dalles");
        ws.Column(Colonne(ws, "Remise (DH/m²)")).Delete();
        var l = Importer(wb, d).GetProperty("lignes")[0];
        Assert.True(l.GetProperty("valide").GetBoolean(), l.GetProperty("message").GetString());
        Assert.Equal(JsonValueKind.Null, l.GetProperty("remiseM2").ValueKind);
    }

    [Fact]
    public void Trame_d_un_ancien_devis_ou_d_une_pre_execution_sans_colonne_remise()
    {
        var ancien = Devis(Ligne(412.37m, 25));
        ancien.AncienCalcul = true; ancien.RemiseM2 = 25;
        foreach (var octets in new[] { DevisImportEndpoints.TrameCalcul(ancien, null, null, Grille), DevisImportEndpoints.TrameCalcul(Devis(Ligne(412.37m)), null, null, Grille, 100) })
        {
            using var wb = new XLWorkbook(new MemoryStream(octets));
            Assert.Equal(["Prix au m² (calculé)", "Montant HT (calculé)"], wb.Worksheet("Dalles").Row(1).CellsUsed().Select(c => c.GetString()).TakeLast(2));
            Assert.Equal("Remise au m² (DH)", wb.Worksheet("Synthèse").Cell(10, 1).GetString());
        }
        // Une trame de devis relue par la pré-exécution : la colonne est ignorée, et signalée.
        using var devis = new XLWorkbook(new MemoryStream(DevisImportEndpoints.TrameCalcul(Devis(Ligne(412.37m, 25)), null, null, Grille)));
        var r = Importer(devis, Devis(Ligne(412.37m)), avecRemise: false);
        Assert.Equal("Remise (DH/m²)", r.GetProperty("colonnesIgnorees")[0].GetString());
    }
}
