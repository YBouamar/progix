using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Projets.Infrastructure.Migrations;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Messagerie du projet et remarques par dalle (décidées le 2026-12-22).</summary>
public class MessagerieTests(BaseDeTest bd) : TestIntegration(bd)
{
    private async Task<Session> CompteAsync(string role) => await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
    private static int NonLus(JsonNode n) => n["nonLus"]!.GetValue<int>();

    [FactIntegration]
    public async Task Les_non_lus_comptent_les_messages_des_autres_jusqu_a_l_ouverture_du_fil()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var ing = await CompteAsync(Roles.Ingenieur);
        var des = await CompteAsync(Roles.Dessinateur);
        string fil = $"/api/projets/{pid}/remarques", etat = $"/api/messagerie/{pid}";
        Assert.Equal(0, NonLus(await ing.GetOk(etat)));

        var m1 = await Dir.PostOk(fil, new { texte = "Plans reçus" });
        await Dir.PostOk(fil, new { texte = "Réunion mardi" });
        await des.PostOk(fil, new { texte = "Bien noté" });
        // Ses propres messages ne comptent pas.
        Assert.Equal((1, 3, 2), (NonLus(await Dir.GetOk(etat)), NonLus(await ing.GetOk(etat)), NonLus(await des.GetOk(etat))));

