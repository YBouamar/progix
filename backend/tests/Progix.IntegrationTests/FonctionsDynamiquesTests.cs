using System.Net;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Fonctions dynamiques : les droits réglés dans « Fonctions et droits » s'appliquent à chaque requête (intergiciel UseControleDroits).</summary>
public class FonctionsDynamiquesTests(BaseDeTest bd) : TestIntegration(bd)
{
    private Task<System.Text.Json.Nodes.JsonNode> ReglerAsync(string code, Dictionary<string, int> niveaux) =>
        Dir.PutOk($"/api/fonctions/{code}", new
        {
            label = $"Fonction de test {code[^6..]}", accesComplet = false, qualites = Array.Empty<string>(), seulementAffectations = false,
            pageArrivee = (string?)null, niveaux,
        });

    [FactIntegration]
    public async Task Une_fonction_sans_un_droit_recoit_403_sur_la_route_correspondante()
    {
        var code = (await Dir.PostOk("/api/fonctions", new { label = $"Lecteur clients {Preparation.Lettres()}", copieDe = (string?)null })).Texte("code");
        await ReglerAsync(code, new() { [Droits.Clients] = Droits.Consultation });
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(code));

        // Consultation accordée : la liste des clients s'ouvre ; la création est refusée par l'intergiciel.
        await Session.Verifier(await s.GetAsync("/api/partenaires?pageSize=5"), HttpStatusCode.OK, "liste des clients");
        var creation = await s.PostAsync("/api/partenaires", new { type = "client_final", nature = "morale", raisonSociale = "Interdit SARL" });
        await Session.Verifier(creation, HttpStatusCode.Forbidden, "création d'un client en consultation seule");
        Assert.StartsWith("Votre fonction permet seulement de consulter", await Session.Message(creation));

        // Aucun droit sur les factures : refus de la liste.
        var factures = await s.GetAsync("/api/factures");
        await Session.Verifier(factures, HttpStatusCode.Forbidden, "liste des factures sans le droit");
        Assert.StartsWith("Votre fonction n'a pas accès", await Session.Message(factures));

        // Le droit ajouté à la fonction vaut tout de suite, sans nouvelle connexion.
        await ReglerAsync(code, new() { [Droits.Clients] = Droits.Consultation, [Droits.Factures] = Droits.Consultation });
        await Session.Verifier(await s.GetAsync("/api/factures"), HttpStatusCode.OK, "liste des factures après ajout du droit");

        // Et retiré, il se perd aussitôt.
        await ReglerAsync(code, new() { [Droits.Factures] = Droits.Consultation });
        await Session.Verifier(await s.GetAsync("/api/partenaires?pageSize=5"), HttpStatusCode.Forbidden, "liste des clients après retrait du droit");
    }
}
