using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;

namespace Progix.IntegrationTests;

/// <summary>Remise par dalle (décidée le 2026-12-24), de la saisie du devis aux factures et aux paiements.</summary>
public class RemiseParDalleTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static readonly decimal[] Surfaces = [412.37m, 100.5m, 318.45m, 96.33m, 745.15m];

    private async Task<(Guid Projet, List<Guid> Dalles, JsonNode Devis)> BrouillonAsync(string entite = "APT")
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), entite)).Id();
        var dalles = new List<Guid>();
        foreach (var s in Surfaces) dalles.Add(await Prep.DalleAsync(pid, s));
        return (pid, dalles, await Dir.PostOk("/api/devis", new { projetId = pid }));
    }

    private static List<JsonNode> Lignes(JsonNode d) => d["lignes"]!.AsArray().Select(l => l!).ToList();

    /// <summary>Saisie de l'écran : remise null pour ne rien dire de la dalle.</summary>
    private static object Corps(JsonNode d, decimal?[] remises, string? motif = "Volume du projet", decimal? surface0 = null) => new
    {
        dateDevis = d.Texte("dateDevis"), dureeValidite = 30, remiseMotif = motif, echeances = d["echeances"],
        lignes = Lignes(d).Select((l, i) => new
        {
            id = l.Id(), surface = i == 0 && surface0 is not null ? surface0 : l.Nombre("surface"), ratioActif = 3 + i * 0.45m, ratioPassif = 4, remiseM2 = remises[i],
            systemes = new[] { new { torons = 4, ancrages = 12 + i, gaine = 240.5m } },
        }).ToArray(),
    };

    private async Task ValiderAsync(Guid id)
    {
        await Dir.PostOk($"/api/devis/{id}/relecture", new { valide = true });
        await Dir.PostOk($"/api/devis/{id}/envoyer");
        await Dir.PostOk($"/api/devis/{id}/valider");
    }

    private static async Task<string> Erreurs(HttpResponseMessage r) => string.Join(" ", JsonNode.Parse(await r.Content.ReadAsStringAsync())!["errors"]!.AsObject().SelectMany(e => e.Value!.AsArray()).Select(x => x!.GetValue<string>()));

    [FactIntegration]
    public async Task Devis_livre_en_plusieurs_fois_le_total_des_factures_est_celui_du_devis()
    {
        var (pid, dalles, d) = await BrouillonAsync();
        decimal?[] remises = [25m, 12.25m, 0m, 7.77m, 30.01m];
        d = await Dir.PutOk($"/api/devis/{d.Id()}", Corps(d, remises));
        var lignes = Lignes(d);
        Assert.Equal(remises, lignes.Select(l => (decimal?)l.Nombre("remiseM2")));
        Assert.Equal(lignes.Sum(l => l.Nombre("montantNet")), d.Nombre("netHT"));
        Assert.Equal(d.Nombre("totalHT") - d.Nombre("netHT"), d.Nombre("remiseTotale"));
        await ValiderAsync(d.Id());

        // Paiements par dalle : le montant dû part du même prix net.
        var dues = (await Dir.GetOk($"/api/projets/{pid}/paiements"))["dalles"]!.AsArray();
        foreach (var l in lignes)
            Assert.Equal(Math.Round(l.Nombre("prixNet") * l.Nombre("surface") * 1.2m, 2), dues.Single(x => x!["dalleId"]!.GetValue<Guid>() == l["dalleId"]!.GetValue<Guid>())!.Nombre("montantTTC"));

        await Bd.FixerEtapesAsync(pid, 4);
        var total = 0m;
        foreach (var lot in new[] { dalles.Take(2), dalles.Skip(2).Take(2), dalles.Skip(4) })
        {
            var bl = await Prep.BonLivraisonAsync(pid, lot);
            var r = await Prep.CreerFactureAsync(Dir, pid, [bl.Id()]);
            await Session.Verifier(r, HttpStatusCode.OK, "facture");
            var f = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
            total += f.Nombre("netHT");
            // Prix unitaire et montant de chaque ligne : ceux du devis.
            foreach (var lf in f["lignes"]!.AsArray())
            {
                var ld = lignes.Single(l => lf!.Texte("libelle").StartsWith(l.Texte("reference") + " · "));
                Assert.Equal((ld.Nombre("prixNet"), ld.Nombre("montantNet")), (lf!.Nombre("prixM2"), lf!.Nombre("montantHT")));
            }
        }
        Assert.Equal(d.Nombre("netHT"), total);
        // Comparaison avec la pré-exécution : sans remise des deux côtés, aucun écart au départ.
        var pre = await Dir.PostOk($"/api/devis/projet/{pid}/pre-execution");
        Assert.Equal((d.Nombre("totalHT"), 0m), (pre.Nombre("totalHT"), pre.Nombre("ecartHT")));
    }

    [FactIntegration]
    public async Task Remises_refusees_sans_rien_enregistrer()
    {
        var (pid, _, d) = await BrouillonAsync();
        var url = $"/api/devis/{d.Id()}";
        var negative = await Dir.PutAsync(url, Corps(d, [-1, 0, 0, 0, 0]));
        await Session.Verifier(negative, HttpStatusCode.BadRequest, "remise négative");
        Assert.Contains("négative", await Erreurs(negative));
        var sansMotif = await Dir.PutAsync(url, Corps(d, [0, 5, 0, 0, 0], " "));
        await Session.Verifier(sansMotif, HttpStatusCode.BadRequest, "remise sans motif");
        Assert.Contains("motif", await Erreurs(sansMotif));
        // Au-dessus du prix, avec une surface changée dans la même saisie : ni le devis ni la dalle ne bougent.
        var trop = await Dir.PutAsync(url, Corps(d, [0, 900, 0, 0, 0], surface0: 500));
        await Session.Verifier(trop, HttpStatusCode.BadRequest, "remise au-dessus du prix");
        var texte = await Erreurs(trop);
        Assert.Contains(Lignes(d)[1].Texte("reference"), texte);
        Assert.Contains("dépasse son prix", texte);
        Assert.Equal(Surfaces[0], (await Dir.GetOk($"/api/projets/{pid}/dalles"))["dalles"]!.AsArray().Single(x => x!.Id() == Lignes(d)[0]["dalleId"]!.GetValue<Guid>())!.Nombre("surface"));
        Assert.All(Lignes(await Dir.GetOk(url)), l => Assert.Equal(0, l.Nombre("remiseM2")));

        // Le prix baisse sous une remise déjà enregistrée (ratio et ancrages retirés) : refus aussi.
        d = await Dir.PutOk(url, Corps(d, [150, 0, 0, 0, 0]));
        var baisse = await Dir.PutAsync(url, new { dateDevis = d.Texte("dateDevis"), dureeValidite = 30, remiseMotif = "Volume", lignes = new[] { new { id = Lignes(d)[0].Id(), surface = Surfaces[0], ratioActif = 0, ratioPassif = 0, systemes = Array.Empty<object>() } } });
        await Session.Verifier(baisse, HttpStatusCode.BadRequest, "prix passé sous la remise");
        Assert.Contains("150,00 DH/m²", await Erreurs(baisse));
    }

    [FactIntegration]
    public async Task Relecture_remise_a_zero_par_une_remise_et_remise_gardee_si_la_saisie_n_en_dit_rien()
    {
        var (_, _, d) = await BrouillonAsync();
        var url = $"/api/devis/{d.Id()}";
        d = await Dir.PutOk(url, Corps(d, [25, 25, 25, 25, 25]));
        // Remises absentes de la saisie : celles du devis restent.
        d = await Dir.PutOk(url, Corps(d, [null, null, null, null, null]));
        Assert.All(Lignes(d), l => Assert.Equal(25, l.Nombre("remiseM2")));
        await Dir.PostOk($"{url}/relecture", new { valide = true });
        d = await Dir.PutOk(url, Corps(d, [25, 24.5m, 25, 25, 25]));
        Assert.Null(d["revue"]!["etat"]);
        // Toutes les remises retirées : le motif tombe avec elles.
        d = await Dir.PutOk(url, Corps(d, [0, 0, 0, 0, 0]));
        Assert.Null(d["remiseMotif"]);
        Assert.Equal(d.Nombre("totalHT"), d.Nombre("netHT"));
    }

    [FactIntegration]
    public async Task Ancien_devis_valide_inchange_puis_duplique_et_mis_en_nouvelle_version()
    {
        var (pid, dalles, d) = await BrouillonAsync("BBR");
        d = await Dir.PutOk($"/api/devis/{d.Id()}", Corps(d, [25, 25, 25, 25, 25]));
        await ValiderAsync(d.Id());
        // Devis d'avant le 2026-12-24 : remise retirée une fois, à la fin ; un centime d'écart voulu avec la somme des lignes nettes.
        var brut = d.Nombre("totalHT");
        var remise = Math.Round(25m * Surfaces.Sum(), 2) + 0.01m;
        var (net, tva) = (brut - remise, Math.Round((brut - remise) * 0.2m, 2));
        static string N(decimal v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await Bd.SqlAsync($"""UPDATE devis.devis SET "AncienCalcul" = true, "RemiseM2" = 25, "RemiseTotale" = {N(remise)}, "NetHT" = {N(net)}, "Tva" = {N(tva)}, "TotalTTC" = {N(net + tva)} WHERE "Id" = @id""", d.Id());

        var ancien = await Dir.GetOk($"/api/devis/{d.Id()}");
        Assert.True(ancien["ancienCalcul"]!.GetValue<bool>());
        Assert.Equal((25m, brut, remise, net, net + tva), (ancien.Nombre("remiseM2"), ancien.Nombre("totalHT"), ancien.Nombre("remiseTotale"), ancien.Nombre("netHT"), ancien.Nombre("totalTTC")));
        await Bd.FixerEtapesAsync(pid, 4);
        var bl = await Prep.BonLivraisonAsync(pid, dalles.Take(2));
        var bon = (await Dir.GetOk($"/api/factures/preparation?projetId={pid}"))["bons"]!.AsArray().Single(b => b!.Id() == bl.Id())!;
        foreach (var l in bon["lignes"]!.AsArray())
        {
            var ld = Lignes(ancien).Single(x => x["dalleId"]!.GetValue<Guid>() == l!["dalleId"]!.GetValue<Guid>());
            Assert.Equal((ld.Nombre("prixM2") - 25, Math.Round((ld.Nombre("prixM2") - 25) * ld.Nombre("surface"), 2)), (l!.Nombre("prixM2"), l!.Nombre("montantHT")));
        }

        // Une dalle ajoutée depuis entre sans remise dans la copie, qui passe au nouveau calcul.
        await Prep.DalleAsync(pid, 210.55m);
        foreach (var chemin in new[] { "dupliquer", "nouvelle-version" })
        {
            var copie = await Dir.PostOk($"/api/devis/{d.Id()}/{chemin}");
            Assert.False(copie["ancienCalcul"]!.GetValue<bool>());
            Assert.Equal((0m, "Volume du projet"), (copie.Nombre("remiseM2"), copie.Texte("remiseMotif")));
            Assert.Equal([25m, 25m, 25m, 25m, 25m, 0m], Lignes(copie).Select(l => l.Nombre("remiseM2")).OrderDescending());
            Assert.Equal(Lignes(copie).Sum(l => l.Nombre("montantNet")), copie.Nombre("netHT"));
        }
        // La version remplacée garde ses montants et son calcul.
        var apres = await Dir.GetOk($"/api/devis/{d.Id()}");
        Assert.True(apres["ancienCalcul"]!.GetValue<bool>());
        Assert.Equal(net, apres.Nombre("netHT"));
    }

    [FactIntegration]
    public async Task Dalle_modifiee_ou_supprimee_dans_le_projet()
    {
        var (pid, dalles, d) = await BrouillonAsync();
        var url = $"/api/devis/{d.Id()}";
        d = await Dir.PutOk(url, Corps(d, [25, 12.35m, 0, 7, 30]));
        await Session.Verifier(await Dir.DeleteAsync($"/api/projets/{pid}/dalles/{dalles[0]}"), HttpStatusCode.NoContent, "suppression de la dalle");
        d = await Dir.GetOk(url);
        Assert.Equal([12.35m, 0m, 7m, 30m], Lignes(d).Select(l => l.Nombre("remiseM2")));
        Assert.Equal(Lignes(d).Sum(l => l.Nombre("montantNet")), d.Nombre("netHT"));
        Assert.Equal("Volume du projet", d.Texte("remiseMotif"));
    }
}
