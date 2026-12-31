using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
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

    private static MultipartFormDataContent Classeur(XLWorkbook wb)
    {
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        return new() { { new ByteArrayContent(ms.ToArray()), "fichier", "poutres.xlsx" } };
    }

    private async Task<JsonNode> Importer(string url, XLWorkbook wb)
    {
        var r = await Dir.Client.PostAsync(url, Classeur(wb));
        await Session.Verifier(r, HttpStatusCode.OK, "import des poutres");
        return JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
    }

    private async Task<XLWorkbook> Modele(string url)
    {
        var r = await Dir.GetAsync($"{url}/modele");
        await Session.Verifier(r, HttpStatusCode.OK, "trame des poutres");
        return new XLWorkbook(await r.Content.ReadAsStreamAsync());
    }

    /// <summary>Une ligne de la trame : dalle, poutre, ancrages et gaine à 4 torons, poids.</summary>
    private static void Ligne(IXLWorksheet ws, int ligne, string dalle, string nom, object? gaine, object? poids)
    {
        int Col(string titre) => ws.Row(1).CellsUsed().Single(c => c.GetString() == titre).Address.ColumnNumber;
        ws.Cell(ligne, 1).Value = dalle; ws.Cell(ligne, Col("Poutre")).Value = nom; ws.Cell(ligne, Col("Longueur (m)")).Value = 44;
        ws.Cell(ligne, Col("ANC 4")).Value = 2;
        ws.Cell(ligne, Col("GAINE 4")).Value = XLCellValue.FromObject(gaine);
        ws.Cell(ligne, Col("Poids (kg)")).Value = XLCellValue.FromObject(poids);
    }

    [FactIntegration]
    public async Task La_trame_des_poutres_se_remplit_et_se_reimporte_sans_rien_enregistrer()
    {
        var client = await Prep.ClientAsync();
        var projet = await Prep.ProjetAsync(client, "APT");
        var pid = projet.Id();
        await Dir.PutOk($"/api/projets/{pid}", new { libelle = projet.Texte("libelle"), clientId = client, entite = "APT", typeConstruction = "immeuble", ville = "Rabat", typeOuvrage = TypesOuvrage.PoutrePostTension });
        await Prep.DalleAsync(pid);
        await Prep.DalleAsync(pid, 180);
        var devis = await Dir.PostOk("/api/devis", new { projetId = pid });
        var url = $"/api/devis/{devis.Id()}/import";
        string Ref(int i) => devis["lignes"]![i]!.Texte("reference");

        using var wb = await Modele(url);
        var ws = wb.Worksheet("Poutres");
        // Dalles sans poutre : des lignes préparées, ignorées tant qu'elles restent vides.
        Assert.Equal((Ref(0), Ref(1)), (ws.Cell(2, 1).GetString(), ws.Cell(5, 1).GetString()));
        Assert.Empty((await Importer(url, wb))["lignes"]!.AsArray());

        Ligne(ws, 2, Ref(0), "PPT N1", 28, 129);
        Ligne(ws, 3, Ref(0), "PPT N2", 27, "125");
        Ligne(ws, 4, Ref(0), "PPT N3", 30, 140);
        var lu = await Importer(url, wb);
        Assert.False(lu["sansDalle"]!.GetValue<bool>());
        Assert.Equal([6903.50m, 6747.50m, 7310.00m], lu["lignes"]!.AsArray().Select(l => l!.Nombre("prix")));
        Assert.Equal(20961.00m, lu["lignes"]!.AsArray().Sum(l => l!.Nombre("prix")));
        // Rien n'est enregistré par l'import.
        Assert.Equal(0m, (await Dir.GetOk($"/api/devis/{devis.Id()}")).Nombre("totalHT"));

        Ligne(ws, 3, Ref(0), "ppt n1", 27, 125);
        Ligne(ws, 4, "XX", "PPT N3", -1, 140);
        Ligne(ws, 5, Ref(1), "PPT N4", "abc", null);
        var erreurs = (await Importer(url, wb))["lignes"]!.AsArray();
        Assert.True(erreurs[0]!["valide"]!.GetValue<bool>());
        Assert.Contains("en double", erreurs[1]!.Texte("message"));
        Assert.Contains("Dalle inconnue", erreurs[2]!.Texte("message"));
        Assert.Contains("GAINE 4 : valeur négative", erreurs[2]!.Texte("message"));
        Assert.Contains("GAINE 4 : valeur illisible", erreurs[3]!.Texte("message"));
        Assert.Contains("Poids manquant", erreurs[3]!.Texte("message"));

        // Fichier à la façon du client : titres au-dessus, nom de la poutre sous « NIVEAU », pas de colonne « Dalle ».
        using var origine = new XLWorkbook();
        var f = origine.AddWorksheet("Feuil1");
        f.Cell("B2").Value = "SALLE";
        string[] titres = ["NIVEAU", "LONGUEUR", "ANC 4", "GAINE 4", "GAINE 9", "WEIGHT", "RATIO Acier", "PRIX"];
        for (var c = 0; c < titres.Length; c++) f.Cell(4, c + 2).Value = titres[c];
        f.Cell("B5").Value = "PPT N1"; f.Cell("C5").Value = 44; f.Cell("D5").Value = 2; f.Cell("E5").Value = 28; f.Cell("G5").Value = 129;
        f.Cell("I6").FormulaA1 = "D6*400";
        f.Cell("B7").Value = "SUR TOTAL";
        var sien = await Importer(url, origine);
        Assert.True(sien["sansDalle"]!.GetValue<bool>());
        var seule = Assert.Single(sien["lignes"]!.AsArray())!;
        Assert.Equal(("PPT N1", 6903.50m, true), (seule.Texte("nom"), seule.Nombre("prix"), seule["valide"]!.GetValue<bool>()));

        // Trame préremplie avec les poutres enregistrées, au devis puis à la pré-exécution.
        object[] trois = [Poutre("PPT N1", 28, 129), Poutre("PPT N2", 27, 125), Poutre("PPT N3", 30, 140)];
        await Dir.PutOk($"/api/devis/{devis.Id()}", Saisie(devis, 0, trois, [Poutre("PPT N4", 28, 129)]));
        await Dir.PostOk($"/api/devis/{devis.Id()}/relecture", new { valide = true });
        await Dir.PostOk($"/api/devis/{devis.Id()}/envoyer");
        await Dir.PostOk($"/api/devis/{devis.Id()}/valider");
        await Session.Verifier(await Dir.Client.PostAsync(url, Classeur(wb)), HttpStatusCode.Conflict, "devis émis");
        var preUrl = $"/api/devis/projet/{pid}/pre-execution";
        await Dir.PostOk(preUrl);
        using var pre = await Modele($"{preUrl}/import");
        var relu = await Importer($"{preUrl}/import", pre);
        Assert.Equal(27864.50m, relu["lignes"]!.AsArray().Sum(l => l!.Nombre("prix")));
    }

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
        Assert.True(devis["actions"]!["trame"]!.GetValue<bool>());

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
