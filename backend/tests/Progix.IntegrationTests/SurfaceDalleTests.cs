using System.Net;
using Progix.IntegrationTests.Infrastructure;

namespace Progix.IntegrationTests;

/// <summary>Surface d'une dalle chiffrée dans un devis envoyé ou validé : sa modification impose une nouvelle version du devis.</summary>
public class SurfaceDalleTests(BaseDeTest bd) : TestIntegration(bd)
{
    private Task<HttpResponseMessage> ModifierAsync(Guid projetId, Guid dalleId, decimal surface, string? detail = null) =>
        Dir.PutAsync($"/api/projets/{projetId}/dalles/{dalleId}", new { bloc = "A", immeuble = (string?)null, niveau = 1, detail, surface });

    [FactIntegration]
    public async Task La_surface_d_une_dalle_chiffree_dans_un_devis_valide_ne_se_modifie_pas()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("APT");
        var (pid, did) = (p.Id(), dalles[0]);

        // Surface différente de celle du devis validé : refus de saisie, le message nomme le devis.
        var refus = await ModifierAsync(pid, did, 350);
        await Session.Verifier(refus, HttpStatusCode.BadRequest, "surface différente de celle du devis validé");
        Assert.Contains("La surface est chiffrée dans le devis", await refus.Content.ReadAsStringAsync());
        Assert.Equal(300m, (await Dir.GetOk($"/api/projets/{pid}/dalles"))["dalles"]!.AsArray().Single(d => d!.Id() == did)!.Nombre("surface"));

        // Même surface (seul le détail change) : autorisé.
        await Session.Verifier(await ModifierAsync(pid, did, 300, "Plancher haut"), HttpStatusCode.OK, "détail modifié, surface inchangée");
    }

    [FactIntegration]
    public async Task La_surface_d_une_dalle_sans_devis_se_modifie_librement()
    {
        var p = await Prep.ProjetAsync(await Prep.ClientAsync(), "APT");
        var did = await Prep.DalleAsync(p.Id(), 300);
        await Session.Verifier(await ModifierAsync(p.Id(), did, 350), HttpStatusCode.OK, "surface d'une dalle sans devis");
        Assert.Equal(350m, (await Dir.GetOk($"/api/projets/{p.Id()}/dalles"))["dalles"]!.AsArray().Single(d => d!.Id() == did)!.Nombre("surface"));
    }
}
