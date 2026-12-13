using System.Net;
using Progix.IntegrationTests.Infrastructure;

namespace Progix.IntegrationTests;

/// <summary>Plafond des espèces : 5 000 DH par client et par mois civil, contrôlé à l'encaissement (et à la facture réglée en espèces).</summary>
public class PlafondEspecesTests(BaseDeTest bd) : TestIntegration(bd)
{
    private Task<HttpResponseMessage> PayerAsync(Guid projetId, Guid dalleId, decimal montant, string mode = "especes", DateOnly? date = null) =>
        Dir.PostAsync($"/api/projets/{projetId}/paiements", new
        {
            datePaiement = date ?? Preparation.Aujourdhui, mode, reference = mode == "virement" ? "VIR-TEST" : null, banque = (string?)null,
            echeanceEffet = (DateOnly?)null, motDePasse = BaseDeTest.MotDePasse, dalles = new[] { new { dalleId, montant } },
        });

    [FactIntegration]
    public async Task Le_plafond_mensuel_par_client_bloque_l_encaissement_qui_le_depasse()
    {
        var (p, client, dalles) = await Prep.ProjetLivrableAsync("APT");
        var pid = p.Id();

        await Session.Verifier(await PayerAsync(pid, dalles[0], 3000), HttpStatusCode.OK, "3 000 DH en espèces");
        var refus = await PayerAsync(pid, dalles[0], 2500);
        await Session.Verifier(refus, HttpStatusCode.Conflict, "2 500 DH de plus en espèces");
        Assert.StartsWith("Plafond des espèces dépassé", await Session.Message(refus));

        // Le reste du plafond passe exactement, puis plus rien en espèces ; un virement reste possible.
        await Session.Verifier(await PayerAsync(pid, dalles[0], 2000), HttpStatusCode.OK, "2 000 DH en espèces (plafond atteint)");
        await Session.Verifier(await PayerAsync(pid, dalles[0], 1), HttpStatusCode.Conflict, "1 DH au-delà du plafond");
        await Session.Verifier(await PayerAsync(pid, dalles[0], 1000, mode: "virement"), HttpStatusCode.OK, "virement après le plafond");

        // Plafond par client : un autre projet du même client, même société ou non, est concerné aussi.
        var (autre, _, autresDalles) = await Prep.ProjetLivrableAsync("BBR", client);
        await Session.Verifier(await PayerAsync(autre.Id(), autresDalles[0], 10), HttpStatusCode.Conflict, "même client, autre société");

        // Un autre client a son propre plafond.
        var (tiers, _, tiersDalles) = await Prep.ProjetLivrableAsync("APT");
        await Session.Verifier(await PayerAsync(tiers.Id(), tiersDalles[0], 5000), HttpStatusCode.OK, "autre client, 5 000 DH");
    }

    [FactIntegration]
    public async Task Le_plafond_se_compte_par_mois_civil()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("APT");
        var moisPrecedent = new DateOnly(Preparation.Aujourdhui.Year, Preparation.Aujourdhui.Month, 1).AddDays(-1);
        await Session.Verifier(await PayerAsync(p.Id(), dalles[0], 5000, date: moisPrecedent), HttpStatusCode.OK, "5 000 DH le mois précédent");
        await Session.Verifier(await PayerAsync(p.Id(), dalles[0], 5000), HttpStatusCode.OK, "5 000 DH ce mois-ci");
    }

    [FactIntegration]
    public async Task Une_facture_au_dela_du_plafond_ne_se_regle_pas_en_especes()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("APT");
        var bl = await Prep.BonLivraisonAsync(p.Id(), dalles);
        var r = await Prep.CreerFactureAsync(Dir, p.Id(), [bl.Id()], mode: "especes");
        await Session.Verifier(r, HttpStatusCode.Conflict, "facture de plus de 5 000 DH en espèces");
        Assert.Contains("ne peut pas être réglée en espèces", await Session.Message(r));
    }
}
