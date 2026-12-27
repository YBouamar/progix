using Progix.Modules.Projets.Domain;
using Xunit;

namespace Progix.Tests.Projets;

public class ApercuCablageTests
{
    private static PlanCablage Plan(string sens, decimal? surface, params (int N, int S, decimal L)[] c)
    {
        var p = new PlanCablage { Nom = $"cablage_{sens}.dxf", Orientation = sens, SurfaceNette = surface };
        foreach (var (n, s, l) in c) p.Cables.Add(new CableDxf(n, s, sens, l, 0.5m, 1));
        return p;
    }

    private static SystemeAdapt Sys(int torons, int cables, int actives) => new() { Torons = torons, Cables = cables, ExtremitesActives = actives };

    [Fact]
    public void Surlongueur_par_extremite_active_et_un_ancrage_par_tendon()
    {
        var a = ApercuCablage.Composer([Plan("X", 100m, (1, 2, 10m), (2, 4, 8m)), Plan("Y", 100m, (3, 2, 5m))], [Sys(2, 2, 3), Sys(4, 1, 1)], 30, 100m);
        Assert.True(a.Importable);
        var l1 = a.Lignes.Single(l => l.Numero == "01");
        // S2 : 3 extrémités actives pour 2 câbles, soit 2 par câble en moyenne arrondie.
        // Un ancrage par tendon (décidé le 2026-12-03), quel que soit le nombre d'extrémités actives.
        Assert.Equal((2, 0.60m, 10.60m, 1), (l1.Actives, l1.Surlongueur, l1.Longueur, l1.Ancrages));
        Assert.Equal((1, 8.30m), (a.Lignes.Single(l => l.Numero == "02").Actives, a.Lignes.Single(l => l.Numero == "02").Longueur));
        Assert.Empty(a.Avertissements);
        Assert.False(a.SurfaceDifferente);
    }

    [Fact]
    public void Surlongueur_nulle_garde_la_longueur_tracee() =>
        Assert.Equal(10m, ApercuCablage.Composer([Plan("X", null, (1, 2, 10m))], null, 0, 0).Lignes[0].Longueur);

    [Fact]
    public void Numero_present_sur_les_deux_plans_est_bloquant()
    {
        var a = ApercuCablage.Composer([Plan("X", null, (1, 2, 10m)), Plan("Y", null, (1, 2, 5m))], null, 0, 0);
        Assert.False(a.Importable);
        Assert.Contains(a.Erreurs, e => e.Contains("tendon 01"));
    }

    private static PlanCablage Nomme(string nom, string sens, params (int N, int S, decimal L)[] c)
    {
        var p = new PlanCablage { Nom = nom, Orientation = sens };
        foreach (var (n, s, l) in c) p.Cables.Add(new CableDxf(n, s, sens, l, 0.5m, 1));
        return p;
    }

    /// <summary>Câbles inclinés : une orientation à part, INC, listée après X et Y.</summary>
    [Fact]
    public void Les_cables_inclines_sont_commandes_a_part()
    {
        var x = Nomme("SUIVANT X.dxf", "X", (1, 2, 10m), (2, 1, 8m));
        var inc = Nomme("SUIVANT INC.dxf", "INC", (1003, 1, 16m), (1004, 1, 18.24m));
        var y = Nomme("SUIVANT Y.dxf", "Y", (3, 1, 5m));
        var a = ApercuCablage.Composer([x, inc, y], null, 0, 0, [T("1", 2, 10m), T("2", 1, 8m), T("3", 1, 5m), T("1003", 1, 15.97m, 2), T("1004", 1, 18.22m)]);
        Assert.True(a.Importable, string.Join(" | ", a.Erreurs));
        Assert.Empty(a.Avertissements);
        Assert.Equal(["01:X", "02:X", "03:Y", "1003:INC", "1004:INC"], a.Lignes.Select(l => $"{l.Numero}:{l.Sens}"));
        Assert.Equal(["X", "X", "Y", "INC"], a.Recap.Select(r => r.Sens));
        // Les câbles inclinés sont recoupés avec le PTTotal comme les autres.
        Assert.Equal((15.97m, 2), (a.Lignes.Single(l => l.Numero == "1003").Tracee, a.Lignes.Single(l => l.Numero == "1003").Actives));
    }

