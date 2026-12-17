using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Retours de l'équipe du 2026-12-17 : forcer l'avancement, doubler les ancrages par dalle, comparer le devis à l'exécution.</summary>
public class RetoursExecutionTests(BaseDeTest bd) : TestIntegration(bd)
{
    [FactIntegration]
    public async Task Forcer_le_demarrage_puis_une_etape_avec_un_motif_trace()
    {
        var p = await Prep.ProjetAsync(await Prep.ClientAsync(), "APT");
        var (pid, did) = (p.Id(), await Prep.DalleAsync(p.Id()));
        var ra = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableAdministratif));
        var rc = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableChantier));

        // Projet « Créé » : l'étape ne se force pas avant le démarrage du projet.
        await Session.Verifier(await ra.PostAsync($"/api/projets/{pid}/dalles/{did}/etapes/1/forcer", new { motif = "Plans reçus" }), HttpStatusCode.Conflict, "étape d'un projet créé");
        await Session.Verifier(await ra.PostAsync($"/api/projets/{pid}/forcer-demarrage", new { motif = " " }), HttpStatusCode.Conflict, "démarrage sans motif");
        await Session.Verifier(await rc.PostAsync($"/api/projets/{pid}/forcer-demarrage", new { motif = "Chantier lancé" }), HttpStatusCode.Forbidden, "responsable des chantiers");
        var demarre = await ra.PostOk($"/api/projets/{pid}/forcer-demarrage", new { motif = "Bon de commande du client reçu" });
        Assert.Equal("etude", demarre.Texte("statut"));

        // Étape 1 forcée sans plans : faite, forcée, tracée dans l'historique et la messagerie.
        await Session.Verifier(await ra.PostAsync($"/api/projets/{pid}/dalles/{did}/etapes/1/forcer", new { motif = "" }), HttpStatusCode.Conflict, "étape sans motif");
        await Session.Verifier(await ra.PostAsync($"/api/projets/{pid}/dalles/{did}/etapes/3/forcer", new { motif = "Saut" }), HttpStatusCode.Conflict, "étape qui n'est pas en cours");
        await Session.Verifier(await rc.PostAsync($"/api/projets/{pid}/dalles/{did}/etapes/1/forcer", new { motif = "Plans reçus" }), HttpStatusCode.Forbidden, "forçage sans le droit");
        var vue = await ra.PostOk($"/api/projets/{pid}/dalles/{did}/etapes/1/forcer", new { motif = "Plans reçus par courriel" });
        var e1 = vue["etapes"]!.AsArray()[0]!;
        Assert.Equal(("terminee", true, "Plans reçus par courriel"), (e1.Texte("etat"), e1["forcee"]!.GetValue<bool>(), e1.Texte("motifForcage")));
        Assert.Equal("forcage", e1["historique"]!.AsArray().Single()!.Texte("nature"));
        Assert.Equal(1, vue["dalle"]!["etapesFaites"]!.GetValue<int>());

        // L'étape 4 (commande usine à double validation) se force aussi : terminée sans ses validations.
        await Bd.FixerEtapesAsync(pid, 3);
        var vue4 = await Dir.PostOk($"/api/projets/{pid}/dalles/{did}/etapes/4/forcer", new { motif = "Commande passée par téléphone" });
        Assert.Equal("terminee", vue4["etapes"]!.AsArray()[3]!.Texte("etat"));
        var messages = (await Dir.GetOk($"/api/projets/{pid}/remarques")).AsArray().Select(m => m!.Texte("texte")).ToList();
        Assert.Contains(messages, m => m.StartsWith("Démarrage du projet") && m.Contains("Bon de commande du client reçu"));
        Assert.Contains(messages, m => m.StartsWith("Étape 4 « Commande usine » forcée") && m.Contains("Commande passée par téléphone"));
    }

    [FactIntegration]
    public async Task Une_hausse_de_prix_est_signalee_jusqu_a_son_motif()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("APT");
        var pid = p.Id();
        await Dir.PostOk($"/api/pre-execution/projet/{pid}");
        // Ratio actif plus fort que celui du devis : la pré-exécution coûte plus.
        await Dir.PutOk($"/api/pre-execution/projet/{pid}", new
        {
            lignes = new[] { new { id = dalles[0], surface = 0m, ratioActif = 6m, ratioPassif = 0m, systemes = new[] { new { torons = 4, ancrages = 12m, gaine = 240m } } } },
        });
        var c = await Dir.GetOk($"/api/pre-execution/projet/{pid}/comparaison");
        Assert.True(c["disponible"]!.GetValue<bool>());
        Assert.True(c["hausses"]!.GetValue<int>() >= 1);
        var d = c["dalles"]!.AsArray().Single(x => x!["dalleId"]!.GetValue<Guid>() == dalles[0])!;
        Assert.Equal("pre_execution", d.Texte("source"));
        Assert.True(d["hausse"]!.GetValue<bool>());
        Assert.Equal(48, d["execution"]!["torons"]!.GetValue<int>());
        var avis = (await Dir.GetOk("/api/notifications/ecarts"))["items"]!.AsArray();
        Assert.Contains(avis, a => a!.Texte("lien").Contains(pid.ToString()));

        // Motif sur l'écart de prix de la dalle : tracé, la hausse n'est plus signalée.
        var apres = await Dir.PostOk($"/api/pre-execution/projet/{pid}/comparaison/motifs", new { dalleId = dalles[0], nature = "prix", motif = "Nouveau modèle ADAPT du BET" });
        var prix = apres["dalles"]!.AsArray().Single(x => x!["dalleId"]!.GetValue<Guid>() == dalles[0])!["ecarts"]!.AsArray().Single(e => e!.Texte("nature") == "prix")!;
        Assert.True(prix["justifie"]!.GetValue<bool>());
        Assert.Equal("Nouveau modèle ADAPT du BET", prix["motifs"]!.AsArray().Single()!.Texte("texte"));
        await Session.Verifier(await Dir.PostAsync($"/api/pre-execution/projet/{pid}/comparaison/motifs", new { dalleId = dalles[0], nature = "prix", motif = "" }), HttpStatusCode.Conflict, "motif vide");
        Assert.DoesNotContain((await Dir.GetOk("/api/notifications/ecarts"))["items"]!.AsArray(),
            a => a!.Texte("lien").Contains(pid.ToString()) && a!.Texte("texte").StartsWith("Une dalle"));
    }

    [FactIntegration]
    public async Task Doubler_les_ancrages_par_dalle_et_reprise_des_anciennes_commandes_groupees()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("APT", dalles: 2);
        var pid = p.Id();
        var r = await Dir.PutOk($"/api/projets/{pid}/dalles/{dalles[1]}/doubler-ancrages", new { doubler = true });
        Assert.True(r["doublerAncrages"]!.GetValue<bool>());
        await Dir.PutOk($"/api/projets/{pid}/dalles/{dalles[1]}/doubler-ancrages", new { doubler = false });

        // Une commande dont la ligne est restée groupée (2 ancrages par câble, d'avant les tendons un par un) : la reprise coche sa dalle.
        await Bd.FixerEtapesAsync(pid, 3);
        await Dir.PutOk($"/api/projets/{pid}/dalles/{dalles[0]}/commande", new
        {
            tendons = new[] { new { numero = "01", torons = 4, sens = "X", longueur = 10m, ancrages = 1 } }, accessoires = Array.Empty<object>(), surface = 300m,
        });
        await Bd.SqlAsync("""
            UPDATE projets.commandes_usine SET "Lignes" = '[{"Numero":null,"Torons":4,"Sens":"X","Prefixe":"X","Nombre":3,"Longueur":10,"AncragesSaisis":null,"ModifieLe":null,"Avant":null,"Ajoutee":false}]'
            WHERE "DalleId" = @id
            """, dalles[0]);
        await Bd.SqlAsync(RepriseDoublementAncrages.Sql, dalles[0]);
        var liste = (await Dir.GetOk($"/api/projets/{pid}/dalles"))["dalles"]!.AsArray();
        Assert.True(liste.Single(d => d!.Id() == dalles[0])!["doublerAncrages"]!.GetValue<bool>());
        Assert.False(liste.Single(d => d!.Id() == dalles[1])!["doublerAncrages"]!.GetValue<bool>());

        // La commande garde ses 2 ancrages par câble : 3 câbles, 6 ancrages ; la comparaison lit la commande.
        var c = await Dir.GetOk($"/api/pre-execution/projet/{pid}/comparaison");
        var d0 = c["dalles"]!.AsArray().Single(x => x!["dalleId"]!.GetValue<Guid>() == dalles[0])!;
        Assert.Equal(("commande_usine", 12), (d0.Texte("source"), d0["execution"]!["torons"]!.GetValue<int>()));
    }
}
