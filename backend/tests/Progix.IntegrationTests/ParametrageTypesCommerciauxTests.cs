using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Paramétrage (retours de Jihane, 2026-12-17) : types de construction et commerciaux. Création, modification, suppression ;
/// un élément utilisé (projet, demande de devis, affaire...) ne se supprime pas : le refus invite à le désactiver, et un type désactivé n'est plus proposé.
/// </summary>
public class ParametrageTypesCommerciauxTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Types = "/api/parametres/types-construction";

    private async Task<JsonNode> ListeTypesAsync() => await Dir.GetOk(Types);

    /// <summary>Ajoute un type en gardant ceux qui existent (la liste est enregistrée d'un bloc).</summary>
    private async Task<(string Code, string Libelle)> AjouterTypeAsync(decimal? forfait = null)
    {
        var libelle = $"Essai {Preparation.Lettres(8)}";
        var vue = await ListeTypesAsync();
        var existants = vue["types"]!.AsArray().Select(t => new { code = (string?)t!["code"], libelle = t["libelle"]!.GetValue<string>(), actif = t["actif"]!.GetValue<bool>(), forfait = (decimal?)t["forfait"] }).ToList();
        var envoyes = existants.Cast<object>().Append(new { code = (string?)null, libelle, actif = true, forfait }).ToList();
        var r = await Dir.PutOk(Types, new { types = envoyes });
        var cree = r["types"]!.AsArray().First(t => t!["libelle"]!.GetValue<string>() == libelle)!;
        return (cree["code"]!.GetValue<string>(), libelle);
    }

    private Task<HttpResponseMessage> SupprimerAsync(string chemin) => Dir.Client.DeleteAsync(chemin);

    [FactIntegration]
    public async Task Un_type_se_cree_se_modifie_et_se_supprime_tant_qu_il_n_est_pas_utilise()
    {
        var (code, libelle) = await AjouterTypeAsync(forfait: 1234.5m);
        var vue = await ListeTypesAsync();
        var t = vue["types"]!.AsArray().First(x => x!["code"]!.GetValue<string>() == code)!;
        Assert.Equal(1234.5m, t["forfait"]!.GetValue<decimal>());
        Assert.Equal(0, t["projets"]!.GetValue<int>());

        // Modification du libellé et du forfait.
        var modifies = vue["types"]!.AsArray().Select(x => new
        {
            code = x!["code"]!.GetValue<string>(), libelle = x["code"]!.GetValue<string>() == code ? libelle + " bis" : x["libelle"]!.GetValue<string>(),
            actif = x["actif"]!.GetValue<bool>(), forfait = x["code"]!.GetValue<string>() == code ? 999m : (decimal?)x["forfait"],
        }).ToList();
        var apres = await Dir.PutOk(Types, new { types = modifies });
        var m = apres["types"]!.AsArray().First(x => x!["code"]!.GetValue<string>() == code)!;
        Assert.Equal(libelle + " bis", m["libelle"]!.GetValue<string>());
        Assert.Equal(999m, m["forfait"]!.GetValue<decimal>());

        // Suppression : le type n'est pas utilisé.
        var r = await SupprimerAsync($"{Types}/{code}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.DoesNotContain((await ListeTypesAsync())["types"]!.AsArray(), x => x!["code"]!.GetValue<string>() == code);
    }

    [FactIntegration]
    public async Task Un_type_porte_par_un_projet_ne_se_supprime_pas_et_se_desactive()
    {
        var (code, libelle) = await AjouterTypeAsync();
        var projet = await Prep.ProjetAsync(await Prep.ClientAsync(), Entites.Bbr, type: code);

        var r = await SupprimerAsync($"{Types}/{code}");
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        var message = await Session.Message(r);
        Assert.Contains("1 projet(s)", message);
        Assert.Contains("Désactivez-le", message);

        // Même refus quand le type disparaît de la liste enregistrée d'un bloc.
        var sans = (await ListeTypesAsync())["types"]!.AsArray().Where(x => x!["code"]!.GetValue<string>() != code)
            .Select(x => new { code = x!["code"]!.GetValue<string>(), libelle = x["libelle"]!.GetValue<string>(), actif = x["actif"]!.GetValue<bool>(), forfait = (decimal?)x["forfait"] }).ToList();
        var bloc = await Dir.PutAsync(Types, new { types = sans });
        Assert.Equal(HttpStatusCode.Conflict, bloc.StatusCode);
        Assert.Contains("Désactivez-le", await Session.Message(bloc));

        // Désactivation : le type n'est plus proposé (demandes de devis) mais le projet garde son libellé.
        var desactive = (await ListeTypesAsync())["types"]!.AsArray()
            .Select(x => new { code = x!["code"]!.GetValue<string>(), libelle = x["libelle"]!.GetValue<string>(), actif = x["code"]!.GetValue<string>() == code ? false : x["actif"]!.GetValue<bool>(), forfait = (decimal?)x["forfait"] }).ToList();
        await Dir.PutOk(Types, new { types = desactive });
        var options = await Dir.GetOk("/api/commercial/demandes-devis/options");
        Assert.DoesNotContain(options["types"]!.AsArray(), x => x!["code"]!.GetValue<string>() == code);
        var fiche = await Dir.GetOk($"/api/projets/{projet.Id()}");
        Assert.Equal(libelle, fiche.Texte("typeLabel"));
    }

    [FactIntegration]
    public async Task Un_type_porte_par_une_demande_de_devis_ne_se_supprime_pas()
    {
        var (code, _) = await AjouterTypeAsync();
        var tc = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.TechnicoCommercial, Entites.Bbr));
        var fiche = (await tc.PostOk("/api/commercial/prospects", new { raisonSociale = $"Prospect {Preparation.Lettres()} SARL", source = "terrain", ville = "Rabat" })).Id();
        await tc.PostOk("/api/commercial/demandes-devis", new { ficheId = fiche, typeConstruction = code, surface = 300m, activites = new[] { "post_tension" } });

        var r = await SupprimerAsync($"{Types}/{code}");
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        var message = await Session.Message(r);
        Assert.Contains("demande(s) de devis", message);
        Assert.Contains("Désactivez-le", message);
    }

    [FactIntegration]
    public async Task Un_commercial_se_cree_se_renomme_et_se_supprime_tant_qu_il_ne_porte_rien()
    {
        var email = $"{Preparation.Lettres(8)}@progix.example";
        var liste = await Dir.PostOk("/api/commerciaux", new { prenom = "Essai", nom = Preparation.Lettres(6), email });
        var c = liste["commerciaux"]!.AsArray().First(x => x!["nom"]!.GetValue<string>().StartsWith("Essai "))!;
        var id = c.Id();
        Assert.Equal(0, c["usages"]!.GetValue<int>());

        var renomme = await Dir.PutOk($"/api/commerciaux/{id}", new { nom = "Essai Renommé", actif = true });
        Assert.Contains(renomme["commerciaux"]!.AsArray(), x => x!.Id() == id && x!["nom"]!.GetValue<string>() == "Essai Renommé");

        var r = await SupprimerAsync($"/api/commerciaux/{id}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.DoesNotContain((await Dir.GetOk("/api/commerciaux"))["commerciaux"]!.AsArray(), x => x!.Id() == id);
    }

    [FactIntegration]
    public async Task Un_commercial_qui_porte_un_projet_une_affaire_ou_une_demande_ne_se_supprime_pas()
    {
        var liste = await Dir.PostOk("/api/commerciaux", new { prenom = "Porteur", nom = Preparation.Lettres(6), email = $"{Preparation.Lettres(8)}@progix.example" });
        var id = liste["commerciaux"]!.AsArray().Last(x => x!["nom"]!.GetValue<string>().StartsWith("Porteur "))!.Id();

        // Un projet le porte.
        var client = await Prep.ClientAsync();
        await Dir.PostOk("/api/projets", new
        {
            libelle = $"Projet {Preparation.Lettres()}", clientId = client, entite = Entites.Bbr, typeConstruction = "immeuble", ville = "Casablanca",
            dateCreation = Preparation.Aujourdhui, commercialId = id,
        });
        var r = await SupprimerAsync($"/api/commerciaux/{id}");
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        var message = await Session.Message(r);
        Assert.Contains("1 projet(s)", message);
        Assert.Contains("Désactivez-le", message);

        // Il reste dans la liste, avec son décompte ; le retirer de la liste (désactiver) reste possible.
        var apres = await Dir.GetOk("/api/commerciaux");
        Assert.Contains(apres["commerciaux"]!.AsArray(), x => x!.Id() == id && x!["usages"]!.GetValue<int>() >= 1);
        var retire = await Dir.PutOk($"/api/commerciaux/{id}", new { nom = "Porteur Retiré", actif = false });
        Assert.Contains(retire["commerciaux"]!.AsArray(), x => x!.Id() == id && !x!["actif"]!.GetValue<bool>());
    }
}
