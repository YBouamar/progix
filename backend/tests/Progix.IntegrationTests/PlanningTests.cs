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

    private async Task<(Session S, Guid Id)> CompteAsync(string role, string? entite = null)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role, entite));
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
        var (com, comId) = await CompteAsync(Roles.TechnicoCommercial);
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
        var (com, _) = await CompteAsync(Roles.TechnicoCommercial);
        var (autreCom, autreComId) = await CompteAsync(Roles.TechnicoCommercial);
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
        var (com, comId) = await CompteAsync(Roles.TechnicoCommercial);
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
        var (com, _) = await CompteAsync(Roles.TechnicoCommercial);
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
        Assert.Equal(["jour1", "jour2"], (await F("quand=aujourdhui")).Order());
        Assert.Equal(["dimanche", "jour1", "jour2", "lundi"], (await F("quand=semaine")).Order());
        Assert.Equal(["loin"], await F($"limiteDu={lundi.AddDays(7):yyyy-MM-dd}"));
        Assert.Equal(["lundi"], (await F($"limiteAu={lundi:yyyy-MM-dd}")));
        Assert.Equal(["jour1", "jour2"], (await F($"limiteDu={Jour:yyyy-MM-dd}&limiteAu={Jour:yyyy-MM-dd}&etat=ouvertes")).Order());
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
    public async Task Le_parcours_suit_ses_etats_et_l_annulation_exige_un_motif()
    {
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (com, _) = await CompteAsync(Roles.TechnicoCommercial);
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

    private static object Fiche(Guid clientId, string libelle, string entite = "APT", string? activite = null) => new { libelle, clientId, entite, activite, typeConstruction = "immeuble", description = "R+2", ville = "Rabat" };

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
        var (com, _) = await CompteAsync(Roles.TechnicoCommercial);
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
        Assert.Equal(0, await Bd.EntierAsync("SELECT count(*) FROM projets.affectations WHERE \"ProjetId\" = @id", projet.Id()));
    }

    [FactIntegration]
    public async Task L_ingenieur_affecte_et_la_direction_sont_prevenus_puis_l_avis_change_au_retard_et_se_tait_a_l_envoi()
    {
        var (cp, _) = await CompteAsync(Roles.ChefProjet);
        var (autre, _) = await CompteAsync(Roles.Ingenieur);
        var (com, _) = await CompteAsync(Roles.TechnicoCommercial);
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
        // Premier devis créé par le directeur : l'ingénieur de la demande est proposé.
        var devis = await Dir.PostOk("/api/devis", new { projetId = pid });
        Assert.Equal(ingId, devis["ingenieurId"]!.GetValue<Guid>());
        // Il devient l'ingénieur du devis du projet, repris d'office par les devis suivants (règle du 2026-12-14).
        Assert.Equal(ingId, (await Dir.GetOk($"/api/projets/{pid}/equipe"))["ingenieursDevis"]!.AsArray().Single()!["userId"]!.GetValue<Guid>());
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

    [FactIntegration]
    public async Task Un_compte_limite_a_une_societe_ne_voit_que_les_siennes_et_celles_sans_societe_qui_le_concernent()
    {
        var m = Preparation.Lettres(10);
        var (cpApt, _) = await CompteAsync(Roles.ChefProjet, "APT");
        var (comApt, comAptId) = await CompteAsync(Roles.TechnicoCommercial, "APT");
        var (ingApt, ingAptId) = await CompteAsync(Roles.Ingenieur, "APT");
        async Task<Guid> Creer(string nom, string? entite, Guid? commercial = null) => (await Dir.PostOk(P, new { libelle = $"{m} {nom}", entite, commercialId = commercial })).Id();
        var apt = await Creer("apt", "APT");
        var bbr = await Creer("bbr", "BBR");
        var sans = await Creer("sans", null);
        var sansCom = await Creer("sans com", null, comAptId);
        var sansIng = await Creer("sans ing", null);
        await AffecterAsync(sansIng, Jour, ingAptId);
        // Affecté malgré tout à une demande de l'autre société : elle lui reste cachée, avis compris.
        await AffecterAsync(bbr, Jour, ingAptId);
        async Task<string[]> Vus(Session s) => [.. Libelles(await s.GetOk($"{P}?q={m}")).Select(l => l[(m.Length + 1)..]).Order()];

        Assert.Equal(["apt"], await Vus(cpApt));
        Assert.Equal(["sans com"], await Vus(comApt));
        Assert.Equal(["sans ing"], await Vus(ingApt));
        Assert.Equal(5, (await Vus(Dir)).Length);
        // Le filtre d'une société demandé par l'adresse n'ouvre rien de plus.
        Assert.Equal(["apt"], (Libelles(await cpApt.GetOk($"{P}?q={m}&entite=BBR"))).Select(l => l[(m.Length + 1)..]));
        await cpApt.GetOk($"{P}/{apt}");
        foreach (var id in new[] { bbr, sans, sansCom })
        {
            var fichier = await Bd.FichierAsync("demande_planning", id);
            await Refuse(cpApt.GetAsync($"{P}/{id}"), HttpStatusCode.NotFound, "demande cachée");
            await Refuse(cpApt.PostAsync($"{P}/{id}/annuler", new { motif = "x" }), HttpStatusCode.NotFound, "geste sur une demande cachée");
            await Refuse(cpApt.PutAsync($"{P}/{id}/affectation", new { ingenieurIds = Array.Empty<Guid>() }), HttpStatusCode.NotFound, "affectation d'une demande cachée");
            await Refuse(cpApt.GetAsync($"/api/fichiers?contexte=demande_planning&cibleId={id}"), HttpStatusCode.NotFound, "fichiers d'une demande cachée");
            await Refuse(cpApt.GetAsync($"/api/fichiers/{fichier}/contenu"), HttpStatusCode.NotFound, "contenu d'une demande cachée");
            await Refuse(cpApt.DeleteAsync($"/api/fichiers/{fichier}"), HttpStatusCode.NotFound, "suppression sur une demande cachée");
        }
        await Refuse(ingApt.GetAsync($"{P}/{bbr}"), HttpStatusCode.NotFound, "ingénieur de l'autre société");
        var liens = (await ingApt.GetOk("/api/notifications/planning"))["items"]!.AsArray().Select(a => a!.Texte("lien")).ToList();
        Assert.Contains($"/planning?demande={sansIng}", liens);
        Assert.DoesNotContain($"/planning?demande={bbr}", liens);
        Assert.DoesNotContain((await cpApt.GetOk("/api/notifications/planning"))["items"]!.AsArray(), a => new[] { bbr, sansIng }.Any(x => a!.Texte("lien") == $"/planning?demande={x}"));

        // Créée par un compte limité, elle prend sa société ; il n'en choisit pas une autre.
        var sienne = await comApt.PostOk(P, new { libelle = $"{m} sienne" });
        Assert.Equal("APT", sienne.Texte("entite"));
        await cpApt.GetOk($"{P}/{sienne.Id()}");
        await Refuse(comApt.PostAsync(P, new { libelle = "x", entite = "BBR" }), HttpStatusCode.Forbidden, "création dans l'autre société");
        await Refuse(comApt.PutAsync($"{P}/{sienne.Id()}", new { libelle = "x", entite = "BBR" }), HttpStatusCode.Forbidden, "passage à l'autre société");
        // Une saisie sans société ne la fait pas disparaître ; une demande sans société le reste.
        Assert.Equal("APT", (await comApt.PutOk($"{P}/{sienne.Id()}", new { libelle = $"{m} sienne 2" })).Texte("entite"));
        Assert.Null((await comApt.PutOk($"{P}/{sansCom}", new { libelle = $"{m} sans com", commercialId = comAptId }))["entite"]);
        Assert.Equal(["APT"], (await comApt.GetOk($"{P}/referentiel"))["entites"]!.AsArray().Select(e => e!.Texte("code")));
    }

    [FactIntegration]
    public async Task La_transformation_reprend_l_activite_la_societe_et_les_regles_de_la_creation_d_un_projet()
    {
        var client = await Prep.ClientAsync();
        var libelle = $"Activite {Preparation.Lettres()}";
        var (ingApt, ingAptId) = await CompteAsync(Roles.Ingenieur, "APT");
        var id = (await DemandeAsync(Dir, libelle)).Id();
        await AffecterAsync(id, Jour, ingAptId);
        await ingApt.PostOk($"{P}/{id}/commencer");
        await Refuse(ingApt.PostAsync($"{P}/{id}/projet", Fiche(client, libelle, "BBR")), HttpStatusCode.Forbidden, "projet dans l'autre société");
        await Refuse(ingApt.PostAsync($"{P}/{id}/projet", Fiche(client, libelle, activite: "inconnue")), HttpStatusCode.BadRequest, "activité inconnue");
        Assert.Null((await ingApt.GetOk($"{P}/{id}"))["projet"]);
        var activite = (await Dir.GetOk("/api/parametres/activites"))["activites"]!.AsArray().First(a => a!.Texte("code") != "post_tension" && a!["actif"]!.GetValue<bool>())!.Texte("code");
        var projet = await ingApt.PostOk($"{P}/{id}/projet", Fiche(client, libelle, activite: activite));
        Assert.Equal(activite, projet.Texte("activite"));
        // La demande garde la société pour laquelle elle a été faite, même si son projet en change (décidé par Yassine le 2026-12-23).
        Assert.Equal("APT", (await Dir.GetOk($"{P}/{id}")).Texte("entite"));
        await Dir.PostOk($"/api/projets/{projet.Id()}/reaffecter", new { entite = "BBR" });
        var apres = await Dir.GetOk($"{P}/{id}");
        Assert.Equal("APT", apres.Texte("entite"));
        Assert.Equal(projet.Id(), apres["projet"]!.Id());
        // Le compte limité garde sa demande, sans rien voir du projet passé à l'autre société.
        var vue = await ingApt.GetOk($"{P}/{id}");
        Assert.Null(vue["projet"]);
        Assert.True(vue["projetCache"]!.GetValue<bool>());
        var ligne = (await ingApt.GetOk($"{P}?q={Uri.EscapeDataString(libelle)}"))["items"]!.AsArray().Single(x => x!.Id() == id)!;
        Assert.Null(ligne["projet"]);
        Assert.Equal(0, ligne["fichiers"]!.GetValue<int>());
        await Refuse(ingApt.GetAsync($"/api/projets/{projet.Id()}"), HttpStatusCode.Forbidden, "projet de l'autre société");
    }

    [FactIntegration]
    public async Task Les_droits_se_reglent_par_fonction_et_non_par_role()
    {
        // Fonction créée : elle voit le planning sans y écrire.
        var label = $"Planificateur {Preparation.Lettres()}";
        var code = (await Dir.PostOk("/api/fonctions", new { label, copieDe = (string?)null })).Texte("code");
        await Dir.PutOk($"/api/fonctions/{code}", new { label, accesComplet = false, qualites = Array.Empty<string>(), seulementAffectations = false, pageArrivee = (string?)null, niveaux = new Dictionary<string, int> { [Droits.Planning] = Droits.Consultation } });
        var (s, moi) = await CompteAsync(code);
        await s.GetOk(P);
        await Refuse(s.PostAsync(P, new { libelle = "x" }), HttpStatusCode.Forbidden, "création en consultation");
        var id = (await DemandeAsync(Dir)).Id();
        await Refuse(s.GetAsync($"{P}/{id}"), HttpStatusCode.NotFound, "sans le droit d'affecter, seulement les siennes");
        // Commercial désigné mais en consultation : il lit les fichiers sans en déposer.
        await Bd.SqlAsync($"UPDATE projets.demandes_planning SET \"CommercialId\" = '{moi}' WHERE \"Id\" = @id", id);
        await s.GetOk($"{P}/{id}");
        await Refuse(s.PostAsync("/api/fichiers/envois", new { contexte = "demande_planning", cibleId = id, nom = "a.pdf", taille = 10 }), HttpStatusCode.Conflict, "dépôt en consultation");
    }
}
