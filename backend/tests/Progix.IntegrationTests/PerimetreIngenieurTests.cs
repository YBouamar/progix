using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Infrastructure;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Périmètre de l'ingénieur (2026-12-31) : il liste ses projets, consulte tout, ne modifie que les siens.</summary>
public class PerimetreIngenieurTests(BaseDeTest bd) : TestIntegration(bd)
{
    private async Task<(Session S, Guid Id)> CompteAsync(string role)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
        return (s, (await s.GetOk("/api/auth/me")).Id());
    }

    // ---------- Inventaire : rien ne doit échapper au contrôle ----------

    [FactIntegration]
    public void Toute_route_d_ecriture_est_controlee_ou_declaree_libre()
    {
        var routes = Bd.Api.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().ToList();
        var ecritures = routes.SelectMany(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [])
            .Where(m => m is not ("GET" or "HEAD" or "OPTIONS")).Select(m => RoutesEcriture.Cle(m, e.RoutePattern.RawText!))).ToHashSet();
        var inscrites = RoutesEcriture.Controlees.Keys.Concat(RoutesEcriture.Libres.Keys).ToHashSet();
        var oubliees = ecritures.Except(inscrites).Order().ToList();
        Assert.True(oubliees.Count == 0, "Routes d'écriture à inscrire dans RoutesEcriture (contrôlée, ou libre avec sa raison) :\n" + string.Join('\n', oubliees));
        var disparues = inscrites.Except(ecritures).Order().ToList();
        Assert.True(disparues.Count == 0, "Routes inscrites qui n'existent plus :\n" + string.Join('\n', disparues));
        // Une route sans méthode déclarée (Map) échapperait à l'inventaire.
        Assert.DoesNotContain(routes, e => e.RoutePattern.RawText!.StartsWith("/api/") && e.Metadata.GetMetadata<IHttpMethodMetadata>() is null);
    }

    [FactIntegration]
    public void Tout_contexte_de_fichiers_remonte_a_un_projet_ou_est_declare_libre()
    {
        using var portee = Bd.Api.Services.CreateScope();
        var connus = portee.ServiceProvider.GetServices<ILienProjet>().SelectMany(l => l.Genres).ToHashSet();
        // Les fichiers du projet ont le projet pour cible ; la demande de planning et la messagerie suivent leurs propres règles.
        string[] libres = [PerimetreIngenieur.Projet, DemandePlanning.Contexte, ContextesReserves.Messagerie];
        Assert.Empty(portee.ServiceProvider.GetServices<IContexteFichiers>().Select(c => c.Contexte).Where(c => !connus.Contains(c) && !libres.Contains(c)));
    }

    // ---------- Créer un projet ----------

    [FactIntegration]
    public async Task Un_ingenieur_qui_cree_un_projet_en_devient_l_ingenieur_d_etude()
    {
        var client = await Prep.ClientAsync();
        async Task<List<(string Fonction, Guid Id)>> CreerAsync(Session s)
        {
            var pid = (await s.PostOk("/api/projets", new { libelle = $"Projet {Preparation.Lettres()}", clientId = client, entite = "APT", typeConstruction = "immeuble" })).Id();
            using var portee = Bd.Api.Services.CreateScope();
            return portee.ServiceProvider.GetRequiredService<ProjetsDbContext>().Affectations.Where(a => a.ProjetId == pid && a.Fin == null).Select(a => new { a.Fonction, a.UserId }).ToList()
                .Select(a => (a.Fonction, a.UserId)).ToList();
        }
        var (ing, id) = await CompteAsync(Roles.Ingenieur);
        Assert.Equal([(Fonctions.IngenieurEtude, id)], await CreerAsync(ing));
        // L'ingénieur en chef et la direction créent pour les autres : ils affectent eux-mêmes.
        Assert.Empty(await CreerAsync((await CompteAsync(Roles.IngenieurChef)).S));
        Assert.Empty(await CreerAsync(Dir));
    }

    // ---------- Chaque route contrôlée ----------

    /// <summary>Projet avec une pièce de chaque genre, et un fichier sur chaque contexte.</summary>
    private sealed record Jeu(Guid Projet, Dictionary<string, Guid> Pieces, Dictionary<string, Guid> Cibles, Dictionary<string, Guid> Fichiers);

    private async Task<Jeu> JeuAsync()
    {
        var client = await Prep.ClientAsync();
        var p = (await Prep.ProjetAsync(client, "APT")).Id();
        var dalle = await Prep.DalleAsync(p);
        var devis = (await Dir.PostOk("/api/devis", new { projetId = p })).Id();
        await Bd.CommandeUsineAsync(dalle, 1, 100);
        var commande = Guid.Empty;
        var n = Preparation.Lettres(8);
        using var portee = Bd.Api.Services.CreateScope();
        var projets = portee.ServiceProvider.GetRequiredService<ProjetsDbContext>();
        commande = projets.CommandesUsine.Where(c => c.DalleId == dalle).Select(c => c.Id).Single();
        var version = new VersionPlan { DalleId = dalle, Lettre = 'A' };
        var rapport = new RapportEcrasement { DalleId = dalle, Numero = 1 };
        var envoi = new EnvoiBct { DalleId = dalle, Numero = 1, Lettre = 'A', EnvoyeLe = Preparation.Aujourdhui };
        projets.AddRange(version, rapport, envoi);
        await projets.SaveChangesAsync();
        var fact = portee.ServiceProvider.GetRequiredService<FacturationDbContext>();
        var contrat = new Contrat { ProjetId = p, Numero = n, Entite = "APT", DevisId = devis };
        var courrier = new Courrier { ProjetId = p, Numero = n, Entite = "APT", Type = "bordereau" };
        var facture = new Facture { ProjetId = p, Numero = n, Entite = "APT", ClientId = client };
        var avoir = new Avoir { ProjetId = p, Numero = n, Entite = "APT", FactureId = facture.Id };
        var encaissement = new Encaissement { ProjetId = p, Entite = "APT", ClientId = client };
        var livraison = new BonLivraison { ProjetId = p, Numero = n, Entite = "APT" };
        var depense = new Depense { ProjetId = p, Entite = "APT" };
        fact.AddRange(contrat, courrier, facture, avoir, encaissement, livraison, depense);
        await fact.SaveChangesAsync();

        var pieces = new Dictionary<string, Guid>
        {
            ["projet"] = p, ["dalle"] = dalle, ["devis"] = devis, ["commande_usine"] = commande, ["plan_execution"] = version.Id, ["envoi_bct"] = envoi.Id,
            ["contrat"] = contrat.Id, ["courrier"] = courrier.Id, ["facture"] = facture.Id, ["avoir"] = avoir.Id, ["encaissement"] = encaissement.Id,
            ["livraison"] = livraison.Id, ["depense"] = depense.Id,
        };
        // Cible de chaque contexte de fichiers.
        var cibles = new Dictionary<string, Guid>
        {
            ["projet"] = p, ["pre_execution"] = p, ["dalle"] = dalle, ["photo_etape"] = dalle, [AdaptDalle.Contexte] = dalle, [ForcageEtape.ContexteRapport] = dalle,
            [VersionPlan.Contexte] = version.Id, ["rapport_ecrasement"] = rapport.Id, [EnvoiBct.ContexteRapport] = envoi.Id,
            [IDevisDocuments.ContexteDocuments] = devis, [IDevisDocuments.ContexteTravail] = devis, [IDevisDocuments.ContexteSigne] = devis,
            ["contrat_signe"] = contrat.Id, ["justificatif_paiement"] = encaissement.Id,
        };
        var fichiers = new Dictionary<string, Guid>();
        foreach (var (contexte, cible) in cibles) fichiers[contexte] = await Bd.FichierAsync(contexte, cible);
        pieces["fichier"] = fichiers["dalle"];
        return new(p, pieces, cibles, fichiers);
    }

    /// <summary>Appel d'une route contrôlée sur les pièces d'un projet ; la route du dépôt de fichiers est appelée pour chaque contexte.</summary>
    private static IEnumerable<(string Methode, string Chemin, object Corps)> Appels(string cle, Cible[] cibles, Jeu jeu)
    {
        var (methode, modele) = (cle.Split(' ')[0], cle.Split(' ')[1]);
        string Chemin(IReadOnlyDictionary<string, Guid> pieces) => Regex.Replace(modele, @"\{(\w+)\}", m =>
        {
            var c = cibles.FirstOrDefault(x => !x.Corps && x.Nom == m.Groups[1].Value);
            return c is null ? m.Groups[1].Value switch { "n" or "numero" => "1", "role" => "bet", "type" => "coulage", _ => Guid.NewGuid().ToString() } : pieces[c.Genre!].ToString();
        });
        if (cle == "POST /api/fichiers/envois")
        {
            foreach (var (contexte, cible) in jeu.Cibles) yield return (methode, modele, new { contexte, cibleId = cible, nom = "a.pdf", taille = 10 });
        }
        else if (cle is "DELETE /api/fichiers/{id}" or "POST /api/fichiers/envois/{id}/terminer" or "PUT /api/fichiers/envois/{id}/morceaux/{numero}")
        {
            foreach (var fichier in jeu.Fichiers.Values) yield return (methode, Chemin(new Dictionary<string, Guid> { ["fichier"] = fichier }), new { });
        }
        else yield return (methode, Chemin(jeu.Pieces), cibles.Any(c => c.Corps) ? new { projetId = jeu.Projet } : new { });
    }

    private static Task<HttpResponseMessage> EnvoyerAsync(Session s, string methode, string chemin, object corps)
    {
        // Les imports et les PTTotal attendent un formulaire : sans lui la requête s'arrête avant d'atteindre la route.
        if (chemin.EndsWith("/import") || chemin.EndsWith("/pttotal"))
            return s.Client.PostAsync(chemin, new MultipartFormDataContent { { new ByteArrayContent([1]), "fichier", "a.xlsx" } });
        return methode switch { "POST" => s.PostAsync(chemin, corps), "PUT" => s.PutAsync(chemin, corps), _ => s.DeleteAsync(chemin) };
    }

    private static async Task<bool> RefuseAsync(HttpResponseMessage r) =>
        r.StatusCode == HttpStatusCode.Forbidden && (await r.Content.ReadAsStringAsync()).Length > 0 && await Session.Message(r) == PerimetreIngenieur.Refus;

    [FactIntegration]
    public async Task Chaque_route_controlee_est_refusee_sur_le_projet_d_un_autre_et_passe_sur_le_sien()
    {
        var (moi, monId) = await CompteAsync(Roles.Ingenieur);
        var (_, autreId) = await CompteAsync(Roles.Ingenieur);
        var autre = await JeuAsync();
        var mien = await JeuAsync();
        await Dir.PutOk($"/api/etudes/projets/{autre.Projet}/ingenieur", new { userId = autreId });
        await Dir.PostOk($"/api/projets/{mien.Projet}/equipe", new { fonction = "ingenieur", userId = monId });
        // Les retraits en dernier : une pièce disparue ne prouverait plus rien.
        var routes = RoutesEcriture.Controlees.OrderBy(r => r.Key.StartsWith("DELETE") ? 1 : 0).ToList();

        var ouvertes = new List<string>();
        foreach (var (cle, cibles) in routes)
            foreach (var (methode, chemin, corps) in Appels(cle, cibles, autre))
                if (await EnvoyerAsync(moi, methode, chemin, corps) is var r && !await RefuseAsync(r)) ouvertes.Add($"{methode} {chemin} : {(int)r.StatusCode}");
        Assert.True(ouvertes.Count == 0, "Non refusées sur le projet d'un autre :\n" + string.Join('\n', ouvertes));

        var fermees = new List<string>();
        foreach (var (cle, cibles) in routes)
            foreach (var (methode, chemin, corps) in Appels(cle, cibles, mien))
                if (await RefuseAsync(await EnvoyerAsync(moi, methode, chemin, corps))) fermees.Add($"{methode} {chemin}");
        Assert.True(fermees.Count == 0, "Refusées sur son propre projet :\n" + string.Join('\n', fermees));
    }

    [FactIntegration]
    public async Task Son_identifiant_de_projet_ne_couvre_pas_la_piece_d_un_autre()
    {
        var (moi, monId) = await CompteAsync(Roles.Ingenieur);
        var autre = await JeuAsync();
        var mien = await JeuAsync();
        await Dir.PostOk($"/api/projets/{mien.Projet}/equipe", new { fonction = "ingenieur", userId = monId });

        Assert.True(await RefuseAsync(await moi.PutAsync($"/api/projets/{mien.Projet}/dalles/{autre.Pieces["dalle"]}/tension", new { })));
        Assert.True(await RefuseAsync(await moi.PostAsync($"/api/projets/{mien.Projet}/envois-bct/{autre.Pieces["envoi_bct"]}/annuler")));
        Assert.True(await RefuseAsync(await moi.PostAsync($"/api/projets/{mien.Projet}/bordereau-bct/{autre.Pieces["courrier"]}/signer")));
        // Propriété du corps répétée sous une autre casse : chaque valeur est vérifiée.
        foreach (var json in new[] { $$"""{"projetId":"{{mien.Projet}}","ProjetId":"{{autre.Projet}}"}""", $$"""{"PROJETID":"{{autre.Projet}}"}""" })
            Assert.True(await RefuseAsync(await moi.Client.PostAsync("/api/devis", new StringContent(json, Encoding.UTF8, "application/json"))));
        // Le corps reste lisible par la route après le contrôle.
        var sien = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        await Dir.PostOk($"/api/projets/{sien}/equipe", new { fonction = "ingenieur", userId = monId });
        await Prep.DalleAsync(sien);
        await moi.PostOk("/api/devis", new { projetId = sien });
    }

    // ---------- Exceptions et autres fonctions ----------

    [FactIntegration]
    public async Task La_messagerie_reste_ouverte_et_les_autres_fonctions_gardent_leurs_droits()
    {
        var (moi, _) = await CompteAsync(Roles.Ingenieur);
        var (_, autreId) = await CompteAsync(Roles.Ingenieur);
        var (chef, _) = await CompteAsync(Roles.IngenieurChef);
        var p = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        await Dir.PutOk($"/api/etudes/projets/{p}/ingenieur", new { userId = autreId });

        await moi.PostOk($"/api/projets/{p}/remarques", new { texte = "Question" });
        await moi.PostOk($"/api/messagerie/{p}/lu");
        await chef.PostOk($"/api/projets/{p}/dalles", new { bloc = "A", immeuble = (string?)null, niveau = 1, detail = (string?)null, surface = 100 });
    }

    [FactIntegration]
    public async Task La_fiche_se_consulte_et_dit_si_elle_se_modifie()
    {
        var (moi, _) = await CompteAsync(Roles.Ingenieur);
        var (autre, autreId) = await CompteAsync(Roles.Ingenieur);
        var jeu = await JeuAsync();
        await Dir.PutOk($"/api/etudes/projets/{jeu.Projet}/ingenieur", new { userId = autreId });

        Assert.False((await moi.GetOk($"/api/projets/{jeu.Projet}"))["peutModifier"]!.GetValue<bool>());
        Assert.True((await autre.GetOk($"/api/projets/{jeu.Projet}"))["peutModifier"]!.GetValue<bool>());
        Assert.True((await Dir.GetOk($"/api/projets/{jeu.Projet}"))["peutModifier"]!.GetValue<bool>());

        var fichiers = $"/api/fichiers?contexte=dalle&cibleId={jeu.Pieces["dalle"]}";
        Assert.False((await moi.GetOk(fichiers))["peutDeposer"]!.GetValue<bool>());
        Assert.True((await autre.GetOk(fichiers))["peutDeposer"]!.GetValue<bool>());

        var devis = await moi.GetOk($"/api/devis/{jeu.Pieces["devis"]}");
        Assert.True(devis["autreIngenieur"]!.GetValue<bool>());
        Assert.All(devis["actions"]!.AsObject().Where(a => a.Key != "trame"), a => Assert.False(a.Value!.GetValueKind() == System.Text.Json.JsonValueKind.True, a.Key));
    }

    // ---------- Liste ----------

    [FactIntegration]
    public async Task La_liste_suit_le_perimetre_de_chacun()
    {
        var client = await Prep.ClientAsync();
        var (moi, monId) = await CompteAsync(Roles.Ingenieur);
        var (_, autreId) = await CompteAsync(Roles.Ingenieur);
        var noms = new Dictionary<string, Guid>();
        async Task<Guid> Projet(string nom) => noms[nom] = (await Prep.ProjetAsync(client, "APT")).Id();
        await Dir.PutOk($"/api/etudes/projets/{await Projet("étude")}/ingenieur", new { userId = monId });
        await Dir.PostOk($"/api/projets/{await Projet("exécution")}/equipe", new { fonction = "ingenieur", userId = monId });
        await Bd.SqlAsync("UPDATE projets.projets SET \"CommercialId\" = '" + monId + "' WHERE \"Id\" = @id", await Projet("commercial"));
        noms["créé par moi"] = (await moi.PostOk("/api/projets", new
        {
            libelle = $"Projet {Preparation.Lettres()}", clientId = client, entite = "APT", typeConstruction = "immeuble", description = (string?)null,
            adresse = "Lot 12", ville = "Casablanca", dateCreation = Preparation.Aujourdhui, commercialId = (Guid?)null,
        })).Id();
        await Dir.PutOk($"/api/etudes/projets/{await Projet("autre ingénieur")}/ingenieur", new { userId = autreId });
        await Projet("sans ingénieur");

        async Task<(string[] Noms, JsonNode Vue)> Liste(Session s)
        {
            var r = await s.GetOk("/api/projets?liste=true&pageSize=500");
            var ids = r["items"]!.AsArray().Select(p => p!.Id()).ToHashSet();
            return ([.. noms.Where(n => ids.Contains(n.Value)).Select(n => n.Key).Order()], r);
        }
        var (miens, vue) = await Liste(moi);
        Assert.Equal(new[] { "commercial", "créé par moi", "exécution", "étude" }.Order(), miens);
        Assert.True(vue["limiteAMesProjets"]!.GetValue<bool>());
        Assert.Equal(4, vue["total"]!.GetValue<int>());
        Assert.Equal(4, vue["compteurs"]!.AsArray().Sum(c => c!["nb"]!.GetValue<int>()));
        Assert.True((await moi.GetOk($"/api/projets/{noms["créé par moi"]}"))["peutModifier"]!.GetValue<bool>());
        // Hors de la liste (recherche), tout projet se retrouve.
        Assert.Equal(noms["autre ingénieur"], (await moi.GetOk($"/api/projets/{noms["autre ingénieur"]}")).Id());

        foreach (var role in PerimetreProjets.RolesVoientTout)
            Assert.Equal(noms.Keys.Order(), (await Liste((await CompteAsync(role)).S)).Noms);
        // Les autres fonctions ne voient pas un projet sans ingénieur ; créé par un ingénieur, un projet en a un.
        var (logistique, _) = await CompteAsync(Roles.ResponsableLogistique);
        Assert.Equal(new[] { "autre ingénieur", "créé par moi", "exécution", "étude" }.Order(), (await Liste(logistique)).Noms);
    }

    [FactIntegration]
    public async Task Le_createur_d_un_ancien_projet_est_retrouve_par_son_nom()
    {
        var (moi, monId) = await CompteAsync(Roles.Ingenieur);
        var p = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var nom = (await moi.GetOk("/api/auth/me")).Texte("fullName");
        await Bd.SqlAsync("UPDATE projets.projets SET \"CreeParId\" = NULL, \"CreePar\" = '" + nom.Replace("'", "''") + "' WHERE \"Id\" = @id", p);
        using var portee = Bd.Api.Services.CreateScope();
        await RepriseCreateurs.ExecuterAsync(portee.ServiceProvider.GetRequiredService<ProjetsDbContext>(), portee.ServiceProvider.GetRequiredService<IUtilisateursLookup>(), default);
        Assert.Equal(1, await Bd.EntierAsync($"SELECT count(*) FROM projets.projets WHERE \"Id\" = @id AND \"CreeParId\" = '{monId}'", p));
    }
}
