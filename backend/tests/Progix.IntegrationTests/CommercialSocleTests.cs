using System.Net;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Socle de l'activité commerciale (lot 0) : nouvelles fonctions, droits du technico-commercial, points d'accès du socle.</summary>
public class CommercialSocleTests(BaseDeTest bd) : TestIntegration(bd)
{
    [FactIntegration]
    public async Task Les_cinq_fonctions_commerciales_existent_et_l_agent_commercial_n_est_plus_propose()
    {
        var codes = (await Dir.GetOk("/api/roles")).AsArray().Select(r => r!.Texte("code")).ToList();
        foreach (var f in new[] { Roles.TechnicoCommercial, Roles.DirecteurCommercial, Roles.ManagerCommercial, Roles.ComptabiliteClient, Roles.SecretariatCommercial })
            Assert.Contains(f, codes);
        Assert.DoesNotContain(Roles.AgentCommercial, codes);
    }

    [FactIntegration]
    public async Task Un_technico_commercial_n_a_que_le_menu_commercial()
    {
        var tc = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.TechnicoCommercial, Entites.Bbr));
        var moi = await tc.GetOk("/api/auth/me");
        var ouvertes = moi["fonctionnalites"]!.AsObject().Where(x => x.Value!.GetValue<int>() > 0).Select(x => x.Key).ToList();
        Assert.Contains(Droits.ComAffaires, ouvertes);
        // Le planning des demandes s'y ajoute : il y suit les siennes (2026-12-23).
        Assert.All(ouvertes.Where(c => c != Droits.Planning), code => Assert.StartsWith("com_", code));
        Assert.Equal("/commercial", moi.Texte("pageArrivee"));

        // Le socle répond, le reste de PROGIX est fermé.
        var compteurs = await tc.GetOk("/api/commercial/a-traiter");
        Assert.Equal(0, compteurs["cValidations"]!.GetValue<int>());
        await tc.GetOk("/api/notifications/commercial");
        await Session.Verifier(await tc.GetAsync("/api/projets"), HttpStatusCode.Forbidden, "liste des projets pour un technico-commercial");
        await Session.Verifier(await tc.GetAsync("/api/partenaires?pageSize=5"), HttpStatusCode.Forbidden, "liste des partenaires pour un technico-commercial");
    }

    [FactIntegration]
    public async Task Le_commercial_d_un_projet_se_choisit_parmi_les_technico_commerciaux()
    {
        // Le bouton « Ajouter » de la fiche projet crée désormais un technico-commercial (décision D6).
        var nom = Preparation.Lettres(7);
        var liste = await Dir.PostOk("/api/commerciaux", new { prenom = "Vente", nom, email = $"{nom}@progix.example" });
        Assert.Contains(liste["commerciaux"]!.AsArray(), c => c!.Texte("nom") == $"Vente {nom}");
    }
}
