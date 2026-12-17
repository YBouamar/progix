using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Filtres par colonne des pages de liste (décidé le 2026-12-17) : texte « contient », choix multiple séparé par des virgules,
/// période `xxxDu` / `xxxAu`, bornes `xxxMin` / `xxxMax`, « oui » / « non ». Chaque essai isole ses données par un nom de client unique.
/// </summary>
public class FiltresListesTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static List<Guid> Ids(JsonNode liste) => liste["items"]!.AsArray().Select(x => x!.Id()).ToList();

    [FactIntegration]
    public async Task Les_projets_se_filtrent_par_client_societe_dalles_surface_et_code()
    {
        var nom = $"Filtre projets {Preparation.Lettres()}";
        var client = await Prep.ClientAsync(nom);
        var a = await Prep.ProjetAsync(client, Entites.Apt);
        await Prep.DalleAsync(a.Id(), 120);
        var b = await Prep.ProjetAsync(client, Entites.Bbr);
        await Prep.DalleAsync(b.Id(), 500);
        await Prep.DalleAsync(b.Id(), 500);
        var c = Uri.EscapeDataString(nom);

        var tous = Ids(await Dir.GetOk($"/api/projets?pageSize=100&client={c}"));
        Assert.Equal([a.Id(), b.Id()], tous.OrderBy(x => x == b.Id()).ToList());
        Assert.Equal([a.Id()], Ids(await Dir.GetOk($"/api/projets?pageSize=100&client={c}&entite={Entites.Apt}")));
        Assert.Equal(2, Ids(await Dir.GetOk($"/api/projets?pageSize=100&client={c}&entite={Entites.Apt},{Entites.Bbr}")).Count);
        Assert.Equal([b.Id()], Ids(await Dir.GetOk($"/api/projets?pageSize=100&client={c}&surfaceMin=200")));
        Assert.Equal([a.Id()], Ids(await Dir.GetOk($"/api/projets?pageSize=100&client={c}&dallesMax=1")));
        Assert.Equal([a.Id()], Ids(await Dir.GetOk($"/api/projets?pageSize=100&client={c}&code={Uri.EscapeDataString(a.Texte("code"))}")));
        Assert.Equal(2, Ids(await Dir.GetOk($"/api/projets?pageSize=100&client={c}&bloque=non&ville=casa")).Count);
        Assert.Empty(Ids(await Dir.GetOk($"/api/projets?pageSize=100&client={c}&bloque=oui")));
        var hier = Preparation.Aujourdhui.AddDays(-1).ToString("yyyy-MM-dd");
        Assert.Empty(Ids(await Dir.GetOk($"/api/projets?pageSize=100&client={c}&dateCreationAu={hier}")));
    }

    [FactIntegration]
    public async Task Les_factures_se_filtrent_par_client_numero_montant_regle_et_reste()
    {
        var nom = $"Filtre factures {Preparation.Lettres()}";
        var client = await Prep.ClientAsync(nom);
        var f = await Prep.FactureAsync(Entites.Apt, client);
        var c = Uri.EscapeDataString(nom);
        var ttc = f.Nombre("totalTTC");
        var inv = System.Globalization.CultureInfo.InvariantCulture;

        Assert.Equal([f.Id()], Ids(await Dir.GetOk($"/api/factures?client={c}")));
        Assert.Equal([f.Id()], Ids(await Dir.GetOk($"/api/factures?client={c}&numero={Uri.EscapeDataString(f.Texte("numero"))}")));
        Assert.Equal([f.Id()], Ids(await Dir.GetOk($"/api/factures?client={c}&montantMin={(ttc - 1).ToString(inv)}&montantMax={(ttc + 1).ToString(inv)}")));
        Assert.Empty(Ids(await Dir.GetOk($"/api/factures?client={c}&montantMin={(ttc + 1).ToString(inv)}")));
        // Sans encaissement : rien de réglé, tout reste dû.
        Assert.Equal([f.Id()], Ids(await Dir.GetOk($"/api/factures?client={c}&resteMin=1")));
        Assert.Empty(Ids(await Dir.GetOk($"/api/factures?client={c}&regleMin=1")));
        Assert.Empty(Ids(await Dir.GetOk($"/api/factures?client={c}&entite={Entites.Bbr}")));
        var demain = Preparation.Aujourdhui.AddDays(1).ToString("yyyy-MM-dd");
        Assert.Empty(Ids(await Dir.GetOk($"/api/factures?client={c}&dateFactureDu={demain}")));
    }

    [FactIntegration]
    public async Task Les_devis_se_filtrent_par_client_numero_montant_et_echeance()
    {
        var nom = $"Filtre devis {Preparation.Lettres()}";
        var client = await Prep.ClientAsync(nom);
        var p = await Prep.ProjetAsync(client, Entites.Apt);
        await Prep.DalleAsync(p.Id(), 300);
        var d = await Prep.DevisValideAsync(p.Id());
        var c = Uri.EscapeDataString(nom);
        var ttc = d.Nombre("totalTTC");
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        // Échéance : date du devis + durée de validité, calculée en SQL par le filtre.
        var echeance = DateOnly.Parse(d.Texte("echeance"));

        Assert.Equal([d.Id()], Ids(await Dir.GetOk($"/api/devis?pageSize=100&client={c}")));
        Assert.Equal([d.Id()], Ids(await Dir.GetOk($"/api/devis?pageSize=100&client={c}&numero={Uri.EscapeDataString(d.Texte("numero"))}&projet={Uri.EscapeDataString(p.Texte("code"))}")));
        Assert.Empty(Ids(await Dir.GetOk($"/api/devis?pageSize=100&client={c}&montantMax={(ttc - 1).ToString(inv)}")));
        Assert.Equal([d.Id()], Ids(await Dir.GetOk($"/api/devis?pageSize=100&client={c}&echeanceAu={echeance:yyyy-MM-dd}")));
        Assert.Empty(Ids(await Dir.GetOk($"/api/devis?pageSize=100&client={c}&echeanceDu={echeance.AddDays(1):yyyy-MM-dd}")));
    }
}
