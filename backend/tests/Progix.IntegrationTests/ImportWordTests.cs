using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;
using Progix.Tests.Partenaires;

namespace Progix.IntegrationTests;

/// <summary>Import Word d'un client (décidé le 2026-12-23) : la lecture n'écrit rien, l'enregistrement crée tout ou rien.</summary>
public class ImportWordTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string P = "/api/partenaires/import-word";

    private static Task<HttpResponseMessage> Deposer(Session s, byte[] contenu, string nom = "fiche.docx")
    {
        var corps = new MultipartFormDataContent { { new ByteArrayContent(contenu), "fichier", nom } };
        return s.Client.PostAsync(P, corps);
    }

    private static string Chiffres(int n) => string.Concat(Enumerable.Range(0, n).Select(_ => Random.Shared.Next(10)));
    private async Task<int> TotalAsync() => (await Dir.GetOk("/api/partenaires?pageSize=1"))["total"]!.GetValue<int>();
    private static object Societe(string nom, string? ice = null, string? telephone = null, string? adresse = null) =>
        new { type = "client_final", nature = "morale", raisonSociale = nom, ice, telephone, adresse, exonereTva = true };
    private static object Autre(string type, string? nom) => new { type, nature = "autre", raisonSociale = nom, exonereTva = false };

    [FactIntegration]
    public async Task La_lecture_n_ecrit_rien_et_refuse_ce_qu_elle_ne_connait_pas()
    {
        var avant = await TotalAsync();
        var r = await Deposer(Dir, DocumentsFabriques.Contrat());
        await Session.Verifier(r, HttpStatusCode.OK, "lecture");
        var d = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        Assert.Equal(("contrat", "ZZ123456", "1980-03-05"), (d.Texte("document"), d["client"]!.Texte("cin"), d["client"]!.Texte("dateNaissance")));
        Assert.Equal(["bet", "bct", "architecte", "laboratoire"], d["partenaires"]!.AsArray().Select(p => p!.Texte("type")));
        Assert.Contains("non reconnu", await Session.Message(await Deposer(Dir, DocumentsFabriques.Docx(DocumentsFabriques.P("Bonjour")))));
        Assert.Contains(".docx", await Session.Message(await Deposer(Dir, DocumentsFabriques.Contrat(), "fiche.doc")));
        Assert.Contains("5 Mo", await Session.Message(await Deposer(Dir, new byte[5 * 1024 * 1024 + 1])));
        Assert.Equal(avant, await TotalAsync());
    }

    [FactIntegration]
    public async Task Tout_s_enregistre_ensemble_ou_rien()
    {
        var connu = await Prep.ClientAsync();
        var iceConnu = (await Dir.GetOk($"/api/partenaires/{connu}")).Texte("ice");
        var avant = await TotalAsync();
        string nom = $"Import {Preparation.Lettres()}", ice = Chiffres(15);
        // Partenaire sans nom, client au double ICE, valeur trop longue, fiche existante inconnue : rien n'est créé.
        async Task Refuse(HttpStatusCode code, object client, params object[] partenaires) =>
            await Session.Verifier(await Dir.PostAsync($"{P}/enregistrer", new { client, partenaires }), code, "refus");
        await Refuse(HttpStatusCode.BadRequest, new { action = "creer", fiche = Societe(nom, ice) }, new { action = "creer", fiche = Autre("bet", null) });
        await Refuse(HttpStatusCode.Conflict, new { action = "creer", fiche = Societe(nom, iceConnu) }, new { action = "creer", fiche = Autre("bet", "BET X") });
        await Refuse(HttpStatusCode.Conflict, new { action = "creer", fiche = Societe(nom, ice) }, new { action = "creer", fiche = Societe(nom + " bis", ice) });
        await Refuse(HttpStatusCode.BadRequest, new { action = "creer", fiche = Societe(nom, ice, adresse: new string('x', 301)) });
        await Refuse(HttpStatusCode.BadRequest, new { action = "existante", partenaireId = Guid.NewGuid() }, new { action = "creer", fiche = Autre("bet", "BET X") });
        await Refuse(HttpStatusCode.Conflict, new { action = "existante", partenaireId = connu }, new { action = "ignorer" });
        Assert.Equal(avant, await TotalAsync());

        var r = await Dir.PostOk($"{P}/enregistrer", new
        {
            client = new { action = "creer", fiche = Societe(nom, ice) },
            partenaires = new object[] { new { action = "creer", fiche = Autre("bet", $"BET {nom}") }, new { action = "existante", partenaireId = connu }, new { action = "ignorer" } },
        });
        Assert.Equal(2, r["crees"]!.GetValue<int>());
        Assert.Equal(avant + 2, await TotalAsync());
        var fiche = await Dir.GetOk($"/api/partenaires/{r["clientId"]!.GetValue<Guid>()}");
        // Contrôlée à l'écran, elle n'est pas « À vérifier » ; l'exonération de TVA ne vient jamais du document.
        Assert.Equal((nom, "import_word", false, false), (fiche.Texte("nom"), fiche.Texte("provenance"), fiche["aVerifier"]!.GetValue<bool>(), fiche["exonereTva"]!.GetValue<bool>()));
    }

    [FactIntegration]
    public async Task Seuls_ceux_qui_modifient_les_clients_importent()
    {
        var des = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Dessinateur));
        await Session.Verifier(await Deposer(des, DocumentsFabriques.Contrat()), HttpStatusCode.Forbidden, "lecture");
        await Session.Verifier(await des.PostAsync($"{P}/enregistrer", new { client = new { action = "ignorer" } }), HttpStatusCode.Forbidden, "enregistrement");
        var ing = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Ingenieur));
        await Session.Verifier(await Deposer(ing, DocumentsFabriques.Contrat()), HttpStatusCode.OK, "ingénieur");
    }
}
