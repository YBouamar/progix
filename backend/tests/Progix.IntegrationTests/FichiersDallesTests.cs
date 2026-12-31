using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Fichiers.Infrastructure.Migrations;
using Progix.Modules.Projets.Infrastructure.Migrations;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Fichiers d'une dalle validés dans la pré-exécution (2026-12-24) : le bureau de dessin est prévenu à ce moment-là, dalle par dalle.</summary>
public class FichiersDallesTests(BaseDeTest bd) : TestIntegration(bd)
{
    private async Task<(Session S, Guid Id)> CompteAsync(string role)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
        return (s, (await s.GetOk("/api/auth/me")).Id());
    }

    private static async Task<JsonNode> VueAsync(Session s, Guid pid, Guid dalle) =>
        (await s.GetOk($"/api/projets/{pid}/fichiers-dalles"))["dalles"]!.AsArray().First(d => d!["dalleId"]!.GetValue<Guid>() == dalle)!;

    private static async Task<List<JsonNode>> AvisAsync(Session s, Guid dalle) =>
        (await s.GetOk("/api/notifications/etapes"))["items"]!.AsArray().Where(a => a!["dalleId"]?.GetValue<Guid>() == dalle).Select(a => a!).ToList();

    [FactIntegration]
    public async Task Valider_fige_les_fichiers_et_previent_le_dessinateur_en_chef_pour_cette_dalle()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var (dalle, autre) = (await Prep.DalleAsync(pid), await Prep.DalleAsync(pid));
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        await Dir.PutOk($"/api/etudes/projets/{pid}/ingenieur", new { userId = ingId });
        var (chef, _) = await CompteAsync(Roles.DessinateurChef);
        string U(string geste, Guid? d = null) => $"/api/projets/{pid}/dalles/{d ?? dalle}/fichiers/{geste}";
        object depot = new { contexte = "dalle", cibleId = dalle, nom = "plan.pdf", taille = 10 };

        // Rien avant la validation, même à la création de la dalle.
        Assert.Empty(await AvisAsync(chef, dalle));
        var r = await ing.PostAsync(U("valider"));
        await Session.Verifier(r, HttpStatusCode.Conflict, "sans fichier");
        Assert.Contains("au moins un fichier", await Session.Message(r));
        var fichier = await Bd.FichierAsync("dalle", dalle);
        foreach (var role in new[] { Roles.DessinateurChef, Roles.Dessinateur, Roles.Administrateur })
            await Session.Verifier(await (await CompteAsync(role)).S.PostAsync(U("valider")), HttpStatusCode.Forbidden, role);
        await Session.Verifier(await ing.PostAsync(U("valider", Guid.NewGuid())), HttpStatusCode.NotFound, "autre dalle");
        Assert.True((await Dir.GetOk($"/api/projets/{pid}/execution"))["dalles"]![0]!["fichiersAValider"]!.GetValue<bool>());

        var v = await ing.PostOk(U("valider"));
        Assert.Equal((true, true, false, 1), (v["valides"]!.GetValue<bool>(), v["fige"]!.GetValue<bool>(), v["repris"]!.GetValue<bool>(), v["fichiers"]!.GetValue<int>()));
        await Session.Verifier(await ing.PostAsync(U("valider")), HttpStatusCode.Conflict, "déjà validés");
        var premier = Assert.Single(await AvisAsync(chef, dalle));
        Assert.Contains("prêts pour les plans", premier.Texte("texte"));
        Assert.Empty(await AvisAsync(chef, autre));
        Assert.False((await Dir.GetOk($"/api/projets/{pid}/execution"))["dalles"]![0]!["fichiersAValider"]!.GetValue<bool>());

        // Figés : ni dépôt ni suppression, même pour le directeur.
        r = await Dir.PostAsync("/api/fichiers/envois", depot);
        await Session.Verifier(r, HttpStatusCode.Conflict, "dépôt figé");
        Assert.Contains("reprenez-les", await Session.Message(r));
        await Session.Verifier(await Dir.DeleteAsync($"/api/fichiers/{fichier}"), HttpStatusCode.Conflict, "suppression figée");

        // Repris puis validés de nouveau : nouvel avis.
        await ing.PostOk(U("reprendre"));
        Assert.Empty(await AvisAsync(chef, dalle));
        await Session.Verifier(await ing.PostAsync(U("reprendre")), HttpStatusCode.Conflict, "déjà repris");
        await ing.PostOk(U("valider"));
        Assert.NotEqual(premier.Texte("id"), Assert.Single(await AvisAsync(chef, dalle)).Texte("id"));
        // Quatre autres fonctions valident aussi.
        await Dir.PostOk(U("reprendre"));
        foreach (var role in new[] { Roles.ChefProjet, Roles.ResponsableAdministratif, Roles.IngenieurChef })
        {
            var s = (await CompteAsync(role)).S;
            await s.PostOk(U("valider"));
            await s.PostOk(U("reprendre"));
        }
        // Plans validés par le bureau de contrôle : cette validation n'est plus demandée.
        await Bd.FixerEtapesAsync(pid, 2);
        v = await VueAsync(Dir, pid, dalle);
        Assert.Equal((false, false), (v["attendue"]!.GetValue<bool>(), v["peutValider"]!.GetValue<bool>()));
        await Dir.PostOk($"/api/projets/{pid}/supprimer", new { motif = "Essai" });
        await Session.Verifier(await Dir.PostAsync(U("valider")), HttpStatusCode.Conflict, "projet supprimé");
    }

    [FactIntegration]
    public async Task Reprise_les_dalles_deja_engagees_sont_validees_sans_avis_et_les_autres_attendent()
    {
        var client = await Prep.ClientAsync();
        var pid = (await Prep.ProjetAsync(client, "APT")).Id();
        var (chef, _) = await CompteAsync(Roles.DessinateurChef);
        var d = new List<Guid>();
        for (var i = 0; i < 6; i++) d.Add(await Prep.DalleAsync(pid));
        // 0 : dossier de plans ; 1 : étape faite ; 2 : pièce d'étude ; 3 : seulement un fichier de dalle ; 4 : rien ; 5 : déjà validée par une personne.
        await chef.PostOk($"/api/execution/{d[0]}/dossiers", new { });
        await Bd.SqlAsync("UPDATE projets.dalles SET \"EtapesFaites\" = 1 WHERE \"Id\" = @id", d[1]);
        await Bd.FichierAsync("etude_dalle", d[2], "coffrage");
        await Bd.FichierAsync("dalle", d[3]);
        await Bd.FichierAsync("dalle", d[5]);
        await Dir.PostOk($"/api/projets/{pid}/dalles/{d[5]}/fichiers/valider");
        // Pré-exécution du projet avec ses fichiers d'étude : toutes ses dalles sont reprises.
        var pre = (await Prep.ProjetAsync(client, "APT")).Id();
        var dePre = await Prep.DalleAsync(pre);
        await Bd.FichierAsync("pre_execution", pre);
        await Bd.SqlAsync("UPDATE projets.dalles SET \"EtudePlanifiee\" = '0002-03-15' WHERE \"Id\" = @id", d[4]);
        await Bd.SqlAsync("UPDATE projets.dalles SET \"EtudePlanifiee\" = '2027-03-15' WHERE \"Id\" = @id", d[3]);

        for (var i = 0; i < 2; i++) await Bd.SqlAsync(FichiersDallesValides.Reprise + FichiersDallesValides.DatesImpossibles + " SELECT @id;", pid); // Rejouable.
        foreach (var x in d.Take(3))
        {
            var v = await VueAsync(Dir, pid, x);
            Assert.Equal((true, true, false), (v["valides"]!.GetValue<bool>(), v["repris"]!.GetValue<bool>(), v["fige"]!.GetValue<bool>()));
            Assert.DoesNotContain(await AvisAsync(chef, x), a => a.Texte("texte").Contains("prêts pour les plans"));
        }
        Assert.True((await VueAsync(Dir, pre, dePre))["repris"]!.GetValue<bool>());
        foreach (var x in d.Skip(3).Take(2)) Assert.False((await VueAsync(Dir, pid, x))["valides"]!.GetValue<bool>());
        Assert.Equal((true, false), ((await VueAsync(Dir, pid, d[5]))["fige"]!.GetValue<bool>(), (await VueAsync(Dir, pid, d[5]))["repris"]!.GetValue<bool>()));
        const string Prevue = "SELECT count(*) FROM projets.dalles WHERE \"Id\" = @id AND \"EtudePlanifiee\" IS NOT NULL";
        Assert.Equal((0, 1), (await Bd.EntierAsync(Prevue, d[4]), await Bd.EntierAsync(Prevue, d[3])));
    }

    [FactIntegration]
    public async Task Les_pieces_d_etude_deviennent_des_fichiers_de_la_dalle_que_le_dessinateur_lit()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        var long_ = new string('x', 251) + ".dwg";
        var pieces = new Dictionary<Guid, string>
        {
            [await Bd.FichierAsync("etude_dalle", dalle, "coffrage", "PH RDC.dwg")] = "Plan de coffrage - PH RDC.dwg",
            [await Bd.FichierAsync("etude_dalle", dalle, "coffrage", "Coffrage-PH.pdf")] = "Coffrage-PH.pdf",
            [await Bd.FichierAsync("etude_dalle", dalle, "fond_plan", "FOND_DE_PLAN_1.dxf")] = "FOND_DE_PLAN_1.dxf",
            [await Bd.FichierAsync("etude_dalle", dalle, "adapt", "R1.adm")] = "Sortie ADAPT - R1.adm",
            [await Bd.FichierAsync("etude_dalle", dalle, "principe", long_)] = "Plan de principe - " + long_[^236..],
            [await Bd.FichierAsync("dalle", dalle, nom: "Note.pdf")] = "Note.pdf",
        };
        for (var i = 0; i < 2; i++) await Bd.SqlAsync(PiecesEtudeVersDalles.Reprise + " SELECT @id;", pid); // Rejouable.
        foreach (var role in new[] { Roles.Dessinateur, Roles.DessinateurChef, Roles.Ingenieur })
        {
            var (s, _) = await CompteAsync(role);
            var lus = (await s.GetOk($"/api/fichiers?contexte=dalle&cibleId={dalle}"))["fichiers"]!.AsArray().ToDictionary(f => f!.Id(), f => f!.Texte("nom"));
            Assert.Equal(pieces.OrderBy(p => p.Key), lus.OrderBy(p => p.Key));
        }
        // La clé du contenu ne bouge pas ; la validation des fichiers non plus, et personne n'est prévenu.
        Assert.Equal(6, await Bd.EntierAsync("SELECT count(*) FROM fichiers.fichiers WHERE \"CibleId\" = @id AND \"Cle\" = 'test/' || replace(\"Id\"::text, '-', '')", dalle));
        Assert.False((await VueAsync(Dir, pid, dalle))["valides"]!.GetValue<bool>());
        var (chef, _) = await CompteAsync(Roles.DessinateurChef);
        Assert.Empty(await AvisAsync(chef, dalle));
        // L'ancien contexte n'existe plus.
        await Session.Verifier(await Dir.GetAsync($"/api/fichiers?contexte=etude_dalle&cibleId={dalle}"), HttpStatusCode.NotFound, "ancien contexte");
    }
}
