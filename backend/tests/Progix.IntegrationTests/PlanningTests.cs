using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Planning des demandes (décidé le 2026-12-23) : création, visibilité, affectation, transformation en projet, avis et envoi par le devis.</summary>
public class PlanningTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string P = "/api/planning";
    private static DateOnly Jour => Preparation.Aujourdhui;

    private async Task<(Session S, Guid Id)> CompteAsync(string role)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
        return (s, (await s.GetOk("/api/auth/me")).Id());
    }

    private static async Task<JsonNode> DemandeAsync(Session s, string? libelle = null) => await s.PostOk(P, new { libelle = libelle ?? $"Demande {Preparation.Lettres()}" });

    private async Task<JsonNode> AffecterAsync(Guid id, DateOnly? limite, params Guid[] ingenieurs) =>
        await Dir.PutOk($"{P}/{id}/affectation", new { ingenieurIds = ingenieurs, dateLimite = limite });

    private static List<string> Libelles(JsonNode liste, string cle = "items") => liste[cle]!.AsArray().Select(x => x!.Texte("libelle")).ToList();
    private static async Task Refuse(Task<HttpResponseMessage> r, HttpStatusCode code, string quoi) => await Session.Verifier(await r, code, quoi);

    [FactIntegration]
    public async Task Un_libelle_suffit_et_le_reste_se_complete_ensuite()
    {
        var (com, comId) = await CompteAsync(Roles.AgentCommercial);
        var d = await DemandeAsync(com, "  Villa Anfa  ");
        Assert.Equal(("Villa Anfa", "a_affecter", Jour.ToString("yyyy-MM-dd")), (d.Texte("libelle"), d.Texte("etat"), d.Texte("dateEntree")));
        Assert.Null(d["entite"]);
        Assert.Null(d["commercial"]);
        foreach (var vide in new[] { "", "   ", new string('x', 201) }) await Refuse(com.PostAsync(P, new { libelle = vide }), HttpStatusCode.BadRequest, "libellé refusé");
        await Refuse(com.PostAsync(P, new { libelle = "x", entite = "ZZZ" }), HttpStatusCode.BadRequest, "société inconnue");
        await Refuse(com.PostAsync(P, new { libelle = "x", commercialId = Guid.NewGuid() }), HttpStatusCode.BadRequest, "commercial inconnu");

        var url = $"{P}/{d.Id()}";
        var m = await com.PutOk(url, new { libelle = "Villa Anfa 2", description = "R+2", ville = "Casablanca", client = "M. Alami", commercialId = comId, entite = "BBR", dateEntree = Jour.AddDays(-3), remarque = "Urgent", version = 1 });
        Assert.Equal(("M. Alami", "BBR", 2), (m.Texte("client"), m.Texte("entite"), m["version"]!.GetValue<int>()));
        // Une saisie faite sur une version dépassée n'écrase pas la nouvelle.
        await Refuse(com.PutAsync(url, new { libelle = "Ancienne saisie", version = 1 }), HttpStatusCode.Conflict, "version dépassée");
        Assert.Equal("Villa Anfa 2", (await com.GetOk(url)).Texte("libelle"));
    }

    [FactIntegration]
    public async Task Chacun_voit_ses_demandes_et_les_autres_repondent_404_fichiers_compris()
    {
        var (com, _) = await CompteAsync(Roles.AgentCommercial);
        var (autreCom, autreComId) = await CompteAsync(Roles.AgentCommercial);
        var (cp, _) = await CompteAsync(Roles.ChefProjet);
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (autreIng, _) = await CompteAsync(Roles.Ingenieur);
        var libelle = $"Vis {Preparation.Lettres()}";
        var id = (await DemandeAsync(com, libelle)).Id();
        await AffecterAsync(id, Jour.AddDays(5), ingId);
        var fichier = await Bd.FichierAsync("demande_planning", id);

        foreach (var s in new[] { com, cp, Dir, ing })
        {
            Assert.Contains(libelle, Libelles(await s.GetOk($"{P}?q={libelle}")));
            await s.GetOk($"{P}/{id}");
            Assert.Single((await s.GetOk($"/api/fichiers?contexte=demande_planning&cibleId={id}"))["fichiers"]!.AsArray());
        }
        foreach (var s in new[] { autreCom, autreIng })
        {
            Assert.Empty(Libelles(await s.GetOk($"{P}?q={libelle}")));
            await Refuse(s.GetAsync($"{P}/{id}"), HttpStatusCode.NotFound, "demande d'autrui");
            await Refuse(s.PutAsync($"{P}/{id}", new { libelle = "x" }), HttpStatusCode.NotFound, "modification d'autrui");
            await Refuse(s.PostAsync($"{P}/{id}/commencer"), HttpStatusCode.NotFound, "geste d'autrui");
            await Refuse(s.GetAsync($"/api/fichiers?contexte=demande_planning&cibleId={id}"), HttpStatusCode.NotFound, "liste des fichiers");
            await Refuse(s.PostAsync("/api/fichiers/envois", new { contexte = "demande_planning", cibleId = id, nom = "a.pdf", taille = 10 }), HttpStatusCode.NotFound, "dépôt");
            await Refuse(s.GetAsync($"/api/fichiers/{fichier}/contenu"), HttpStatusCode.NotFound, "contenu");
            await Refuse(s.DeleteAsync($"/api/fichiers/{fichier}"), HttpStatusCode.NotFound, "suppression d'un fichier");
        }
        // Désigné comme commercial, il la voit ; l'ingénieur retiré ne la voit plus.
        await cp.PutOk($"{P}/{id}", new { libelle, commercialId = autreComId });
        await autreCom.GetOk($"{P}/{id}");
        await AffecterAsync(id, Jour.AddDays(5));
        await Refuse(ing.GetAsync($"{P}/{id}"), HttpStatusCode.NotFound, "ingénieur retiré");
        // Le module est fermé aux dessinateurs.
        var (des, _) = await CompteAsync(Roles.Dessinateur);
        await Refuse(des.GetAsync(P), HttpStatusCode.Forbidden, "module fermé");
        await Refuse(des.GetAsync($"/api/fichiers?contexte=demande_planning&cibleId={id}"), HttpStatusCode.NotFound, "fichiers sans le module");
    }

    [FactIntegration]
    public async Task Seuls_le_chef_de_projet_le_directeur_et_l_ingenieur_en_chef_affectent_des_ingenieurs_actifs()
    {
        var (cp, _) = await CompteAsync(Roles.ChefProjet);
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (_, chefId) = await CompteAsync(Roles.IngenieurChef);
        var (com, comId) = await CompteAsync(Roles.AgentCommercial);
        var id = (await DemandeAsync(com)).Id();
        var url = $"{P}/{id}/affectation";
        var deux = await cp.PutOk(url, new { ingenieurIds = new[] { chefId, ingId }, dateLimite = Jour.AddDays(4) });
        Assert.Equal("affectee", deux.Texte("etat"));
        Assert.Equal([chefId, ingId], deux["ingenieurs"]!.AsArray().Select(i => i!.Id()));
        foreach (var s in new[] { ing, com }) await Refuse(s.PutAsync(url, new { ingenieurIds = new[] { ingId } }), HttpStatusCode.Forbidden, "affectation réservée");
        await Refuse(cp.PutAsync(url, new { ingenieurIds = new[] { comId } }), HttpStatusCode.Conflict, "un commercial n'est pas un ingénieur");
        await Refuse(cp.PutAsync(url, new { ingenieurIds = new[] { ingId }, version = 1 }), HttpStatusCode.Conflict, "version dépassée");

        // Compte désactivé ensuite : il reste affecté et affiché, mais n'est plus proposé pour une autre demande.
        await Bd.SqlAsync("UPDATE identity.users SET \"IsActive\" = false WHERE \"Id\" = @id", ingId);
        Assert.Equal(2, (await cp.PutOk(url, new { ingenieurIds = new[] { chefId, ingId }, dateLimite = Jour.AddDays(6) }))["ingenieurs"]!.AsArray().Count);
        var autre = (await DemandeAsync(Dir)).Id();
        await Refuse(cp.PutAsync($"{P}/{autre}/affectation", new { ingenieurIds = new[] { ingId } }), HttpStatusCode.Conflict, "ingénieur inactif");
        var propose = (await cp.GetOk($"{P}/referentiel"))["ingenieurs"]!.AsArray().Single(i => i!.Id() == ingId)!;
        Assert.False(propose["actif"]!.GetValue<bool>());
        // Sans ingénieur, elle redevient à affecter.
        Assert.Equal("a_affecter", (await cp.PutOk(url, new { ingenieurIds = Array.Empty<Guid>() })).Texte("etat"));
    }

    [FactIntegration]
    public async Task L_ingenieur_en_chef_voit_tout_affecte_et_fixe_la_date_sans_annuler()
    {
        var (chef, _) = await CompteAsync(Roles.IngenieurChef);
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (com, _) = await CompteAsync(Roles.AgentCommercial);
        var libelle = $"Chef {Preparation.Lettres()}";
        var id = (await DemandeAsync(com, libelle)).Id();
        string U(string geste) => $"{P}/{id}/{geste}";
        // Il voit une demande qui ne le concerne pas encore, et y propose ses gestes.
        var ligne = (await chef.GetOk($"{P}?q={libelle}"))["items"]!.AsArray().Single()!;
        Assert.Equal((true, true), (ligne["modifier"]!.GetValue<bool>(), ligne["affecter"]!.GetValue<bool>()));
        await chef.PutOk(U("affectation"), new { ingenieurIds = new[] { ingId }, dateLimite = Jour.AddDays(-2) });
        var avis = (await chef.GetOk("/api/notifications/planning"))["items"]!.AsArray().Where(a => a!.Texte("lien") == $"/planning?demande={id}").ToList();
        Assert.Equal("retard", Assert.Single(avis)!.Texte("niveau"));
        Assert.Equal(Jour.AddDays(3).ToString("yyyy-MM-dd"), (await chef.PutOk(U("date-limite"), new { date = Jour.AddDays(3) })).Texte("dateLimite"));
        // Travailler la demande, l'annuler, la rétablir ou annuler son envoi ne lui reviennent pas.
        await Refuse(chef.PostAsync(U("commencer")), HttpStatusCode.Forbidden, "commencer sans être affecté");
        await ing.PostOk(U("commencer"));
        await ing.PostOk(U("envoyer"));
        await Refuse(chef.PostAsync(U("annuler-envoi")), HttpStatusCode.Forbidden, "annuler l'envoi");
        await Dir.PostOk(U("annuler-envoi"));
        await Refuse(chef.PostAsync(U("annuler"), new { motif = "x" }), HttpStatusCode.Forbidden, "annuler");
        await Dir.PostOk(U("annuler"), new { motif = "x" });
        await Refuse(chef.PostAsync(U("retablir")), HttpStatusCode.Forbidden, "rétablir");
    }

    [FactIntegration]
    public async Task La_date_se_change_sur_la_ligne_sans_toucher_aux_ingenieurs()
    {
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var id = (await DemandeAsync(Dir)).Id();
        await AffecterAsync(id, Jour, ingId);
        var url = $"{P}/{id}/date-limite";
        var d = await Dir.PutOk(url, new { date = Jour.AddDays(9), version = 2 });
        Assert.Equal((Jour.AddDays(9).ToString("yyyy-MM-dd"), 3, 1), (d.Texte("dateLimite"), d["version"]!.GetValue<int>(), d["ingenieurs"]!.AsArray().Count));
        await Refuse(Dir.PutAsync(url, new { date = Jour, version = 2 }), HttpStatusCode.Conflict, "version dépassée");
        await Refuse(Dir.PutAsync(url, new { date = "0002-12-24" }), HttpStatusCode.BadRequest, "année impossible");
        await Refuse(ing.PutAsync(url, new { date = Jour }), HttpStatusCode.Forbidden, "ingénieur affecté");
        Assert.Null((await Dir.PutOk(url, new { date = (string?)null, version = 3 }))["dateLimite"]);
    }

    [FactIntegration]
    public async Task La_liste_se_filtre_par_date_et_compte_ses_groupes_au_dela_de_la_page()
    {
        var m = Preparation.Lettres(10);
        // Du lundi au dimanche de la semaine en cours ; « loin » est toujours au-delà.
        var lundi = Jour.AddDays(-(((int)Jour.DayOfWeek + 6) % 7));
        foreach (var (nom, date) in new (string, DateOnly?)[] { ("sans1", null), ("sans2", null), ("sans3", null), ("lundi", lundi), ("jour1", Jour), ("jour2", Jour), ("dimanche", lundi.AddDays(6)), ("loin", lundi.AddDays(20)) })
            await AffecterAsync((await DemandeAsync(Dir, $"{m} {nom}")).Id(), date);
        async Task<HashSet<string>> F(string filtre) => [.. Libelles(await Dir.GetOk($"{P}?q={m}&{filtre}")).Select(l => l[(m.Length + 1)..])];
        Assert.Equal(["sans1", "sans2", "sans3"], (await F("quand=sans_date")).Order());
        // Un lundi ou un dimanche, la demande de ce nom est aussi celle du jour.
        string[] duJour = [.. new[] { "jour1", "jour2" }.Concat(Jour == lundi ? ["lundi"] : []).Concat(Jour == lundi.AddDays(6) ? ["dimanche"] : []).Order()];
        Assert.Equal(duJour, (await F("quand=aujourdhui")).Order());
        Assert.Equal(["dimanche", "jour1", "jour2", "lundi"], (await F("quand=semaine")).Order());
        Assert.Equal(["loin"], await F($"limiteDu={lundi.AddDays(7):yyyy-MM-dd}"));
        Assert.Equal(Jour == lundi ? duJour : ["lundi"], (await F($"limiteAu={lundi:yyyy-MM-dd}")).Order());
        Assert.Equal(duJour, (await F($"limiteDu={Jour:yyyy-MM-dd}&limiteAu={Jour:yyyy-MM-dd}&etat=ouvertes")).Order());
        Assert.Equal(lundi < Jour ? ["lundi"] : [], await F("alerte=retard"));

        // Première page de deux : le groupe sans date, coupé, garde son vrai total ; il continue en tête de la seconde.
        foreach (var page in new[] { 1, 2 })
        {
            var r = await Dir.GetOk($"{P}?q={m}&pageSize=2&page={page}");
            var g = r["groupes"]!.AsArray()[0]!;
            Assert.Null(g["date"]);
            Assert.Equal((3, 8), (g["nb"]!.GetValue<int>(), r["total"]!.GetValue<int>()));
        }
        var tout = await Dir.GetOk($"{P}?q={m}");
        Assert.Equal(tout["groupes"]!.AsArray().Select(g => g!["date"]?.GetValue<string>()), tout["items"]!.AsArray().Select(i => i!["dateLimite"]?.GetValue<string>()).Distinct());
        Assert.Equal(8, tout["groupes"]!.AsArray().Sum(g => g!["nb"]!.GetValue<int>()));
    }

    [FactIntegration]
    public async Task La_page_zero_ouvre_la_liste_sur_aujourd_hui_ou_le_prochain_jour()
    {
        var m = $"Jour{Preparation.Lettres()}";
        async Task<(int Page, List<string?> Dates)> Lire(string filtre = "")
        {
            var r = await Dir.GetOk($"{P}?q={m}&pageSize=2&page=0{filtre}");
            return (r["page"]!.GetValue<int>(), r["items"]!.AsArray().Select(i => i!["dateLimite"]?.GetValue<string>()).ToList());
        }
        await DemandeAsync(Dir, $"{m} sans date");
        foreach (var n in new[] { -5, -3, -1 }) await AffecterAsync((await DemandeAsync(Dir, $"{m} {n}")).Id(), Jour.AddDays(n));
        // Rien à venir : la première page.
        Assert.Equal(1, (await Lire()).Page);
        await AffecterAsync((await DemandeAsync(Dir, $"{m} demain")).Id(), Jour.AddDays(1));
        // Sans date, puis trois jours passés : la première demande à venir est la cinquième, donc en page 3.
        var (page, dates) = await Lire();
        Assert.Equal(3, page);
        Assert.Equal(Jour.AddDays(1).ToString("yyyy-MM-dd"), dates[0]);
        Assert.Equal(1, (await Lire("&quand=retard")).Page);
    }

    [FactIntegration]
    public async Task Le_parcours_suit_ses_etats_et_l_annulation_exige_un_motif()
    {
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (com, _) = await CompteAsync(Roles.AgentCommercial);
        var id = (await DemandeAsync(com)).Id();
        string U(string geste) => $"{P}/{id}/{geste}";
        await Refuse(Dir.PostAsync(U("commencer")), HttpStatusCode.Conflict, "sans ingénieur");
        await AffecterAsync(id, null, ingId);
        await Refuse(com.PostAsync(U("commencer")), HttpStatusCode.Forbidden, "commencer, commercial");
        Assert.Equal("en_cours", (await ing.PostOk(U("commencer"))).Texte("etat"));
        await Refuse(Dir.PutAsync(U("affectation"), new { ingenieurIds = Array.Empty<Guid>() }), HttpStatusCode.Conflict, "en cours sans ingénieur");
        Assert.Equal("envoyee", (await ing.PostOk(U("envoyer"))).Texte("etat"));
        await Refuse(Dir.PutAsync(U("affectation"), new { ingenieurIds = new[] { ingId } }), HttpStatusCode.Conflict, "affectation d'une demande envoyée");
        await Refuse(Dir.PutAsync(U("date-limite"), new { date = Jour }), HttpStatusCode.Conflict, "date d'une demande envoyée");
        // Ses informations restent modifiables une fois envoyée (2026-12-24) ; annulée, elle se rétablit d'abord.
        var envoyee = await com.PutOk($"{P}/{id}", new { libelle = "Corrigée après l'envoi" });
        Assert.Equal(("envoyee", true, false), (envoyee.Texte("etat"), envoyee["gestes"]!["modifier"]!.GetValue<bool>(), envoyee["gestes"]!["affecter"]!.GetValue<bool>()));
        await Refuse(ing.PostAsync(U("annuler-envoi")), HttpStatusCode.Forbidden, "annuler l'envoi, ingénieur");
        Assert.Equal("en_cours", (await Dir.PostOk(U("annuler-envoi"))).Texte("etat"));

        await Refuse(ing.PostAsync(U("annuler"), new { motif = "x" }), HttpStatusCode.Forbidden, "annuler, ingénieur");
        foreach (var motif in new[] { null, "  " }) await Refuse(Dir.PostAsync(U("annuler"), new { motif }), HttpStatusCode.BadRequest, "annulation sans motif");
        var annulee = await Dir.PostOk(U("annuler"), new { motif = "Client perdu" });
        Assert.Equal(("annulee", "Client perdu"), (annulee.Texte("etat"), annulee.Texte("annulationMotif")));
        await Refuse(com.PutAsync($"{P}/{id}", new { libelle = "x" }), HttpStatusCode.Conflict, "modification d'une demande annulée");
        await Refuse(ing.PostAsync(U("retablir")), HttpStatusCode.Forbidden, "rétablir, ingénieur");
        Assert.Equal("en_cours", (await Dir.PostOk(U("retablir"))).Texte("etat"));
    }

    [FactIntegration]
    public async Task La_liste_se_filtre_se_trie_par_date_limite_et_compte_les_alertes()
    {
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var m = Preparation.Lettres(10);
        var noms = new (string Nom, int? Ecart)[] { ("sans", null), ("loin", 40), ("demain", 1), ("hier", -1), ("jour", 0) };
        var ids = new Dictionary<string, Guid>();
        foreach (var (nom, ecart) in noms)
        {
            ids[nom] = (await DemandeAsync(Dir, $"{m} {nom}")).Id();
            await AffecterAsync(ids[nom], ecart is int e ? Jour.AddDays(e) : null, nom == "sans" ? [] : [ingId]);
        }
        string[] L(params string[] n) => [.. n.Select(x => $"{m} {x}")];
        var r = await Dir.GetOk($"{P}?q={m}");
        Assert.Equal(L("sans", "hier", "jour", "demain", "loin"), Libelles(r));
        Assert.Equal((1, 2, 1), (r["compteurs"]!["retard"]!.GetValue<int>(), r["compteurs"]!["proche"]!.GetValue<int>(), r["compteurs"]!["aAffecter"]!.GetValue<int>()));
        Assert.Equal(["aucune", "retard", "proche", "proche", "aucune"], r["items"]!.AsArray().Select(x => x!.Texte("alerte")));
        Assert.Equal(L("hier"), Libelles(await Dir.GetOk($"{P}?q={m}&alerte=retard")));
        Assert.Equal(L("jour", "demain"), Libelles(await Dir.GetOk($"{P}?q={m}&alerte=proche")));
        Assert.Equal(L("sans"), Libelles(await Dir.GetOk($"{P}?q={m}&etat=a_affecter")));
        Assert.Equal(4, Libelles(await Dir.GetOk($"{P}?q={m}&ingenieur={ingId}")).Count);
        Assert.Empty(Libelles(await Dir.GetOk($"{P}?q={m}&entite=APT")));
        // Agenda : seules les demandes de la période, et à part celles qui n'ont pas de date.
        var agenda = await Dir.GetOk($"{P}?q={m}&du={Jour:yyyy-MM-dd}&au={Jour.AddDays(6):yyyy-MM-dd}");
        Assert.Equal(L("jour", "demain"), Libelles(agenda));
        Assert.Equal(L("sans"), Libelles(agenda, "sansDate"));
        // Une demande envoyée sort des « ouvertes » et de ses alertes.
        await ing.PostOk($"{P}/{ids["hier"]}/commencer");
        await ing.PostOk($"{P}/{ids["hier"]}/envoyer");
        Assert.DoesNotContain($"{m} hier", Libelles(await Dir.GetOk($"{P}?q={m}&etat=ouvertes")));
        Assert.Equal(0, (await Dir.GetOk($"{P}?q={m}"))["compteurs"]!["retard"]!.GetValue<int>());
    }

    private async Task<(Session Ing, Guid IngId, Guid Id)> EnCoursAsync(string? libelle = null, DateOnly? limite = null)
    {
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var id = (await DemandeAsync(Dir, libelle)).Id();
        await AffecterAsync(id, limite, ingId);
        await ing.PostOk($"{P}/{id}/commencer");
        return (ing, ingId, id);
    }

    private static object Fiche(Guid clientId, string libelle) => new { libelle, clientId, entite = "APT", typeConstruction = "immeuble", description = "R+2", ville = "Rabat" };

    [FactIntegration]
    public async Task Une_demande_devient_un_projet_avec_ses_fichiers_une_seule_fois()
    {
        var client = await Prep.ClientAsync();
        var libelle = $"Transfo {Preparation.Lettres()}";
        var (ing, _, id) = await EnCoursAsync(libelle);
        var fichier = await Bd.FichierAsync("demande_planning", id, nom: "plan.pdf");
        // Dépôt encore en cours : il finit lui aussi dans les documents du projet.
        var enCours = await Bd.FichierAsync("demande_planning", id, nom: "gros.dwg");
        await Bd.SqlAsync("UPDATE fichiers.fichiers SET \"Complet\" = false WHERE \"Id\" = @id", enCours);

        // Deux clics au même moment : un seul projet.
        var r = await Task.WhenAll(ing.PostAsync($"{P}/{id}/projet", Fiche(client, libelle)), Dir.PostAsync($"{P}/{id}/projet", Fiche(client, libelle)));
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], r.Select(x => x.StatusCode).Order());
        var projet = JsonNode.Parse(await r.Single(x => x.StatusCode == HttpStatusCode.Created).Content.ReadAsStringAsync())!;
        Assert.Equal(1, (await Dir.GetOk($"/api/projets?q={libelle}"))["total"]!.GetValue<int>());
        Assert.Equal((libelle, "R+2", "Rabat", "APT"), (projet.Texte("libelle"), projet.Texte("description"), projet.Texte("ville"), projet.Texte("entite")));

        var d = await ing.GetOk($"{P}/{id}");
        Assert.Equal(projet.Id(), d["projet"]!.Id());
        Assert.Equal("en_cours", d.Texte("etat"));
        Assert.False(d["gestes"]!["transformer"]!.GetValue<bool>());
        var documents = $"/api/fichiers?contexte=projet&cibleId={projet.Id()}";
        Assert.Equal(fichier, Assert.Single((await Dir.GetOk(documents))["fichiers"]!.AsArray())!.Id());
        Assert.Equal(1, await Bd.EntierAsync("SELECT count(*) FROM fichiers.fichiers WHERE \"Id\" = @id AND \"Contexte\" = 'projet'", enCours));
        await Refuse(ing.PostAsync("/api/fichiers/envois", new { contexte = "demande_planning", cibleId = id, nom = "a.pdf", taille = 10 }), HttpStatusCode.Conflict, "dépôt direct après la transformation");

        // Déplacement interrompu : il se termine à la lecture des documents du projet, ou de la demande.
        foreach (var lecture in new[] { documents, $"{P}/{id}" })
        {
            var reste = await Bd.FichierAsync("demande_planning", id, nom: "reste.pdf");
            await Dir.GetOk(lecture);
            Assert.Equal(1, await Bd.EntierAsync("SELECT count(*) FROM fichiers.fichiers WHERE \"Id\" = @id AND \"Contexte\" = 'projet'", reste));
        }
        // Projet supprimé ensuite : la demande reste lisible et le dit.
        await Dir.PostOk($"/api/projets/{projet.Id()}/supprimer", new { motif = "Essai" });
        Assert.True((await ing.GetOk($"{P}/{id}"))["projet"]!["supprime"]!.GetValue<bool>());
    }

    [FactIntegration]
    public async Task La_transformation_refusee_ne_cree_rien()
    {
        var client = await Prep.ClientAsync();
        var libelle = $"Refus {Preparation.Lettres()}";
        var (com, _) = await CompteAsync(Roles.AgentCommercial);
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var id = (await DemandeAsync(com, libelle)).Id();
        var url = $"{P}/{id}/projet";
        await AffecterAsync(id, null, ingId);
        await Refuse(ing.PostAsync(url, Fiche(client, libelle)), HttpStatusCode.Conflict, "depuis Affectée");
        await ing.PostOk($"{P}/{id}/commencer");
        await Refuse(com.PostAsync(url, Fiche(client, libelle)), HttpStatusCode.Forbidden, "commercial");
        await Refuse(ing.PostAsync(url, Fiche(Guid.Empty, libelle)), HttpStatusCode.BadRequest, "sans client");
        await Refuse(ing.PostAsync(url, new { libelle, clientId = client }), HttpStatusCode.BadRequest, "sans société ni type");
        Assert.Equal(0, (await Dir.GetOk($"/api/projets?q={libelle}"))["total"]!.GetValue<int>());
        Assert.Null((await ing.GetOk($"{P}/{id}"))["projet"]);
        // Une demande envoyée se transforme encore ; la fiche du projet montre ses ingénieurs.
        await ing.PostOk($"{P}/{id}/envoyer");
        var projet = await ing.PostOk(url, Fiche(client, libelle));
        var vue = await ing.GetOk($"/api/projets/{projet.Id()}/demande");
        Assert.Equal((id, true), (vue["demande"]!.Id(), vue["demande"]!["visible"]!.GetValue<bool>()));
        Assert.Equal(ingId, Assert.Single(vue["demande"]!["ingenieurs"]!.AsArray())!.Id());
        var (autre, _) = await CompteAsync(Roles.Ingenieur);
        Assert.False((await autre.GetOk($"/api/projets/{projet.Id()}/demande"))["demande"]!["visible"]!.GetValue<bool>());
        Assert.Null((await Dir.GetOk($"/api/projets/{(await Prep.ProjetAsync(client, "APT")).Id()}/demande"))["demande"]);
        // Les ingénieurs de la demande ne deviennent pas ingénieurs d'exécution.
        Assert.Equal(0, await Bd.EntierAsync("SELECT count(*) FROM projets.affectations WHERE \"ProjetId\" = @id AND \"Fonction\" = 'ingenieur'", projet.Id()));
    }

    [FactIntegration]
    public async Task L_ingenieur_affecte_et_la_direction_sont_prevenus_puis_l_avis_change_au_retard_et_se_tait_a_l_envoi()
    {
        var (cp, _) = await CompteAsync(Roles.ChefProjet);
        var (autre, _) = await CompteAsync(Roles.Ingenieur);
        var (com, _) = await CompteAsync(Roles.AgentCommercial);
        var (ing, ingId, id) = await EnCoursAsync();
        await com.GetOk(P);
        async Task<List<JsonNode>> Avis(Session s) => (await s.GetOk("/api/notifications/planning"))["items"]!.AsArray().Where(a => a!.Texte("lien") == $"/planning?demande={id}").Select(a => a!).ToList();
        static string? Alerte(List<JsonNode> avis) => avis.SingleOrDefault(a => a.Texte("genre") == "alerte")?.Texte("id");

        // Affectation : un avis à l'ingénieur, pas à celui qui affecte.
        Assert.Equal("affecte", Assert.Single(await Avis(ing)).Texte("genre"));
        Assert.Empty(await Avis(Dir));
        Assert.Empty(await Avis(cp));

        await AffecterAsync(id, Jour.AddDays(1), ingId);
        var proche = Alerte(await Avis(ing));
        Assert.NotNull(proche);
        foreach (var s in new[] { cp, Dir }) Assert.Equal(proche, Alerte(await Avis(s)));
        // Relu, l'avis garde son identifiant et son heure : il ne sonne pas chaque minute.
        Assert.Equal((await Avis(Dir)).Single().ToJsonString(), (await Avis(Dir)).Single().ToJsonString());
        foreach (var s in new[] { autre, com }) Assert.Empty(await Avis(s));

        // Le jour passe : même date limite, devenue un retard.
        await Bd.SqlAsync("UPDATE projets.demandes_planning SET \"DateLimite\" = \"DateLimite\" - 2 WHERE \"Id\" = @id", id);
        var retard = Alerte(await Avis(ing));
        Assert.NotNull(retard);
        Assert.NotEqual(proche, retard);
        Assert.Equal("retard", (await Avis(Dir)).Single().Texte("niveau"));
        Assert.Contains("retard", (await Avis(Dir)).Single().Texte("texte"), StringComparison.OrdinalIgnoreCase);

        await ing.PostOk($"{P}/{id}/envoyer");
        foreach (var s in new[] { ing, cp, Dir }) Assert.Empty(await Avis(s));

        // Sans ingénieur mais avec une date proche : la direction est prévenue.
        id = (await DemandeAsync(com)).Id();
        await AffecterAsync(id, Jour);
        foreach (var s in new[] { cp, Dir }) Assert.Contains("aucun ingénieur", Assert.Single(await Avis(s)).Texte("texte"));
        Assert.Empty(await Avis(com));
        // Module fermé : aucun avis, sans erreur.
        var (des, _) = await CompteAsync(Roles.Dessinateur);
        Assert.Empty(await Avis(des));
    }

    [FactIntegration]
    public async Task Envoyer_un_devis_du_projet_marque_la_demande_envoyee_et_propose_son_ingenieur()
    {
        var client = await Prep.ClientAsync();
        var libelle = $"Devis {Preparation.Lettres()}";
        var (ing, ingId, id) = await EnCoursAsync(libelle, Jour.AddDays(-1));
        var pid = (await ing.PostOk($"{P}/{id}/projet", Fiche(client, libelle))).Id();
        await Prep.DalleAsync(pid);
        // L'ingénieur de la demande est devenu l'ingénieur d'étude du projet (2026-12-26) : c'est celui de tous ses devis en brouillon.
        var devis = await Dir.PostOk("/api/devis", new { projetId = pid });
        Assert.Equal(ingId, devis["ingenieurId"]!.GetValue<Guid>());
        Assert.Equal(ingId, (await Dir.PostOk("/api/devis", new { projetId = pid }))["ingenieurId"]!.GetValue<Guid>());
        Assert.Equal("retard", (await ing.GetOk($"{P}/{id}")).Texte("alerte"));

        await Dir.PostOk($"/api/devis/{devis.Id()}/relecture", new { valide = true });
        await Dir.PostOk($"/api/devis/{devis.Id()}/envoyer");
        var d = await ing.GetOk($"{P}/{id}");
        Assert.Equal(("envoyee", "aucune", true), (d.Texte("etat"), d.Texte("alerte"), d["envoyeeParDevis"]!.GetValue<bool>()));
        // Une demande annulée n'est pas rouverte par un devis.
        await Dir.PostOk($"{P}/{id}/annuler-envoi");
        await Dir.PostOk($"{P}/{id}/annuler", new { motif = "Client perdu" });
        await Prep.DevisValideAsync(pid);
        Assert.Equal("annulee", (await ing.GetOk($"{P}/{id}")).Texte("etat"));
    }

    /// <summary>Décision de Yassine du 2026-12-30 : ni le passage en projet, ni l'envoi du devis ne sortent une demande du planning ; le chef de projet ou le directeur la valide.</summary>
    [FactIntegration]
    public async Task Devenue_un_projet_la_demande_reste_au_planning_jusqu_a_sa_validation()
    {
        var client = await Prep.ClientAsync();
        var libelle = $"Reste {Preparation.Lettres(8)}";
        var limite = Jour.AddDays(4);
        var (ing, _, id) = await EnCoursAsync(libelle, limite);
        var (cp, _) = await CompteAsync(Roles.ChefProjet);
        var (chef, _) = await CompteAsync(Roles.IngenieurChef);
        async Task<bool> AuPlanning(string etat = "au_planning") => Libelles(await Dir.GetOk($"{P}?q={libelle}&etat={etat}")).Count == 1;
        async Task<int> AValider() => (await Dir.GetOk($"{P}?q={libelle}"))["compteurs"]!["aValider"]!.GetValue<int>();
        async Task<JsonNode> Origine(Guid projet) => (await Dir.GetOk($"/api/projets/{projet}/demande"))["demande"]!;

        await Refuse(Dir.PostAsync($"{P}/{id}/valider", new { }), HttpStatusCode.Conflict, "ni envoyée ni projet");
        Assert.Equal(0, await AValider());

        var pid = (await ing.PostOk($"{P}/{id}/projet", Fiche(client, libelle))).Id();
        Assert.True(await AuPlanning() && await AuPlanning("a_valider"));
        await Prep.DalleAsync(pid);
        var devis = (await Dir.PostOk("/api/devis", new { projetId = pid })).Id();
        await Dir.PostOk($"/api/devis/{devis}/relecture", new { valide = true });
        await Dir.PostOk($"/api/devis/{devis}/envoyer");
        Assert.Equal("envoyee", (await Dir.GetOk($"{P}/{id}")).Texte("etat"));
        Assert.True(await AuPlanning() && await AuPlanning("a_valider"));
        Assert.Equal(1, await AValider());
        var agenda = await Dir.GetOk($"{P}?q={libelle}&etat=au_planning&du={Jour:yyyy-MM-dd}&au={limite:yyyy-MM-dd}");
        Assert.Equal([libelle], Libelles(agenda));

        // Ni l'ingénieur affecté, ni l'ingénieur en chef ne valident.
        foreach (var s in new[] { ing, chef })
        {
            Assert.False((await s.GetOk($"{P}/{id}"))["gestes"]!["valider"]!.GetValue<bool>());
            await Refuse(s.PostAsync($"{P}/{id}/valider", new { }), HttpStatusCode.Forbidden, "validation réservée");
        }
        var v = await cp.PostOk($"{P}/{id}/valider");
        Assert.Equal("validee", v.Texte("etat"));
        Assert.NotNull(v["valideeLe"]);
        Assert.False(await AuPlanning());
        Assert.True(await AuPlanning("validee"));
        await Refuse(cp.PostAsync($"{P}/{id}/valider", new { }), HttpStatusCode.Conflict, "déjà validée");

        // La date prévue reste lisible depuis le projet, même si celle de l'étude change ensuite.
        Assert.Equal(limite.ToString("yyyy-MM-dd"), (await Origine(pid)).Texte("dateLimite"));
        Assert.NotNull((await Origine(pid))["valideeLe"]);

        await Refuse(ing.PostAsync($"{P}/{id}/annuler-validation", new { }), HttpStatusCode.Forbidden, "annulation réservée");
        Assert.Equal("envoyee", (await Dir.PostOk($"{P}/{id}/annuler-validation")).Texte("etat"));
        Assert.True(await AuPlanning());
    }
}