    [Fact]
    public void Plans_X_et_incline_sans_plan_Y_sont_signales()
    {
        var a = ApercuCablage.Composer([Nomme("X.dxf", "X", (1, 2, 10m)), Nomme("INC.dxf", "INC", (9, 1, 6m))], null, 0, 0);
        Assert.True(a.Importable);
        Assert.Contains(a.Avertissements, w => w.Contains("Aucun plan de câblage Y"));
    }

    [Fact]
    public void Retenir_garde_tous_les_plans_de_la_case()
    {
        var (gardes, avis) = ApercuCablage.Retenir([Nomme("X.dxf", "X", (1, 2, 10m), (2, 2, 10m)), Nomme("INC.dxf", "X", (9, 1, 6m))]);
        Assert.Equal(["X.dxf", "INC.dxf"], gardes.Select(p => p.Nom));
        Assert.Empty(avis);
    }

    /// <summary>Plan corrigé déposé sous un autre nom sans retirer l'ancien : le plus récent est retenu, et c'est dit.</summary>
    [Fact]
    public void Retenir_ecarte_l_ancienne_version_d_un_plan()
    {
        var (gardes, avis) = ApercuCablage.Retenir([
            Nomme("X corrigé.dxf", "X", (1, 2, 11m), (2, 2, 10m)), Nomme("INC.dxf", "X", (9, 1, 6m)), Nomme("X.dxf", "X", (1, 2, 10m), (2, 2, 10m), (3, 2, 10m))]);
        Assert.Equal(["X corrigé.dxf", "INC.dxf"], gardes.Select(p => p.Nom));
        Assert.Contains("X.dxf", Assert.Single(avis));
    }

    /// <summary>Quelques numéros communs seulement : ce n'est pas une ancienne version, le doublon reste bloquant et nomme les deux plans.</summary>
    [Fact]
    public void Un_numero_commun_entre_X_et_incline_reste_bloquant()
    {
        var (gardes, _) = ApercuCablage.Retenir([Nomme("INC.dxf", "X", (3, 1, 6m), (9, 1, 6m)), Nomme("X.dxf", "X", (1, 2, 10m), (2, 2, 10m), (3, 2, 10m))]);
        Assert.Equal(2, gardes.Count);
        var a = ApercuCablage.Composer(gardes, null, 0, 0);
        Assert.False(a.Importable);
        Assert.Contains(a.Erreurs, e => e.Contains("tendon 03") && e.Contains("INC.dxf") && e.Contains("X.dxf"));
    }

    [Fact]
    public void Fichiers_a_lire_dernier_de_chaque_nom_et_DXF_seulement()
    {
        // Du plus récent au plus ancien, comme la liste des fichiers.
        Assert.Equal([0, 2], ApercuCablage.ALire(["X.dxf", "X.dwg", "INC.DXF", "x.dxf"]));
        // Aucun DXF : le dernier fichier est lu, pour que son refus soit expliqué.
        Assert.Equal([0], ApercuCablage.ALire(["X.dwg", "INC.dwg"]));
        Assert.Empty(ApercuCablage.ALire([]));
    }

    [Fact]
    public void Erreur_de_lecture_d_un_plan_bloque()
    {
        var p = Plan("X", null, (1, 2, 10m)); p.Erreurs.Add("étiquette sans câble");
        Assert.False(ApercuCablage.Composer([p], null, 0, 0).Importable);
    }

    [Fact]
    public void Ecart_avec_le_PTTotal_et_surface_sont_signales()
    {
        var a = ApercuCablage.Composer([Plan("X", 230.45m, (1, 2, 10m)), Plan("Y", 230.45m, (2, 2, 5m))], [Sys(2, 3, 3)], 0, 228m);
        Assert.Contains(a.Avertissements, w => w.Contains("S2") && w.Contains("2 câbles") && w.Contains("3 dans le PTTotal"));
        Assert.True(a.SurfaceDifferente);
        Assert.Equal(230.45m, a.SurfaceDxf);
    }

    [Fact]
    public void Surlongueur_hors_limites_est_refusee() =>
        Assert.False(ApercuCablage.Composer([Plan("X", null, (1, 2, 10m))], null, 500, 0).Importable);

    private static TendonAdapt T(string e, int torons, decimal l, int actives = 1) => new(e, torons, l, actives);

