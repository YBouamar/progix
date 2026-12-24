using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Avis de la cloche et flux en direct de « Mes tâches » : chacun ne reçoit que ce qui concerne ses tâches.</summary>
public class TachesAvisTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string T = "/api/taches";
    private static DateOnly Jour => Preparation.Aujourdhui;

    private async Task<(Session S, Guid Id)> CompteAsync(string role = Roles.Dessinateur)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
        return (s, (await s.GetOk("/api/auth/me")).Id());
    }

    private static async Task<List<JsonNode>> AvisAsync(Session s) => (await s.GetOk("/api/notifications/taches"))["items"]!.AsArray().Select(a => a!).ToList();
    private static async Task<List<string>> TextesAsync(Session s) => (await AvisAsync(s)).Select(a => a.Texte("texte")).ToList();
    private static object Saisie(JsonNode t, Guid responsable, params Guid[] acteurs) =>
        new { titre = t.Texte("titre"), responsableId = responsable, acteurIds = acteurs, echeance = t["echeance"]?.GetValue<string>(), version = t["version"]!.GetValue<int>() };

    [FactIntegration]
    public async Task Un_tag_previent_jusqu_a_l_ouverture_et_se_renouvelle_apres_un_retrait()
    {
        var (cree, creeId) = await CompteAsync();
        var (resp, respId) = await CompteAsync();
        var (act, actId) = await CompteAsync();
        var t = await cree.PostOk(T, new { titre = "Vérifier les plans", responsableId = respId, acteurIds = new[] { actId } });
        var url = $"{T}/{t.Id()}";
        var recu = Assert.Single(await AvisAsync(resp));
        Assert.Contains("responsable", recu.Texte("texte"));
        Assert.Equal(($"/taches?tache={t.Id()}", true), (recu.Texte("lien"), recu.Texte("titre").Contains("Vérifier les plans")));
        Assert.Contains("acteur secondaire", Assert.Single(await TextesAsync(act)));
        Assert.Empty(await AvisAsync(cree));

        await act.PostAsync($"{url}/lue");
        Assert.Empty(await AvisAsync(act));
        Assert.Single(await AvisAsync(resp));
        // Retiré puis remis : nouvel avis. Se taguer soi-même n'en donne pas.
        t = await cree.PutOk(url, Saisie(t, respId));
        t = await cree.PutOk(url, Saisie(t, respId, actId, creeId));
        Assert.Single(await AvisAsync(act));
        Assert.Empty(await AvisAsync(cree));
        // Retiré sans avoir ouvert : l'avis part avec la tâche. Tâche terminée : le tag n'appelle plus personne.
        t = await cree.PutOk(url, Saisie(t, respId));
        Assert.Empty(await AvisAsync(act));
        await cree.PostOk($"{url}/etat", new { etat = "annulee" });
        Assert.Empty(await AvisAsync(resp));
    }

    [FactIntegration]
    public async Task L_echeance_previent_le_responsable_et_les_acteurs_puis_se_renouvelle_au_retard()
    {
        var (cree, creeId) = await CompteAsync();
        var (resp, respId) = await CompteAsync();
        var (act, actId) = await CompteAsync();
        var t = await cree.PostOk(T, new { titre = "Envoyer le dossier", responsableId = respId, acteurIds = new[] { actId }, echeance = Jour.AddDays(1) });
        var url = $"{T}/{t.Id()}";
        foreach (var s in new[] { resp, act }) await s.PostAsync($"{url}/lue");
        // L'alerte reste après l'ouverture : elle ne s'éteint qu'une fois la tâche traitée.
        var proche = Assert.Single(await AvisAsync(resp));
        Assert.Equal("proche", proche.Texte("niveau"));
        Assert.Single(await AvisAsync(act));
        Assert.Empty(await AvisAsync(cree));

        await Bd.SqlAsync($"UPDATE taches.taches SET \"Echeance\" = '{Jour.AddDays(-1):yyyy-MM-dd}' WHERE \"Id\" = @id", t.Id());
        var retard = Assert.Single(await AvisAsync(resp));
        Assert.Equal("retard", retard.Texte("niveau"));
        Assert.NotEqual(proche.Texte("id"), retard.Texte("id"));
        // Le créateur n'est prévenu que s'il est lui-même sur la tâche.
        t = await cree.GetOk(url);
        await cree.PutOk(url, Saisie(t, respId, actId, creeId));
        Assert.Equal("retard", Assert.Single(await AvisAsync(cree)).Texte("niveau"));
        await act.PostOk($"{url}/etat", new { etat = "realisee" });
        Assert.Empty(await AvisAsync(resp));
        Assert.DoesNotContain(await AvisAsync(cree), a => a["niveau"]?.GetValue<string>() == "retard");
    }

    [FactIntegration]
    public async Task La_fin_previent_le_createur_et_un_commentaire_les_autres_personnes()
    {
        var (cree, _) = await CompteAsync();
        var (resp, respId) = await CompteAsync();
        var (act, actId) = await CompteAsync();
        var t = await cree.PostOk(T, new { titre = "Relire le contrat", responsableId = respId });
        var url = $"{T}/{t.Id()}";
        await resp.PostAsync($"{url}/lue");
        await cree.PostOk($"{url}/commentaires", new { texte = "Avant l'arrivée de l'acteur" });
        await cree.PutOk(url, Saisie(t, respId, actId));
        await act.PostAsync($"{url}/lue");
        await resp.PostAsync($"{url}/lue");
        await resp.PostOk($"{url}/commentaires", new { texte = "C'est en route" });
        Assert.Empty(await AvisAsync(resp));
        foreach (var s in new[] { cree, act }) Assert.Contains("C'est en route", Assert.Single(await TextesAsync(s)));
        await cree.PostAsync($"{url}/lue");
        Assert.Empty(await AvisAsync(cree));

        await resp.PostOk($"{url}/etat", new { etat = "realisee" });
        Assert.Contains("réalisée", Assert.Single(await TextesAsync(cree)));
        await resp.PostOk($"{url}/annuler-realisation");
        Assert.Empty(await AvisAsync(cree));
        await resp.PostOk($"{url}/etat", new { etat = "annulee", motif = "Sans objet" });
        Assert.Contains("Sans objet", Assert.Single(await TextesAsync(cree)));
        // Sa propre action ne prévient pas.
        await resp.PostOk($"{url}/etat", new { etat = "en_attente" });
        await cree.PostOk($"{url}/etat", new { etat = "annulee" });
        Assert.Empty(await AvisAsync(cree));
    }

    /// <summary>Une personne taguée ne reçoit pas les commentaires d'avant son arrivée comme des nouveautés.</summary>
    [FactIntegration]
    public async Task Les_commentaires_d_avant_le_tag_ne_sont_pas_annonces()
    {
        var (cree, _) = await CompteAsync();
        var (act, actId) = await CompteAsync();
        var t = await cree.PostOk(T, new { titre = "Ancienne" });
        await cree.PostOk($"{T}/{t.Id()}/commentaires", new { texte = "Ancien commentaire" });
        await cree.PutOk($"{T}/{t.Id()}", Saisie(t, t["responsable"]!.Id(), actId));
        Assert.DoesNotContain("Ancien commentaire", Assert.Single(await TextesAsync(act)));
    }

    /// <summary>Flux /api/evenements : une personne étrangère à la tâche n'y reçoit rien, pas même un identifiant ou le fait qu'une tâche existe.</summary>
    [FactIntegration]
    public async Task Le_flux_en_direct_ne_previent_que_les_personnes_de_la_tache()
    {
        var (cree, creeId) = await CompteAsync();
        var (resp, respId) = await CompteAsync();
        var projet = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        using var fluxDir = await FluxAsync(Dir);
        using var fluxResp = await FluxAsync(resp);
        var t = await cree.PostOk(T, new { titre = "Secrète", responsableId = respId });
        var url = $"{T}/{t.Id()}";
        await resp.PostOk($"{url}/etat", new { etat = "en_cours" });
        await resp.PostOk($"{url}/commentaires", new { texte = "Texte secret" });
        await cree.PutOk(url, Saisie(await cree.GetOk(url), creeId));
        await cree.PostOk($"{url}/etat", new { etat = "annulee" });
        await cree.PostAsync($"{url}/lue");
        // Repère : une modification annoncée à tous ferme la lecture des deux flux.
        await Dir.PostOk($"/api/projets/{projet}/dalles", new { bloc = "Z", niveau = 1, surface = 10 });
        var vuDir = await LireJusquaAsync(fluxDir, projet.ToString());
        var vuResp = await LireJusquaAsync(fluxResp, projet.ToString());
        foreach (var interdit in new[] { "Tache", "tache", t.Id().ToString(), "Secrète", "secret", creeId.ToString(), respId.ToString() }) Assert.DoesNotContain(interdit, vuDir);
        // Quatre avis pour le responsable, dont celui de son retrait ; ni l'annulation qui suit ni la lecture d'une autre personne.
        Assert.Equal(4, vuResp.Split("type:Tache").Length - 1);
        Assert.DoesNotContain("Secrète", vuResp);
        Assert.DoesNotContain("secret", vuResp);
    }

    private static async Task<StreamReader> FluxAsync(Session s)
    {
        var r = await s.Client.GetAsync("/api/evenements", HttpCompletionOption.ResponseHeadersRead);
        var lecteur = new StreamReader(await r.Content.ReadAsStreamAsync());
        Assert.Equal(": connecte", await lecteur.ReadLineAsync());
        return lecteur;
    }

    private static async Task<string> LireJusquaAsync(StreamReader flux, string repere)
    {
        using var delai = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var lu = "";
        while (!lu.Contains(repere)) lu += await flux.ReadLineAsync(delai.Token) + "\n";
        return lu;
    }
}
