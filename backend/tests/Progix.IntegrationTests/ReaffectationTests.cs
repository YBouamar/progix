using System.Net;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Réaffectation d'un projet à l'autre entité : nouveau code, renumérotation de ses documents (ancien numéro gardé), refus pour un compte limité.</summary>
public class ReaffectationTests(BaseDeTest bd) : TestIntegration(bd)
{
    [FactIntegration]
    public async Task La_reaffectation_renumerote_le_projet_et_ses_documents()
    {
        var facture = await Prep.FactureAsync("APT");
        var projet = facture["projetId"]!.GetValue<Guid>();
        var ancienCode = facture.Texte("projetCode");
        var ancienneFacture = facture.Texte("numero");
        var bonId = (await Dir.GetOk($"/api/livraisons?projetId={projet}"))["items"]!.AsArray().Single()!.Id();
        var ancienBon = (await Dir.GetOk($"/api/livraisons/{bonId}")).Texte("numero");

        // Dernière facture BBR avant la réaffectation : la facture réaffectée prend le numéro suivant de la série BBR.
        // BECOMAR émet sans numéro : la facture est numérotée pour fixer le dernier numéro FAC de BBR.
        var derniereBbr = (await Dir.PostOk($"/api/factures/{(await Prep.FactureAsync("BBR")).Id()}/numeroter")).Texte("numero");

        var p = await Dir.PostOk($"/api/projets/{projet}/reaffecter", new { entite = "BBR" });
        Assert.Equal("BBR", p.Texte("entite"));
        Assert.StartsWith($"BBR-{ancienCode.Split('-')[1]}-", p.Texte("code"));

        var f = await Dir.GetOk($"/api/factures/{facture.Id()}");
        Assert.Equal("BBR", f.Texte("entite"));
        // Le nouveau numéro vient du compteur BBR ; l'ancien est gardé avec son entité : « FAC-00004-2026 (APT) ».
        Assert.Equal($"{ancienneFacture} (APT)", f.Texte("ancienNumero"));
        Assert.Matches(@"^FAC-\d{5}-\d{4}$", f.Texte("numero"));
        Assert.Equal(Preparation.Rang(derniereBbr) + 1, Preparation.Rang(f.Texte("numero")));

        var b = await Dir.GetOk($"/api/livraisons/{bonId}");
        Assert.Equal("BBR", b.Texte("entite"));
        Assert.Equal($"{ancienBon} (APT)", b.Texte("ancienNumero"));

        // Même entité : refus.
        var deja = await Dir.PostAsync($"/api/projets/{projet}/reaffecter", new { entite = "BBR" });
        await Session.Verifier(deja, HttpStatusCode.Conflict, "réaffectation vers la même entité");
    }

    [FactIntegration]
    public async Task Un_compte_limite_a_une_societe_ne_reaffecte_pas()
    {
        var limite = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableAdministratif, "BBR"));
        var client = await Prep.ClientAsync();
        var apt = (await Prep.ProjetAsync(client, "APT")).Id();
        var bbr = await Prep.ProjetAsync(client, "BBR");

        // Projet de l'autre société : fermé par l'intergiciel.
        var r1 = await limite.PostAsync($"/api/projets/{apt}/reaffecter", new { entite = "BBR" });
        await Session.Verifier(r1, HttpStatusCode.Forbidden, "réaffectation d'un projet APT");
        Assert.Equal(RefusEntite.MessageProjet("APT", "BBR"), await Session.Message(r1));

        // Projet de sa propre société : le changement revient à une personne qui voit les deux sociétés.
        var r2 = await limite.PostAsync($"/api/projets/{bbr.Id()}/reaffecter", new { entite = "APT" });
        await Session.Verifier(r2, HttpStatusCode.Forbidden, "réaffectation d'un projet BBR par un compte limité");
        Assert.StartsWith("Votre compte est limité à une société", await Session.Message(r2));
        Assert.Equal(bbr.Texte("code"), (await Dir.GetOk($"/api/projets/{bbr.Id()}")).Texte("code"));
    }
}