    [Fact]
    public void Appariement_par_numero_donne_les_extremites_actives_exactes()
    {
        var plans = new[] { Plan("X", null, (5, 2, 10.00m), (6, 2, 12.00m)), Plan("Y", null, (7, 4, 8.00m)) };
        var a = ApercuCablage.Composer(plans, null, 20, 0, [T("6", 2, 12.02m, 2), T("5", 2, 10.00m, 1), T("7", 4, 8.00m, 2)]);
        Assert.True(a.Importable);
        Assert.Empty(a.Avertissements);
        Assert.Equal((1, 0.20m), (a.Lignes.Single(l => l.Numero == "05").Actives, a.Lignes.Single(l => l.Numero == "05").Surlongueur));
        Assert.Equal((2, 0.40m), (a.Lignes.Single(l => l.Numero == "06").Actives, a.Lignes.Single(l => l.Numero == "06").Surlongueur));
    }

    [Fact]
    public void Systeme_different_pour_un_meme_numero_est_bloquant()
    {
        var a = ApercuCablage.Composer([Plan("X", null, (5, 2, 10m)), Plan("Y", null, (7, 4, 8m))], null, 0, 0, [T("5", 4, 10m), T("7", 4, 8m)]);
        Assert.False(a.Importable);
        Assert.Contains(a.Erreurs, e => e.Contains("Tendon 05") && e.Contains("S2") && e.Contains("S4"));
    }

    [Fact]
    public void Longueur_du_PTTotal_reprise_en_priorite_avertissement_au_dela_de_5_cm()
    {
        var a = ApercuCablage.Composer([Plan("X", null, (5, 2, 10m)), Plan("Y", null, (7, 2, 20m))], null, 0, 0, [T("5", 2, 10.03m), T("7", 2, 9m)]);
        Assert.Contains(a.Avertissements, w => w.Contains("Tendon 07") && w.Contains("20,00") || w.Contains("Tendon 07") && w.Contains("20.00"));
        Assert.Equal(9m, a.Lignes.Single(l => l.Numero == "07").Longueur);
        Assert.Equal(10.03m, a.Lignes.Single(l => l.Numero == "05").Longueur);
        Assert.True(a.Importable);
    }

    [Fact]
    public void Tendon_present_d_un_seul_cote_est_signale()
    {
        var a = ApercuCablage.Composer([Plan("X", null, (5, 2, 10m)), Plan("Y", null, (7, 2, 20m))], null, 0, 0, [T("5", 2, 10m), T("9", 2, 31m)]);
        Assert.Contains(a.Avertissements, w => w.Contains("Tendon 07") && w.Contains("absent du PTTotal"));
        Assert.Contains(a.Avertissements, w => w.Contains("Tendon 9 du PTTotal"));
        Assert.True(a.Importable);
    }

    [Fact]
    public void Plans_et_PTTotal_reels_mk4_847_concordent_cable_par_cable()
    {
        var dossier = Environment.GetEnvironmentVariable("PROGIX_DXF");
        if (string.IsNullOrEmpty(dossier) || !File.Exists(Path.Combine(dossier, "PTTotal.rtf"))) return;
        PlanCablage Lire(string motif, string sens) { var f = Directory.GetFiles(dossier, motif).Single(); using var s = File.OpenRead(f); return LectureCablageAdapt.Lire(s, Path.GetFileName(f), sens); }
        var pt = LectureAdapt.Tendons(System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(dossier, "PTTotal.rtf"))));
        Assert.NotNull(pt);
        var a = ApercuCablage.Composer([Lire("*SUIVANT_X.dxf", "X"), Lire("*SUIVANT_Y.dxf", "Y")], null, 0, 0, pt);
        Assert.True(a.Erreurs.Count == 0, string.Join(" | ", a.Erreurs));
        Assert.Equal(31, a.Lignes.Count);
        Assert.All(a.Lignes, l => Assert.NotNull(l.EtiquettePt));
        // Tous les tendons des deux côtés sont appariés ; les longueurs retenues sont celles du PTTotal.
        Assert.DoesNotContain(a.Avertissements, w => w.Contains("absent"));
        Assert.All(a.Lignes, l => Assert.Equal(Math.Round(pt!.Single(t => int.Parse(t.Etiquette) == int.Parse(l.Numero)).Longueur, 2), l.Tracee));
        Assert.Equal(313.7m, a.Lignes.Sum(l => l.Tracee), 1);
    }
}
