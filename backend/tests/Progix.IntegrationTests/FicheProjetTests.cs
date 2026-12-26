using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Fiche projet du 2026-12-22 : liens vers les onglets.</summary>
public class FicheProjetTests(BaseDeTest bd) : TestIntegration(bd)
{
    private async Task<Session> CompteAsync(string role) => await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));

    [FactIntegration]
    public async Task L_onglet_execution_montre_les_plans_a_tous_et_les_dossiers_aux_fonctions_du_menu()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        var r = await (await CompteAsync(Roles.Dessinateur)).GetOk($"/api/projets/{pid}/execution");
        Assert.True(r["dossiers"]!.GetValue<bool>());
        var l = r["dalles"]!.AsArray().Single()!;
        Assert.Equal((dalle, "a_affecter"), (l["dalleId"]!.GetValue<Guid>(), l.Texte("etat")));
        Assert.Null(l["dossier"]);
        // Responsable administratif : le suivi des étapes 1 et 2, sans les dossiers du menu Exécution.
        Assert.False((await (await CompteAsync(Roles.ResponsableAdministratif)).GetOk($"/api/projets/{pid}/execution"))["dossiers"]!.GetValue<bool>());
        await Session.Verifier(await Dir.GetAsync($"/api/projets/{Guid.NewGuid()}/execution"), HttpStatusCode.NotFound, "projet inconnu");
    }

    [FactIntegration]
    public async Task Mes_dalles_portent_le_projet_le_niveau_et_le_lien_vers_le_bon_onglet()
    {
        var p = await Prep.ProjetAsync(await Prep.ClientAsync(), "APT");
        var dalle = await Prep.DalleAsync(p.Id());
        // Ingénieur affecté au seul projet du test : son tableau ne montre que lui.
        var login = await Prep.UtilisateurAsync(Roles.Ingenieur);
        var chef = await Bd.ConnecterAsync(login);
        await Dir.PostOk($"/api/projets/{p.Id()}/equipe", new { fonction = "ingenieur", userId = (await chef.GetOk("/api/auth/me")).Id() });
        async Task<JsonNode> Ligne() => (await chef.GetOk("/api/tableau-de-bord/mes-projets"))["dalles"]!.AsArray().Single(d => d!.Id() == dalle)!;
        await Bd.FixerEtapesAsync(p.Id(), 1);
        var l = await Ligne();
        Assert.Equal((p.Texte("libelle"), "1er étage"), (l.Texte("projet"), l.Texte("niveau")));
        Assert.Equal($"/projets/{p.Id()}?suivi={dalle}#execution", l.Texte("lien"));
        await Bd.FixerEtapesAsync(p.Id(), 2);
        Assert.Equal($"/projets/{p.Id()}?suivi={dalle}#chantier", (await Ligne()).Texte("lien"));
    }
}
