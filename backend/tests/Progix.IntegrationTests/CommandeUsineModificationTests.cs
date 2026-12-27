using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;

namespace Progix.IntegrationTests;

/// <summary>Modification d'une commande usine déjà soumise, enregistrée en base.</summary>
public class CommandeUsineModificationTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static object Tendon(string numero, decimal longueur, string sens = "X") => new { numero, torons = 1, sens, longueur, ancrages = 1 };

    /// <summary>Des tendons ajoutés entre ceux de la commande (câbles inclinés oubliés, 2026-12-27) : l'enregistrement échouait dès qu'une ligne inchangée changeait de place.</summary>
    [FactIntegration]
    public async Task Des_tendons_s_ajoutent_et_se_retirent_au_milieu_de_la_commande()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var did = await Prep.DalleAsync(pid);
        await Bd.SqlAsync("UPDATE projets.dalles SET \"EtapesFaites\" = 4 WHERE \"Id\" = @id", did);
        await Bd.SqlAsync("INSERT INTO projets.etapes (\"Id\", \"DalleId\", \"Numero\", \"FaitLe\", \"FaitPar\", \"CreatedAt\") VALUES (gen_random_uuid(), @id, 4, now(), 'Test', now())", did);
        var c = $"/api/projets/{pid}/dalles/{did}/commandes";
        var cid = (await Dir.PostOk(c, new { surface = 100m, tendons = new[] { Tendon("1002", 10m), Tendon("1005", 11m), Tendon("996", 12m, "Y") }, accessoires = Array.Empty<object>() })).Id();

        async Task<string[]> Modifier(params object[] tendons)
        {
            await Dir.PutOk($"{c}/{cid}", new { surface = 100m, tendons, accessoires = Array.Empty<object>() });
            return [.. (await Dir.GetOk($"{c}/{cid}"))["commande"]!["tendons"]!.AsArray().Select(t => $"{t!.Texte("numero")}:{t!["longueur"]!.GetValue<decimal>():0}").Order(StringComparer.Ordinal)];
        }
        Assert.Equal(["1002:10", "1003:16", "1004:18", "1005:11", "996:12"],
            await Modifier(Tendon("1002", 10m), Tendon("1005", 11m), Tendon("996", 12m, "Y"), Tendon("1003", 16m), Tendon("1004", 18m)));
        // Orientation corrigée en INC : gardée en base et tracée.
        await Dir.PutOk($"{c}/{cid}", new { surface = 100m, tendons = new[] { Tendon("1002", 10m), Tendon("1003", 16m, "inc"), Tendon("1004", 18m), Tendon("1005", 11m), Tendon("996", 12m, "Y") }, accessoires = Array.Empty<object>() });
        var lu = (await Dir.GetOk($"{c}/{cid}"))["commande"]!;
        Assert.Equal("INC", lu["tendons"]!.AsArray().First(t => t!.Texte("numero") == "1003")!.Texte("sens"));
        Assert.Contains("X → INC", System.Text.RegularExpressions.Regex.Unescape(lu["modifications"]!.ToJsonString()));
        Assert.Equal(["1003:16", "1005:11", "996:13"], await Modifier(Tendon("1003", 16m), Tendon("1005", 11m), Tendon("996", 13m, "Y")));
    }
}
