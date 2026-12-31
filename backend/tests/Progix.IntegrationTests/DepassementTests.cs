using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Dépassement du devis en pré-exécution (2026-12-25) : la dalle plus chère attend un accord avant de passer à l'exécution.</summary>
public class DepassementTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Raison = "Cette dalle dépasse le devis";
    private static string Pre(Guid pid) => $"/api/devis/projet/{pid}/pre-execution";
    private static string Comparaison(Guid pid) => $"/api/devis/projet/{pid}/comparaison";
    private static string Valider(Guid pid) => $"{Comparaison(pid)}/depassements/valider";
    private static JsonNode Dalle(JsonNode c, Guid id) => c["dalles"]!.AsArray().Single(x => x!["dalleId"]!.GetValue<Guid>() == id)!;
    private static bool Vrai(JsonNode n, string cle) => n[cle]!.GetValue<bool>();
    private static object Vue(JsonNode d) => new { dalleId = d["dalleId"]!.GetValue<Guid>(), montantDevis = d["devis"]!.Nombre("montantHT"), montantPreExecution = d["preExecution"]!.Nombre("montantHT") };

    private async Task<(Session S, Guid Id)> CompteAsync(string role)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
        return (s, (await s.GetOk("/api/auth/me")).Id());
    }

    private Task<JsonNode> ChiffrerAsync(Guid pid, decimal ratioActif, params Guid[] dalles) => Dir.PutOk(Pre(pid), new
    {
        lignes = dalles.Select(d => new { id = d, surface = 0m, ratioActif, ratioPassif = 4m, systemes = new[] { new { torons = 4, ancrages = 12m, gaine = 240m } } }).ToArray(),
    });

    /// <summary>Projet au devis validé, pré-exécution commencée : la première dalle dépasse le devis, la seconde en reste une copie.</summary>
    private async Task<(Guid Pid, Guid Chere, Guid Egale)> ProjetAsync()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var (chere, egale) = (await Prep.DalleAsync(pid), await Prep.DalleAsync(pid));
        await Prep.DevisValideAsync(pid);
        await Dir.PostOk(Pre(pid));
        await ChiffrerAsync(pid, 6, chere);
        return (pid, chere, egale);
    }

    private static async Task Retenue(HttpResponseMessage r, string quoi)
    {
        await Session.Verifier(r, HttpStatusCode.Conflict, quoi);
        var m = await Session.Message(r);
        Assert.Contains(Raison, m);
        Assert.DoesNotContain("DH", m);
    }

    [FactIntegration]
    public async Task Chaque_passage_vers_l_execution_est_retenu_jusqu_a_l_accord()
    {
        var (pid, chere, egale) = await ProjetAsync();
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        await Dir.PutOk($"/api/etudes/projets/{pid}/ingenieur", new { userId = ingId });
        var (ra, _) = await CompteAsync(Roles.ResponsableAdministratif);
        var (des, desId) = await CompteAsync(Roles.Dessinateur);
        foreach (var d in new[] { chere, egale })
        {
            await Bd.FichierAsync("dalle", d);
            // L'affectation d'un dessinateur reste possible sur une dalle retenue.
            await Dir.PostOk($"/api/execution/{d}/dessinateurs", new { userId = desId });
        }

        await Retenue(await ing.PostAsync($"/api/projets/{pid}/dalles/{chere}/fichiers/valider"), "validation des fichiers");
        await Retenue(await Dir.PostAsync($"/api/projets/{pid}/dalles/{chere}/fichiers/valider"), "validation des fichiers par le directeur");
        await Retenue(await des.PostAsync($"/api/execution/{chere}/dossiers", new { }), "dossier du menu Exécution");
        await Retenue(await des.PostAsync($"/api/projets/{pid}/dalles/{chere}/versions", new { }), "version des plans");
        await Retenue(await des.PostAsync($"/api/projets/{pid}/dalles/{chere}/etapes/1/realiser", new { }), "étape 1 réalisée");
        await Retenue(await ra.PostAsync($"/api/projets/{pid}/dalles/{chere}/etapes/1/forcer", new { motif = "Urgent" }), "étape 1 forcée");
        Assert.Equal(0, await Bd.EntierAsync("SELECT count(*) FROM projets.versions_plans WHERE \"DalleId\" = @id", chere));

        // Un motif explique, il n'autorise pas.
        await ing.PostOk($"{Comparaison(pid)}/motifs", new { dalleId = chere, nature = "prix", motif = "Plans modifiés par le BET" });
        await Retenue(await des.PostAsync($"/api/execution/{chere}/dossiers", new { }), "dossier après un motif");

        // La dalle sans dépassement n'attend pas l'autre.
        await ing.PostOk($"/api/projets/{pid}/dalles/{egale}/fichiers/valider");
        await des.PostOk($"/api/execution/{egale}/dossiers", new { });

        // Dépôt de fichiers, remarque et chiffrage restent ouverts : seule la suite l'attend.
        await Dir.PostOk($"/api/projets/{pid}/dalles/{chere}/remarques", new { niveau = "pre_execution", texte = "À revoir" });
        await ChiffrerAsync(pid, 6, chere);

        var c = await ra.GetOk(Comparaison(pid));
        Assert.Equal((true, 1), (Vrai(c, "peutValider"), c["depassementsAValider"]!.GetValue<int>()));
        c = await ra.PostOk(Valider(pid), new { dalles = new[] { Vue(Dalle(c, chere)) }, commentaire = " Accepté par le client " });
        var d1 = Dalle(c, chere);
        Assert.Equal((false, true, 0), (Vrai(d1, "aValider"), Vrai(d1, "hausse"), c["depassementsAValider"]!.GetValue<int>()));
        Assert.Equal("Accepté par le client", d1["accord"]!.Texte("commentaire"));

        await ing.PostOk($"/api/projets/{pid}/dalles/{chere}/fichiers/valider");
        await des.PostOk($"/api/projets/{pid}/dalles/{chere}/versions", new { });
        await ra.PostOk($"/api/projets/{pid}/dalles/{chere}/etapes/1/forcer", new { motif = "Urgent" });
    }

    [FactIntegration]
    public async Task Seuls_le_responsable_administratif_le_chef_de_projet_et_le_directeur_valident()
    {
        var (pid, chere, _) = await ProjetAsync();
        var vue = new { dalles = new[] { Vue(Dalle(await Dir.GetOk(Comparaison(pid)), chere)) } };
        foreach (var role in Roles.All.Select(r => r.Code).Except(Policies.RolesValidationDepassement))
            await Session.Verifier(await (await CompteAsync(role)).S.PostAsync(Valider(pid), vue), HttpStatusCode.Forbidden, role);
        var ing = await (await CompteAsync(Roles.Ingenieur)).S.GetOk(Comparaison(pid));
        Assert.Equal((false, true), (Vrai(ing, "peutValider"), Vrai(Dalle(ing, chere), "aValider")));
        // Chacune des trois fonctions donne le sien, à chaque nouveau montant.
        var ratio = 6m;
        foreach (var role in Policies.RolesValidationDepassement)
        {
            await ChiffrerAsync(pid, ++ratio, chere);
            var s = role == Roles.Directeur ? Dir : (await CompteAsync(role)).S;
            var c = await s.PostOk(Valider(pid), new { dalles = new[] { Vue(Dalle(await s.GetOk(Comparaison(pid)), chere)) } });
            Assert.False(Vrai(Dalle(c, chere), "aValider"), role);
        }
        // Rien ne s'efface : trois accords gardés, le plus récent d'abord.
        var accords = Dalle(await Dir.GetOk(Comparaison(pid)), chere)["accords"]!.AsArray();
        Assert.Equal(3, accords.Count);
        Assert.True(accords[0]!.Nombre("montantPreExecution") > accords[2]!.Nombre("montantPreExecution"));
    }

    [FactIntegration]
    public async Task L_accord_porte_sur_les_montants_vus_et_tombe_quand_ils_changent()
    {
        var (pid, chere, egale) = await ProjetAsync();
        var (cp, _) = await CompteAsync(Roles.ChefProjet);
        var vue = Vue(Dalle(await cp.GetOk(Comparaison(pid)), chere));
        await ChiffrerAsync(pid, 7, chere);
        var r = await cp.PostAsync(Valider(pid), new { dalles = new[] { vue } });
        await Session.Verifier(r, HttpStatusCode.Conflict, "montants périmés");
        Assert.Contains("ont changé", await Session.Message(r));
        await Session.Verifier(await cp.PostAsync(Valider(pid), new { dalles = Array.Empty<object>() }), HttpStatusCode.Conflict, "aucune dalle");

        // Toutes ou aucune : la dalle sans dépassement fait refuser l'ensemble.
        var c = await cp.GetOk(Comparaison(pid));
        r = await cp.PostAsync(Valider(pid), new { dalles = new[] { Vue(Dalle(c, chere)), Vue(Dalle(c, egale)) } });
        await Session.Verifier(r, HttpStatusCode.Conflict, "dalle sans dépassement");
        Assert.True(Vrai(Dalle(await cp.GetOk(Comparaison(pid)), chere), "aValider"));

        await cp.PostOk(Valider(pid), new { dalles = new[] { Vue(Dalle(c, chere)) } });
        // Deux fois de suite aux mêmes montants : un seul accord.
        await cp.PostOk(Valider(pid), new { dalles = new[] { Vue(Dalle(c, chere)) } });
        Assert.Equal(1, await Bd.EntierAsync("SELECT count(*) FROM devis.accords_depassement WHERE \"DalleId\" = @id", chere));
        await ChiffrerAsync(pid, 8, chere);
        await Retenue(await Dir.PostAsync($"/api/execution/{chere}/dossiers", new { }), "montant changé depuis l'accord");

        // Deux dalles d'un geste.
        await ChiffrerAsync(pid, 8, chere, egale);
        c = await cp.GetOk(Comparaison(pid));
        Assert.Equal(2, c["depassementsAValider"]!.GetValue<int>());
        c = await cp.PostOk(Valider(pid), new { dalles = new[] { Vue(Dalle(c, chere)), Vue(Dalle(c, egale)) } });
        Assert.Equal(0, c["depassementsAValider"]!.GetValue<int>());

        // Sans devis validé, plus rien à comparer : rien n'est retenu.
        await ChiffrerAsync(pid, 9, chere);
        await Dir.PostOk($"/api/devis/{c["devis"]!.Id()}/annuler", new { motif = "Essai" });
        await Dir.PostOk($"/api/execution/{chere}/dossiers", new { });
    }

    [FactIntegration]
    public async Task Une_dalle_deja_engagee_continue_et_son_depassement_reste_a_valider()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var (dossier, etape) = (await Prep.DalleAsync(pid), await Prep.DalleAsync(pid));
        await Prep.DevisValideAsync(pid);
        await Dir.PostOk(Pre(pid));
        await Dir.PostOk($"/api/execution/{dossier}/dossiers", new { });
        await Dir.PostOk($"/api/projets/{pid}/dalles/{etape}/etapes/1/forcer", new { motif = "Plans déjà faits" });
        await ChiffrerAsync(pid, 6, dossier, etape);

        Assert.Equal(2, (await Dir.GetOk(Comparaison(pid)))["depassementsAValider"]!.GetValue<int>());
        Assert.All((await Dir.GetOk($"/api/projets/{pid}/execution"))["dalles"]!.AsArray(), d => Assert.Null(d!["retenue"]));
        await Bd.FichierAsync("dalle", dossier);
        await Dir.PostOk($"/api/projets/{pid}/dalles/{dossier}/fichiers/valider");
        await Dir.PostOk($"/api/projets/{pid}/dalles/{dossier}/etapes/1/forcer", new { motif = "Suite" });
        await Dir.PostOk($"/api/execution/{etape}/dossiers", new { });
        // Aucun accord n'est inventé pour ce qui était engagé.
        Assert.Equal(0, await Bd.EntierAsync("SELECT count(*) FROM devis.accords_depassement WHERE \"ProjetId\" = @id", pid));
    }

    [FactIntegration]
    public async Task Le_dessinateur_voit_la_raison_mais_aucun_montant()
    {
        var (pid, chere, egale) = await ProjetAsync();
        var (des, desId) = await CompteAsync(Roles.Dessinateur);
        await Dir.PostOk($"/api/execution/{chere}/dessinateurs", new { userId = desId });
        var c = Dalle(await Dir.GetOk(Comparaison(pid)), chere);
        var montants = new[] { c["devis"]!, c["preExecution"]! }.SelectMany(m => new[] { m.Nombre("montantHT"), m.Nombre("prixM2") }).Append(-c["ecart"]!.Nombre("montantHT"))
            .Select(m => m.ToString("0.##", CultureInfo.InvariantCulture)).ToList();

        var chemins = new[] { $"/api/projets/{pid}/execution", $"/api/execution/{chere}", $"/api/execution?q=", $"/api/projets/{pid}/dalles/{chere}/versions", $"/api/projets/{pid}/dalles/{chere}/etapes", $"/api/projets/{pid}/fichiers-dalles", "/api/notifications/ecarts" };
        foreach (var chemin in chemins)
        {
            var texte = (await des.GetOk(chemin)).ToJsonString();
            Assert.DoesNotContain("montant", texte, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(" DH", texte);
            // Bornes de nombre : les identifiants contiennent des chiffres.
            foreach (var m in montants) Assert.DoesNotMatch($@"[:\s]{m.Replace(".", "\\.")}(\.0+)?[,}}\s]", texte);
        }
        await Session.Verifier(await des.GetAsync(Comparaison(pid)), HttpStatusCode.Forbidden, "comparaison");
        Assert.Empty((await des.GetOk("/api/notifications/ecarts"))["items"]!.AsArray());

        var projet = await des.GetOk($"/api/projets/{pid}/execution");
        Assert.StartsWith(Raison, Dalle(projet, chere).Texte("retenue"));
        Assert.Null(Dalle(projet, egale)["retenue"]);
        var fiche = (await des.GetOk($"/api/execution/{chere}"))["execution"]!;
        Assert.StartsWith(Raison, fiche.Texte("retenue"));
        Assert.False(Vrai(fiche, "peutOuvrir"));
        var versions = await des.GetOk($"/api/projets/{pid}/dalles/{chere}/versions");
        Assert.False(Vrai(versions, "peutCreer"));
        var etape = (await Dir.GetOk($"/api/projets/{pid}/dalles/{chere}/etapes"))["etapes"]![0]!;
        Assert.Equal((false, false), (Vrai(etape, "peutRealiser"), Vrai(etape, "peutForcer")));
        var fichiers = Dalle(await Dir.GetOk($"/api/projets/{pid}/fichiers-dalles"), chere);
        Assert.False(Vrai(fichiers, "peutValider"));
        Assert.StartsWith(Raison, fichiers.Texte("retenue"));
    }

    [FactIntegration]
    public async Task Avis_a_qui_valide_puis_aux_ingenieurs_du_projet_sans_montant()
    {
        var (pid, chere, _) = await ProjetAsync();
        var (ra, _) = await CompteAsync(Roles.ResponsableAdministratif);
        var (cp, _) = await CompteAsync(Roles.ChefProjet);
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (autre, _) = await CompteAsync(Roles.Ingenieur);
        var (chef, _) = await CompteAsync(Roles.IngenieurChef);
        await Dir.PutOk($"/api/etudes/projets/{pid}/ingenieur", new { userId = ingId });
        async Task<List<JsonNode>> Avis(Session s) => (await s.GetOk("/api/notifications/ecarts"))["items"]!.AsArray().Where(a => a!["projetId"]!.GetValue<Guid>() == pid).Select(a => a!).ToList();

        foreach (var s in new[] { ra, cp, Dir })
        {
            // Un avis par dalle, aucun pour le total du projet.
            var a = Assert.Single(await Avis(s));
            Assert.Equal(($"/projets/{pid}#preexecution", chere), (a.Texte("lien"), a["dalleId"]!.GetValue<Guid>()));
            Assert.DoesNotMatch(@"\d", a.Texte("texte"));
            Assert.StartsWith("1er étage", a.Texte("titre"));
        }
        foreach (var s in new[] { ing, chef, autre }) Assert.Empty(await Avis(s));

        // Le motif seul ne l'éteint pas ; l'accord, si.
        await ing.PostOk($"{Comparaison(pid)}/motifs", new { dalleId = chere, nature = "prix", motif = "Plans modifiés" });
        Assert.Single(await Avis(ra));
        await ra.PostOk(Valider(pid), new { dalles = new[] { Vue(Dalle(await ra.GetOk(Comparaison(pid)), chere)) } });
        foreach (var s in new[] { ra, cp, Dir, autre }) Assert.Empty(await Avis(s));
        foreach (var s in new[] { ing, chef })
        {
            var a = Assert.Single(await Avis(s));
            Assert.Contains("validé", a.Texte("texte"));
            Assert.DoesNotMatch(@"\d", a.Texte("texte"));
        }
        // Un nouveau montant : l'accord ne vaut plus, l'avis revient à qui valide.
        await ChiffrerAsync(pid, 8, chere);
        Assert.Single(await Avis(cp));
        Assert.Empty(await Avis(ing));
    }

    [FactIntegration]
    public async Task Ratio_passif_et_ancrages_s_affichent_sans_etre_a_motiver_ni_a_valider()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        await Prep.DevisValideAsync(pid);
        // Ratio passif et ancrages portés au devis validé, hors API.
        await Bd.SqlAsync("UPDATE devis.lignes SET \"RatioPassif\" = 5, \"Systemes\" = '[{\"Torons\":4,\"Ancrages\":10,\"Gaine\":0},{\"Torons\":7,\"Ancrages\":2,\"Gaine\":0}]' WHERE \"DalleId\" = @id", dalle);
        await Dir.PostOk(Pre(pid));
        await Dir.PutOk(Pre(pid), new { lignes = new[] { new { id = dalle, surface = 0m, ratioActif = 0m, ratioPassif = 6.5m, systemes = new[] { new { torons = 4, ancrages = 14m, gaine = 0m }, new { torons = 7, ancrages = 2m, gaine = 0m } } } } });
        var c = await Dir.GetOk(Comparaison(pid));
        foreach (var x in new[] { Dalle(c, dalle), c["total"]! })
        {
            Assert.Equal((-1.5m, -4m), (x["ecart"]!.Nombre("ratioPassif"), x["ecart"]!.Nombre("ancrages")));
            var type = Assert.Single(x["ancrages"]!.AsArray())!;
            Assert.Equal((4, 10m, 14m), (type["torons"]!.GetValue<int>(), type.Nombre("devis"), type.Nombre("preExecution")));
            Assert.DoesNotContain(x["ecarts"]!.AsArray(), e => e!.Texte("nature") is "ratio_passif" or "ancrages");
        }
        // Ratio passif effacé en pré-exécution : non renseigné, pas un écart.
        await Dir.PutOk(Pre(pid), new { lignes = new[] { new { id = dalle, surface = 0m, ratioActif = 0m, ratioPassif = 0m, systemes = Array.Empty<object>() } } });
        Assert.Equal(0m, Dalle(await Dir.GetOk(Comparaison(pid)), dalle)["ecart"]!.Nombre("ratioPassif"));
    }

    private sealed class EnPanne : IDepassementsDevis
    {
        public Task<IReadOnlySet<Guid>> AValiderAsync(Guid projetId, CancellationToken ct = default) => throw new InvalidOperationException("lecture impossible");
    }

    [FactIntegration]
    public async Task Une_erreur_de_lecture_ne_laisse_pas_passer()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        await Bd.FichierAsync("dalle", dalle);
        await using var api = Bd.Api.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IDepassementsDevis, EnPanne>()));
        using var client = api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, AllowAutoRedirect = false });
        (await client.PostAsJsonAsync("/api/auth/login", new { login = "directeur", password = BaseDeTest.MotDePasse })).EnsureSuccessStatusCode();
        foreach (var chemin in new[] { $"/api/execution/{dalle}/dossiers", $"/api/projets/{pid}/dalles/{dalle}/versions", $"/api/projets/{pid}/dalles/{dalle}/fichiers/valider" })
            Assert.Equal(HttpStatusCode.InternalServerError, (await client.PostAsJsonAsync(chemin, new { })).StatusCode);
        Assert.Equal(0, await Bd.EntierAsync("SELECT count(*) FROM projets.versions_plans WHERE \"DalleId\" = @id", dalle));
        Assert.Equal(0, await Bd.EntierAsync("SELECT count(*) FROM projets.dalles WHERE \"Id\" = @id AND \"FichiersValidesLe\" IS NOT NULL", dalle));
    }
}
