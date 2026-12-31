using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Étiquettes de couleur des demandes du planning (décidé le 2026-12-31).</summary>
public class EtiquettesPlanningTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string P = "/api/planning";
    private const string E = "/api/planning/etiquettes";

    private static async Task Refuse(Task<HttpResponseMessage> r, HttpStatusCode code, string quoi) => await Session.Verifier(await r, code, quoi);
    /// <summary>Supprimer une étiquette ne renvoie rien ; la retirer d'une demande renvoie la demande.</summary>
    private static async Task SupprimerOk(Session s, string chemin) => await Session.Verifier(await s.DeleteAsync(chemin), chemin.StartsWith(E) ? HttpStatusCode.NoContent : HttpStatusCode.OK, chemin);
    private static List<string> Noms(JsonNode n) => n["etiquettes"]!.AsArray().Select(x => x!.Texte("libelle")).ToList();

    [FactIntegration]
    public async Task Quatre_etiquettes_d_office_puis_pose_filtre_et_suppression()
    {
        var referentiel = await Dir.GetOk($"{P}/referentiel");
        Assert.True(referentiel["gererEtiquettes"]!.GetValue<bool>());
        var office = referentiel["etiquettes"]!.AsArray().ToDictionary(x => x!.Texte("libelle"), x => x!.Texte("couleur"));
        Assert.Equal(("rouge", "orange", "gris", "jaune"), (office["Urgent"], office["Intermédiaire"], office["Normal"], office["Changement de client"]));

        var libelle = $"Et {Preparation.Lettres()}";
        var a = await Dir.PostOk(E, new { libelle = $"  {libelle} A ", couleur = "bleu" });
        var b = await Dir.PostOk(E, new { libelle = $"{libelle} B", couleur = "vert" });
        Assert.Equal($"{libelle} A", a.Texte("libelle"));
        foreach (var mauvais in new[] { new { libelle = "", couleur = "bleu" }, new { libelle = new string('x', 41), couleur = "bleu" }, new { libelle = "x", couleur = "red;background:url(x)" } })
            await Refuse(Dir.PostAsync(E, mauvais), HttpStatusCode.BadRequest, "étiquette refusée");
        await Refuse(Dir.PostAsync(E, new { libelle = $"{libelle} a".ToUpperInvariant(), couleur = "rose" }), HttpStatusCode.Conflict, "doublon");
        await Refuse(Dir.PutAsync($"{E}/{b.Id()}", new { libelle = $"{libelle} A", couleur = "vert" }), HttpStatusCode.Conflict, "doublon au renommage");

        var demande = await Dir.PostOk(P, new { libelle });
        var url = $"{P}/{demande.Id()}";
        Assert.Empty(Noms(demande));
        await Dir.PutOk($"{url}/etiquettes/{b.Id()}", new { });
        await Dir.PutOk($"{url}/etiquettes/{a.Id()}", new { });
        var posee = await Dir.PutOk($"{url}/etiquettes/{a.Id()}", new { });
        Assert.Equal([$"{libelle} A", $"{libelle} B"], Noms(posee));
        // La version n'avance pas : une saisie préparée avant la pose passe encore.
        Assert.Equal(1, posee["version"]!.GetValue<int>());
        await Dir.PutOk(url, new { libelle, version = 1 });
        Assert.Equal(2, Noms((await Dir.GetOk($"{P}?q={libelle}"))["items"]![0]!).Count);
        Assert.Single((await Dir.GetOk($"{P}?q={libelle}&etiquette={a.Id()}"))["items"]!.AsArray());
        await SupprimerOk(Dir, $"{url}/etiquettes/{b.Id()}");
        Assert.Empty((await Dir.GetOk($"{P}?q={libelle}&etiquette={b.Id()}"))["items"]!.AsArray());

        var renommee = await Dir.PutOk($"{E}/{a.Id()}", new { libelle = $"{libelle} C", couleur = "violet" });
        Assert.Equal("violet", renommee.Texte("couleur"));
        var compte = (await Dir.GetOk($"{P}/referentiel"))["etiquettes"]!.AsArray().Single(x => x!.Id() == a.Id())!;
        Assert.Equal(1, compte["demandes"]!.GetValue<int>());
        await SupprimerOk(Dir, $"{E}/{a.Id()}");
        Assert.Empty(Noms(await Dir.GetOk(url)));
        await SupprimerOk(Dir, $"{E}/{b.Id()}");
        await Refuse(Dir.PutAsync($"{url}/etiquettes/{a.Id()}", new { }), HttpStatusCode.Conflict, "étiquette supprimée");

        // Une demande annulée ne se modifie plus, étiquettes comprises.
        var c = await Dir.PostOk(E, new { libelle = $"{libelle} D", couleur = "rose" });
        await Dir.PostOk($"{url}/annuler", new { motif = "Essai" });
        await Refuse(Dir.PutAsync($"{url}/etiquettes/{c.Id()}", new { }), HttpStatusCode.Conflict, "demande annulée");
        await SupprimerOk(Dir, $"{E}/{c.Id()}");
    }

    [FactIntegration]
    public async Task Seuls_l_ingenieur_en_chef_le_chef_de_projet_et_le_directeur_les_gerent_et_les_posent()
    {
        var urgent = (await Dir.GetOk($"{P}/referentiel"))["etiquettes"]!.AsArray().Single(x => x!.Texte("libelle") == "Urgent")!.Id();
        var ingenieur = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Ingenieur));
        var demande = await ingenieur.PostOk(P, new { libelle = $"Et {Preparation.Lettres()}" });
        var url = $"{P}/{demande.Id()}";

        foreach (var role in new[] { Roles.IngenieurChef, Roles.ChefProjet })
        {
            var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
            var e = await s.PostOk(E, new { libelle = $"Et {Preparation.Lettres()}", couleur = "marron" });
            await s.PutOk($"{url}/etiquettes/{urgent}", new { });
            await SupprimerOk(s, $"{url}/etiquettes/{urgent}");
            await SupprimerOk(s, $"{E}/{e.Id()}");
        }

        await Dir.PutOk($"{url}/etiquettes/{urgent}", new { });
        // L'ingénieur les voit seulement.
        var vue = await ingenieur.GetOk(url);
        Assert.Equal(["Urgent"], Noms(vue));
        Assert.False(vue["gestes"]!["etiqueter"]!.GetValue<bool>());
        Assert.False((await ingenieur.GetOk($"{P}/referentiel"))["gererEtiquettes"]!.GetValue<bool>());
        await Refuse(ingenieur.PostAsync(E, new { libelle = "x", couleur = "bleu" }), HttpStatusCode.Forbidden, "créer");
        await Refuse(ingenieur.PutAsync($"{E}/{urgent}", new { libelle = "x", couleur = "bleu" }), HttpStatusCode.Forbidden, "modifier");
        await Refuse(ingenieur.DeleteAsync($"{E}/{urgent}"), HttpStatusCode.Forbidden, "supprimer");
        await Refuse(ingenieur.PutAsync($"{url}/etiquettes/{urgent}", new { }), HttpStatusCode.Forbidden, "poser");
        await Refuse(ingenieur.DeleteAsync($"{url}/etiquettes/{urgent}"), HttpStatusCode.Forbidden, "retirer");
    }
}