        // Lu jusqu'au premier message affiché : les suivants restent non lus ; une date plus ancienne ne fait pas reculer.
        var liste = (await ing.GetOk(fil)).AsArray();
        var premier = liste.Single(x => x!.Id() == m1.Id())!["date"]!.GetValue<string>();
        Assert.Equal(2, NonLus(await ing.PostOk($"{etat}/lu", new { jusqua = premier })));
        Assert.Equal(0, NonLus(await ing.PostOk($"{etat}/lu", new { })));
        Assert.Equal(0, NonLus(await ing.PostOk($"{etat}/lu", new { jusqua = premier })));
        // La lecture de l'un ne change rien pour l'autre ; un message supprimé ne compte plus.
        Assert.Equal(2, NonLus(await des.GetOk(etat)));
        await Dir.DeleteAsync($"{fil}/{m1.Id()}");
        Assert.Equal(1, NonLus(await des.GetOk(etat)));
        Assert.Equal(1, NonLus(await Dir.GetOk(etat)));
        // Fermé à qui n'a pas le module Projets.
        var chef = await CompteAsync(Roles.ChefChantier);
        await Session.Verifier(await chef.GetAsync(etat), HttpStatusCode.Forbidden, "messagerie sans le module Projets");
        await Session.Verifier(await chef.PostAsync($"{etat}/lu"), HttpStatusCode.Forbidden, "lecture sans le module Projets");
    }

    [FactIntegration]
    public async Task Un_message_previent_la_direction_et_les_personnes_affectees_jusqu_a_sa_lecture()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        var cp = await CompteAsync(Roles.ChefProjet);
        var ing = await CompteAsync(Roles.Ingenieur);
        var affecte = await CompteAsync(Roles.Dessinateur);
        var moi = (await affecte.GetOk("/api/auth/me")).Id();
        await Dir.PutOk($"/api/projets/{pid}/dalles/{dalle}/dessinateur", new { userId = moi });
        string fil = $"/api/projets/{pid}/remarques";
        async Task<List<JsonNode>> Avis(Session s) => (await s.GetOk("/api/notifications/messages"))["items"]!.AsArray().Where(a => a!.Texte("lien").Contains(pid.ToString())).Select(a => a!).ToList();

        await cp.PostOk(fil, new { texte = "Premier message" });
        await cp.PostOk(fil, new { texte = "Second   message\nsur deux lignes" });
        // Un seul avis par projet, sur le dernier message ; rien pour l'auteur ni pour qui n'est pas du projet.
        foreach (var s in new[] { Dir, affecte })
        {
            var a = Assert.Single(await Avis(s));
            Assert.Equal("2 messages non lus. « Second message sur deux lignes »", a.Texte("texte"));
            Assert.Equal($"/projets/{pid}#messages", a.Texte("lien"));
        }
        Assert.Empty(await Avis(cp));
        Assert.Empty(await Avis(ing));

        // L'ingénieur du devis est prévenu ; lu, l'avis disparaît, et un nouveau message en redonne un.
        var devis = await Dir.PostOk("/api/devis", new { projetId = pid });
        await Dir.PutOk($"/api/devis/{devis.Id()}", new { dateDevis = devis.Texte("dateDevis"), dureeValidite = 30, ingenieurId = (await ing.GetOk("/api/auth/me")).Id() });
        Assert.Single(await Avis(ing));
        await Dir.PostOk($"/api/messagerie/{pid}/lu", new { });
        Assert.Empty(await Avis(Dir));
        var m = await ing.PostOk(fil, new { texte = "Réponse" });
        Assert.Equal("Message : « Réponse »", Assert.Single(await Avis(Dir)).Texte("texte"));
        await ing.DeleteAsync($"{fil}/{m.Id()}");
        Assert.Empty(await Avis(Dir));

        // Qui écrit dans le fil sans être affecté au projet suit les réponses, à partir de son message.
        var ra = await CompteAsync(Roles.ResponsableAdministratif);
        Assert.Empty(await Avis(ra));
        await ra.PostOk(fil, new { texte = "Question" });
        await ra.PostOk($"/api/messagerie/{pid}/lu", new { });
        Assert.Empty(await Avis(ra));
        await cp.PostOk(fil, new { texte = "Voici la réponse" });
        Assert.Equal("Message : « Voici la réponse »", Assert.Single(await Avis(ra)).Texte("texte"));
    }

    [FactIntegration]
    public async Task Le_directeur_supprime_le_message_d_un_autre_sans_pouvoir_le_modifier()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var ing = await CompteAsync(Roles.Ingenieur);
        var cp = await CompteAsync(Roles.ChefProjet);
        string fil = $"/api/projets/{pid}/remarques";
        var m = await ing.PostOk(fil, new { texte = "Message de l'ingénieur" });
        JsonNode Vu(JsonNode liste) => liste.AsArray().Single(x => x!.Id() == m.Id())!;

        var directeur = Vu(await Dir.GetOk(fil));
        Assert.Equal((false, true), (directeur["mienne"]!.GetValue<bool>(), directeur["supprimable"]!.GetValue<bool>()));
        Assert.False(Vu(await cp.GetOk(fil))["supprimable"]!.GetValue<bool>());
        await Session.Verifier(await Dir.PutAsync($"{fil}/{m.Id()}", new { texte = "x" }), HttpStatusCode.Forbidden, "directeur, modification");
        await Session.Verifier(await cp.DeleteAsync($"{fil}/{m.Id()}"), HttpStatusCode.Forbidden, "chef de projet, suppression");
        await ing.PutOk($"{fil}/{m.Id()}", new { texte = "Message corrigé" });
        Assert.Single(Vu(await cp.GetOk(fil))["historique"]!.AsArray());
        await Session.Verifier(await Dir.DeleteAsync($"{fil}/{m.Id()}"), HttpStatusCode.OK, "directeur, suppression");

        // Supprimé : le texte et ses versions d'avant ne partent qu'au chef de projet et au directeur, pas à l'auteur.
        var chef = await CompteAsync(Roles.IngenieurChef);
        foreach (var autre in new[] { ing, chef })
        {
            var vu = Vu(await autre.GetOk(fil));
            Assert.True(vu["supprime"]!.GetValue<bool>());
            Assert.Null(vu["texte"]);
            Assert.Empty(vu["historique"]!.AsArray());
            Assert.DoesNotContain("Message corrigé", vu.ToJsonString());
        }
        foreach (var lecteur in new[] { Dir, cp })
            Assert.Equal(["Message corrigé", "Message de l'ingénieur"], Vu(await lecteur.GetOk(fil))["historique"]!.AsArray().Select(t => t!.Texte("ancienTexte")));
    }

    [FactIntegration]
    public async Task L_historique_d_avant_la_mise_en_service_est_lu_et_les_traces_deviennent_des_messages_systeme()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var ing = await CompteAsync(Roles.Ingenieur);
        string fil = $"/api/projets/{pid}/remarques";
        await Dir.PostOk(fil, new { texte = "Avant la mise en service" });
        await Dir.PostOk(fil, new { texte = "Étape 1 « Plans d'exécution » forcée sur APT-2026-00001-01A. Motif : plans reçus" });
        await Dir.PostOk(fil, new { texte = "Projet réaffecté à une autre équipe ?" });
        await Bd.SqlAsync("UPDATE projets.remarques SET \"CreatedAt\" = now() - interval '400 days' WHERE \"ProjetId\" = @id", pid);
        Assert.Equal(0, NonLus(await ing.GetOk($"/api/messagerie/{pid}")));
        // Reprise des traces : reconnues à leur texte exact, pas au premier mot.
        await Bd.SqlAsync(MessagerieEtRemarquesDalles.MarquerTraces + " SELECT @id;", pid);
        Assert.Equal(1, await Bd.EntierAsync("SELECT count(*) FROM projets.remarques WHERE \"ProjetId\" = @id AND \"Systeme\"", pid));

        // Une trace écrite aujourd'hui est un message système : non lue pour les autres, ni modifiable ni supprimable, même par son auteur.
        await Dir.PostOk($"/api/projets/{pid}/forcer-demarrage", new { motif = "Bon de commande" });
        var trace = (await Dir.GetOk(fil)).AsArray().First(x => x!["texte"]!.GetValue<string>().StartsWith("Démarrage"))!;
        Assert.True(trace["systeme"]!.GetValue<bool>());
        Assert.False(trace["mienne"]!.GetValue<bool>());
        Assert.Equal(1, NonLus(await ing.GetOk($"/api/messagerie/{pid}")));
        await Session.Verifier(await Dir.PutAsync($"{fil}/{trace.Id()}", new { texte = "x" }), HttpStatusCode.Conflict, "trace modifiée");
        await Session.Verifier(await Dir.DeleteAsync($"{fil}/{trace.Id()}"), HttpStatusCode.Conflict, "trace supprimée");
    }

    [FactIntegration]
    public async Task Une_remarque_de_dalle_s_ajoute_par_le_directeur_le_chef_de_projet_et_l_ingenieur_en_chef_et_se_lit_selon_le_niveau()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        var cp = await CompteAsync(Roles.ChefProjet);
        var ic = await CompteAsync(Roles.IngenieurChef);
        var ing = await CompteAsync(Roles.Ingenieur);
        var des = await CompteAsync(Roles.Dessinateur);
        string ajout = $"/api/projets/{pid}/dalles/{dalle}/remarques";
        string Lire(string niveau) => $"/api/projets/{pid}/remarques-dalles?niveau={niveau}";
        object R(string niveau) => new { niveau, texte = $"Remarque {niveau}" };

        foreach (var n in new[] { "devis", "pre_execution", "execution" })
        {
            await cp.PostOk(ajout, R(n));
            await ic.PostOk(ajout, R(n));
            await Dir.PostOk(ajout, R(n));
            foreach (var s in new[] { ing, des }) await Session.Verifier(await s.PostAsync(ajout, R(n)), HttpStatusCode.Forbidden, $"ajout {n} refusé");
            var lues = await ing.GetOk(Lire(n));
            Assert.Equal(3, lues["remarques"]!.AsArray().Count);
            Assert.False(lues["peutAjouter"]!.GetValue<bool>());
            Assert.All(lues["remarques"]!.AsArray(), r => Assert.Equal($"Remarque {n}", r!.Texte("texte")));
        }
        Assert.True((await cp.GetOk(Lire("devis")))["peutAjouter"]!.GetValue<bool>());
        // Le dessinateur lit l'exécution, ni le devis ni la pré-exécution.
        Assert.Equal(3, (await des.GetOk(Lire("execution")))["remarques"]!.AsArray().Count);
        await Session.Verifier(await des.GetAsync(Lire("devis")), HttpStatusCode.Forbidden, "devis lu par un dessinateur");
        await Session.Verifier(await des.GetAsync(Lire("pre_execution")), HttpStatusCode.Forbidden, "pré-exécution lue par un dessinateur");
        await Session.Verifier(await cp.PostAsync(ajout, new { niveau = "chantier", texte = "x" }), HttpStatusCode.Conflict, "niveau inconnu");
        await Session.Verifier(await cp.PostAsync(ajout, new { niveau = "devis", texte = " " }), HttpStatusCode.Conflict, "texte vide");
        // La dalle commentée se supprime normalement, ses remarques avec elle (décidé le 2026-12-22).
        await Session.Verifier(await cp.DeleteAsync($"/api/projets/{pid}/dalles/{dalle}"), HttpStatusCode.NoContent, "dalle avec remarques");
        Assert.Equal(0, await Bd.EntierAsync("SELECT count(*) FROM projets.remarques_dalles WHERE \"DalleId\" = @id", dalle));
    }

    [FactIntegration]
    public async Task Un_compte_d_une_autre_societe_n_ouvre_ni_la_messagerie_ni_les_remarques_de_dalle()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        await Dir.PostOk($"/api/projets/{pid}/remarques", new { texte = "Réservé à Africa PT" });
        var cp = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ChefProjet, "BBR"));
        foreach (var chemin in new[] { $"/api/messagerie/{pid}", $"/api/projets/{pid}/remarques", $"/api/projets/{pid}/remarques-dalles?niveau=execution" })
        {
            var r = await cp.GetAsync(chemin);
            await Session.Verifier(r, HttpStatusCode.Forbidden, chemin);
            Assert.Equal(RefusEntite.MessageProjet("APT", "BBR"), await Session.Message(r));
        }
        await Session.Verifier(await cp.PostAsync($"/api/messagerie/{pid}/lu"), HttpStatusCode.Forbidden, "lecture marquée sur un projet APT");
        await Session.Verifier(await cp.PostAsync($"/api/projets/{pid}/dalles/{dalle}/remarques", new { niveau = "execution", texte = "x" }), HttpStatusCode.Forbidden, "remarque sur une dalle APT");
        Assert.Equal(0, await Bd.EntierAsync("SELECT count(*) FROM projets.lectures_remarques WHERE \"ProjetId\" = @id", pid));
    }

    [FactIntegration]
    public async Task Une_etape_de_zone_forcee_laisse_un_message_systeme_dans_un_projet_d_une_autre_activite()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "BBR", "dalles_alveolees")).Id();
        await Prep.DalleAsync(pid);
        var zone = (await Dir.GetOk($"/api/projets/{pid}/suivi-activite"))["zones"]![0]!;
        var etape = zone["etapes"]!.AsArray().First(e => e!["courante"]!.GetValue<bool>())!["etapeZoneId"]!.GetValue<Guid>();
        await Dir.PostOk($"/api/projets/{pid}/suivi-activite/{etape}/forcer", new { motif = "Étude reçue" });
        await Dir.PostOk($"/api/projets/{pid}/suivi-activite/{etape}/defaire", new { motif = "Erreur" });
        var fil = (await Dir.GetOk($"/api/projets/{pid}/remarques")).AsArray();
        Assert.Equal(2, fil.Count);
        Assert.All(fil, m => Assert.True(m!["systeme"]!.GetValue<bool>()));
        // Les mêmes traces écrites avant la colonne, qui citaient la seule référence (jusqu'au 2026-12-25), sont reconnues par la reprise.
        await Bd.SqlAsync("UPDATE projets.remarques SET \"Systeme\" = false, \"Texte\" = regexp_replace(\"Texte\", ' sur [^()]+ \\(([A-Z]+-[^)]+)\\)', ' sur \\1') WHERE \"ProjetId\" = @id", pid);
        await Bd.SqlAsync(MessagerieEtRemarquesDalles.MarquerTraces + " SELECT @id;", pid);
        Assert.Equal(2, await Bd.EntierAsync("SELECT count(*) FROM projets.remarques WHERE \"ProjetId\" = @id AND \"Systeme\"", pid));
    }
}
