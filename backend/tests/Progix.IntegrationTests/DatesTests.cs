using System.Net;
using Progix.IntegrationTests.Infrastructure;

namespace Progix.IntegrationTests;

/// <summary>Dates reçues par l'API (2026-12-24) : une année en cours de frappe n'est jamais enregistrée.</summary>
public class DatesTests(BaseDeTest bd) : TestIntegration(bd)
{
    [FactIntegration]
    public async Task Une_annee_impossible_est_refusee_avec_un_message()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        foreach (var date in new[] { "0002-03-15", "0202-03-15", "1899-12-31", "2101-01-01", "20261-03-15", "2026-02-30", "" })
        {
            var r = await Dir.PutAsync($"/api/execution/{dalle}/prevue", new { date });
            await Session.Verifier(r, HttpStatusCode.BadRequest, date);
            Assert.Contains("quatre chiffres", await Session.Message(r));
            await Session.Verifier(await Dir.PostAsync("/api/planning", new { libelle = "x", dateEntree = date }), HttpStatusCode.BadRequest, $"demande, {date}");
        }
        foreach (var date in new[] { "1900-01-01", "2027-03-15", "2100-12-31" })
            Assert.Equal(date, (await Dir.PutOk($"/api/execution/{dalle}/prevue", new { date }))["execution"]!.Texte("prevue"));
        Assert.Null((await Dir.PutOk($"/api/execution/{dalle}/prevue", new { date = (string?)null }))["execution"]!["prevue"]);
    }
}
