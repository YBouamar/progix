using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Projet Poutre Post-Tension (2026-12-31) : devis, pré-exécution, livraison et facture, au centime.</summary>
public class PoutresTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static object Poutre(string nom, decimal gaine, decimal poids) =>
        new { nom, longueur = 44, poids, systemes = new[] { new { torons = 4, ancrages = 2, gaine } } };

    private static object Saisie(JsonNode devis, decimal remise2 = 0, params object[][] poutres) => new
    {
        dateDevis = devis.Texte("dateDevis"), dureeValidite = 30, remiseMotif = remise2 > 0 ? "Geste commercial" : null,
        echeances = devis["echeances"]!.AsArray().Select(e => new { label = e!.Texte("label"), pourcentage = e!.Nombre("pourcentage"), retenue = e!["retenue"]!.GetValue<bool>() }),
        lignes = devis["lignes"]!.AsArray().Select((l, i) => new { id = l!.Id(), surface = 0, ratioActif = 0, ratioPassif = 0, remiseM2 = i == 1 ? remise2 : 0, poutres = poutres[i] }),
    };

    // PTTotal réduit et inventé : deux câbles à 4 torons, tendus des deux côtés pour le premier.
    private static string PtTotal()
    {
        static string L(params string[] c) => @"\trowd\cellx748" + string.Concat(c.Select(x => $@"\intbl {x}\cell")) + @"\row\pard";
        return @"{\rtf1\ansi 300.00 PT TOTALS\par "
            + L("#", "Label", "Reference Plane", "Tendon/Duct Length", "Number Of Strands", "Strand Length", "Stressing ends")
            + L("1", "Tendon 1", "Current plane", "14.000", "4", "56.000", "2") + L("2", "Tendon 2", "Current plane", "14.000", "4", "56.000", "1")
            + @"Summary\par " + L("Reference Plane", "Floor Area", "Weight") + L("", "m2", "kg") + L("Current plane", "0", "129.00") + "}";
    }

    private static MultipartFormDataContent Fichier(string texte) => new() { { new ByteArrayContent(Encoding.Latin1.GetBytes(texte)), "fichier", "PTTotal.rtf" } };

    [FactIntegration]
    public async Task Du_devis_a_la_facture_le_total_reste_celui_des_poutres()
    {
        // Les PTTotal sont gardés avec les documents : un stockage simulé les reçoit.
        using var stockage = new StockageSimule();
        await using var api = Bd.Api.WithWebHostBuilder(w => w.UseSetting("Storage:Endpoint", stockage.Adresse));
        var depot = new Session(api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true }), "directeur");
        await depot.ConnecterAsync(BaseDeTest.MotDePasse);
        var client = await Prep.ClientAsync();
        var projet = await Prep.ProjetAsync(client, "APT");
        var pid = projet.Id();
        await Dir.PutOk($"/api/projets/{pid}", new { libelle = projet.Texte("libelle"), clientId = client, entite = "APT", typeConstruction = "immeuble", ville = "Rabat", typeOuvrage = TypesOuvrage.PoutrePostTension });
        var dalles = new[] { await Prep.DalleAsync(pid), await Prep.DalleAsync(pid, 180) };

        var devis = await Dir.PostOk("/api/devis", new { projetId = pid });
        var url = $"/api/devis/{devis.Id()}";
        Assert.True(devis["parPoutres"]!.GetValue<bool>());
        Assert.Equal((0m, 0m), (devis.Nombre("totalHT"), devis.Nombre("surfaceTotale")));
        Assert.False(devis["actions"]!["trame"]!.GetValue<bool>());
        await Session.Verifier(await Dir.GetAsync($"{url}/import/modele"), HttpStatusCode.Conflict, "trame des dalles");

        // Lecture d'un PTTotal : valeurs rendues, rien de chiffré.
        var r = await depot.Client.PostAsync($"{url}/pttotal", Fichier(PtTotal()));
        await Session.Verifier(r, HttpStatusCode.OK, "PTTotal d'une poutre");
        var lu = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        Assert.Equal((129m, 3m, 28m), (lu.Nombre("poids"), lu["systemes"]![0]!.Nombre("ancrages"), lu["systemes"]![0]!.Nombre("gaine")));
        await Session.Verifier(await depot.Client.PostAsync($"{url}/pttotal", Fichier("pas un export")), HttpStatusCode.Conflict, "fichier refusé");

        // Dalle 1 seule : la dalle 2 sans poutre bloque l'envoi.
        await Dir.PutOk(url, Saisie(devis, 0, [Poutre("PPT N1", 28, 129)], []));
        await Dir.PostOk($"{url}/relecture", new { valide = true });
        var refus = await Dir.PostAsync($"{url}/envoyer");
        await Session.Verifier(refus, HttpStatusCode.Conflict, "dalle sans poutre");
        Assert.Contains("n'a aucune poutre", await Session.Message(refus));
        await Dir.PutOk(url, Saisie(devis, 0, [Poutre("PPT N1", 28, 129)], [Poutre("PPT N4", 28, 0)]));
        await Dir.PostOk($"{url}/relecture", new { valide = true });
        Assert.Contains("n'a pas de poids", await Session.Message(await Dir.PostAsync($"{url}/envoyer")));

        object[] trois = [Poutre("PPT N1", 28, 129), Poutre("PPT N2", 27, 125), Poutre("PPT N3", 30, 140)];
        var saisi = await Dir.PutOk(url, Saisie(devis, 903.50m, trois, [Poutre("PPT N4", 28, 129)]));
        Assert.Equal(20961.00m, saisi["lignes"]![0]!.Nombre("montantHT"));
        Assert.Equal(6000.00m, saisi["lignes"]![1]!.Nombre("montantNet"));
        Assert.Equal((27864.50m, 26961.00m, 32353.20m), (saisi.Nombre("totalHT"), saisi.Nombre("netHT"), saisi.Nombre("totalTTC")));
        await Session.Verifier(await Dir.GetAsync($"{url}/pdf?apercu=true"), HttpStatusCode.OK, "PDF du devis de poutres");
        // Chiffré : le type d'ouvrage est figé.
        await Session.Verifier(await Dir.PutAsync($"/api/projets/{pid}", new { libelle = "x", clientId = client, entite = "APT", typeConstruction = "immeuble", ville = "Rabat", typeOuvrage = TypesOuvrage.PostTension }),
            HttpStatusCode.Conflict, "type figé");

        // Le coefficient changé au Paramétrage ne touche pas un devis émis ; une copie le prend.
        await Dir.PostOk($"{url}/relecture", new { valide = true });
        await Dir.PostOk($"{url}/envoyer");
        var prm = await Dir.GetOk("/api/parametres/devis");
        object Reglage(decimal c) => new { dureeValidite = 30, modalites = prm["modalites"]?.GetValue<string>(), echeances = prm["echeances"], coefficientPoutre = c };
        await Dir.PutOk("/api/parametres/devis", Reglage(3));
        var copie = await Dir.PostOk($"{url}/dupliquer");
        await Dir.PutOk("/api/parametres/devis", Reglage(2.5m));
        Assert.Equal(25153.20m, copie["lignes"]![0]!.Nombre("montantHT"));
        Assert.Equal(26961.00m, (await Dir.PostOk($"{url}/valider")).Nombre("netHT"));

        // Pré-exécution : mêmes poutres, puis une poutre plus lourde de 10 kg.
        var preUrl = $"/api/devis/projet/{pid}/pre-execution";
        var pre = await Dir.PostOk(preUrl);
        Assert.Equal(27864.50m, pre.Nombre("totalHT"));
        object[] lourde = [Poutre("PPT N1", 28, 139), Poutre("PPT N2", 27, 125), Poutre("PPT N3", 30, 140)];
        pre = await Dir.PutOk(preUrl, new { lignes = new[] { new { id = dalles[0], surface = 0, ratioActif = 0, ratioPassif = 0, poutres = lourde } } });
        Assert.Equal(-315.00m, pre.Nombre("ecartHT"));
        var comparaison = await Dir.GetOk($"/api/devis/projet/{pid}/comparaison");
        Assert.Equal(-10m, comparaison["total"]!["ecart"]!.Nombre("poids"));
        Assert.Equal(1, comparaison["depassementsAValider"]!.GetValue<int>());
        var r2 = await depot.Client.PostAsync($"{preUrl}/pttotal", Fichier(PtTotal()));
        await Session.Verifier(r2, HttpStatusCode.OK, "PTTotal de pré-exécution");
        await Session.Verifier(await Dir.PostAsync($"{preUrl}/adapt"), HttpStatusCode.Conflict, "pas d'ADAPT par dalle");
        await Dir.PostOk($"{preUrl}/valider");

        // Bon de livraison puis facture : quantité 1 par dalle, total du devis.
        await Bd.FixerEtapesAsync(pid, 4);
        var bl = await Prep.BonLivraisonAsync(pid, dalles);
        Assert.True(bl["parPoutres"]!.GetValue<bool>());
        Assert.Equal(0m, bl.Nombre("surface"));
        var prep = await Dir.GetOk($"/api/factures/preparation?projetId={pid}");
        var bon = prep["bons"]![0]!;
        Assert.Equal(26961.00m, bon.Nombre("totalHT"));
        var reaj = new[] { new { dalleId = dalles[0], surface = 2m, type = "autre", motif = "x" } };
        await Session.Verifier(await Prep.CreerFactureAsync(Dir, pid, [bl.Id()], reajustements: reaj), HttpStatusCode.Conflict, "pas de réajustement");
        var rf = await Prep.CreerFactureAsync(Dir, pid, [bl.Id()]);
        await Session.Verifier(rf, HttpStatusCode.OK, "facture");
        var f = JsonNode.Parse(await rf.Content.ReadAsStringAsync())!;
        Assert.Equal((26961.00m, 32353.20m), (f.Nombre("totalHT"), f.Nombre("totalTTC")));
        var situation = await Dir.GetOk($"/api/factures/situation?projetId={pid}");
        Assert.Equal((32353.20m, 0m), (situation.Nombre("commande"), situation.Nombre("resteAFacturer")));
        foreach (var chemin in new[] { $"/api/livraisons/{bl.Id()}", $"/api/factures/{f.Id()}" })
        {
            await Dir.PostOk($"{chemin}/signer");
            await Session.Verifier(await Dir.GetAsync($"{chemin}/pdf"), HttpStatusCode.OK, "PDF");
        }
    }
}
