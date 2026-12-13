using System.Net;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Compte limité à une société (claim entite, décidé le 2026-12-12) : pièces de l'autre société cachées, créations refusées, listes filtrées.</summary>
public class ControleSocieteTests(BaseDeTest bd) : TestIntegration(bd)
{
    [FactIntegration]
    public async Task Un_compte_limite_a_BBR_ne_voit_ni_ne_cree_rien_chez_APT()
    {
        var factureApt = await Prep.FactureAsync("APT");
        var factureBbr = await Prep.FactureAsync("BBR");
        var limite = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableAdministratif, "BBR"));

        // Pièce de l'autre société ouverte par son identifiant : comme si elle n'existait pas.
        await Session.Verifier(await limite.GetAsync($"/api/factures/{factureApt.Id()}"), HttpStatusCode.NotFound, "facture APT par identifiant");
        await Session.Verifier(await limite.GetAsync($"/api/factures/{factureApt.Id()}/pdf"), HttpStatusCode.NotFound, "PDF de la facture APT");
        await Session.Verifier(await limite.GetAsync($"/api/factures/{factureBbr.Id()}"), HttpStatusCode.OK, "facture BBR par identifiant");

        // Création sur un projet de l'autre société : 403 avec le message commun.
        var (projetApt, _, dalles) = await Prep.ProjetLivrableAsync("APT");
        var bl = await Prep.BonLivraisonAsync(projetApt.Id(), dalles);
        var refus = await Prep.CreerFactureAsync(limite, projetApt.Id(), [bl.Id()]);
        await Session.Verifier(refus, HttpStatusCode.Forbidden, "facture sur un projet APT");
        Assert.Equal(RefusEntite.MessageProjet("APT", "BBR"), await Session.Message(refus));

        // Listes : seulement sa société, même en demandant l'autre.
        foreach (var chemin in new[] { "/api/factures?pageSize=100", "/api/factures?pageSize=100&entite=APT" })
        {
            var items = (await limite.GetOk(chemin))["items"]!.AsArray();
            Assert.All(items, f => Assert.Equal("BBR", f!.Texte("entite")));
            Assert.DoesNotContain(items, f => f!.Id() == factureApt.Id());
        }
        Assert.Contains((await limite.GetOk("/api/factures?pageSize=100"))["items"]!.AsArray(), f => f!.Id() == factureBbr.Id());
        var projets = (await limite.GetOk("/api/projets?pageSize=100"))["items"]!.AsArray();
        Assert.All(projets, p => Assert.Equal("BBR", p!.Texte("entite")));

        // Le directeur, lui, voit les deux sociétés.
        var tout = (await Dir.GetOk("/api/factures?pageSize=100"))["items"]!.AsArray();
        Assert.Contains(tout, f => f!.Id() == factureApt.Id());
        Assert.Contains(tout, f => f!.Id() == factureBbr.Id());
    }
}
