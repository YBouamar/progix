using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Dessinateur en chef (2026-12-24) : sa liste de projets et ses avis suivent les plans d'exécution, jusqu'à la réponse du bureau de contrôle.</summary>
public class DessinateurChefTests(BaseDeTest bd) : TestIntegration(bd)
{
    private async Task<(Session S, Guid Id)> CompteAsync(string role)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
        return (s, (await s.GetOk("/api/auth/me")).Id());
    }

    private static async Task<List<JsonNode>> AvisAsync(Session s, string source, Guid pid) =>
        (await s.GetOk($"/api/notifications/{source}"))["items"]!.AsArray().Where(a => a!.Texte("lien").Contains(pid.ToString())).Select(a => a!).ToList();
    private static async Task<bool> RecuAsync(Session s, Guid pid, string contient, string source = "etapes") => (await AvisAsync(s, source, pid)).Any(a => a.Texte("texte").Contains(contient));

    [FactIntegration]
    public async Task La_liste_ne_montre_que_les_projets_qui_attendent_des_plans_ou_le_bureau_de_controle()
    {
        var client = await Prep.ClientAsync();
        var (chef, _) = await CompteAsync(Roles.DessinateurChef);
        var noms = new Dictionary<string, Guid>();
        async Task<Guid> Projet(string nom, int faites = 0)
        {
            var pid = noms[nom] = (await Prep.ProjetAsync(client, "APT")).Id();
            var d = await Prep.DalleAsync(pid);
            if (faites > 0) await Bd.FixerEtapesAsync(pid, faites);
            return d;
        }
        async Task Valider(string nom, Guid dalle) { await Bd.FichierAsync("dalle", dalle); await Dir.PostOk($"/api/projets/{noms[nom]}/dalles/{dalle}/fichiers/valider"); }
        await Projet("pas prêt");
        noms["sans dalle"] = (await Prep.ProjetAsync(client, "APT")).Id();
        await Valider("plans à faire", await Projet("plans à faire"));
        await Projet("au bureau", 1);
        await Projet("chantier", 2);
        await chef.PostOk($"/api/execution/{await Projet("commencé")}/dossiers", new { });
        await Valider("bloqué", await Projet("bloqué"));
        await Dir.PostOk($"/api/projets/{noms["bloqué"]}/bloquer", new { motif = "x" });
        await Valider("supprimé", await Projet("supprimé"));
        await Dir.PostOk($"/api/projets/{noms["supprimé"]}/supprimer", new { motif = "x" });
        // Deux dalles, une seule en attente : le projet reste concerné.
        await Projet("mixte", 5);
        await Valider("mixte", await Prep.DalleAsync(noms["mixte"]));

        async Task<(List<string> Noms, JsonNode Vue)> Liste(Session s, string filtre = "")
        {
            var r = await s.GetOk($"/api/projets?liste=true&pageSize=100{filtre}");
            var ids = r["items"]!.AsArray().Select(p => p!.Id()).ToHashSet();
            return ([.. noms.Where(n => ids.Contains(n.Value)).Select(n => n.Key).Order()], r);
        }
        string[] attendus = [.. new[] { "plans à faire", "au bureau", "commencé", "mixte" }.Order()];
        var (vus, vue) = await Liste(chef);
        Assert.Equal(attendus, vus);
        Assert.True(vue["limiteAuxPlans"]!.GetValue<bool>());
        // Les compteurs suivent le même filtre.
        Assert.Equal(vue["total"]!.GetValue<int>(), vue["compteurs"]!.AsArray().Sum(c => c!["nb"]!.GetValue<int>()));
        Assert.Empty((await Liste(chef, "&supprimes=true")).Noms);

        // Filtre de la liste, pas une interdiction : la recherche et l'adresse directe ouvrent tout.
        var code = (await chef.GetOk($"/api/projets/{noms["chantier"]}")).Texte("code");
        Assert.Equal(noms["chantier"], (await chef.GetOk($"/api/projets?q={code}"))["items"]!.AsArray().Single()!.Id());
        // Les autres fonctions ne sont pas concernées.
        foreach (var s in new[] { Dir, (await CompteAsync(Roles.Dessinateur)).S, (await CompteAsync(Roles.ChefProjet)).S })
        {
            (vus, vue) = await Liste(s);
            Assert.Equal(noms.Count - 1, vus.Count);
            Assert.False(vue["limiteAuxPlans"]!.GetValue<bool>());
        }
    }

    /// <summary>Fonctions dynamiques : c'est le réglage qui fait le dessinateur en chef, pas le nom de la fonction. Qui gère aussi les projets garde toute la liste.</summary>
    [FactIntegration]
    public async Task Une_fonction_creee_suit_ses_droits()
    {
        var code = (await Dir.PostOk("/api/fonctions", new { label = $"Adjoint {Preparation.Lettres()}", copieDe = Roles.DessinateurChef })).Texte("code");
        var (adjoint, _) = await CompteAsync(code);
        Assert.True((await adjoint.GetOk("/api/projets?liste=true"))["limiteAuxPlans"]!.GetValue<bool>());
        await Dir.PutOk($"/api/fonctions/{code}", new
        {
            label = $"Adjoint {Preparation.Lettres()}", accesComplet = false, qualites = new[] { Droits.QualiteDessinateur }, seulementAffectations = false, pageArrivee = (string?)null,
            niveaux = new Dictionary<string, int> { [Droits.Projets] = Droits.Modification, [Droits.ProjetsFiche] = Droits.Modification, [Droits.Execution] = Droits.Modification, [Droits.ExecutionAffectation] = Droits.Autorise },
        });
        Assert.False((await adjoint.GetOk("/api/projets?liste=true"))["limiteAuxPlans"]!.GetValue<bool>());
    }

    /// <summary>Un dessinateur en chef limité à une société ne reçoit rien de l'autre : ni ligne, ni avis de plans, ni remarque, ni message.</summary>
    [FactIntegration]
    public async Task Limite_a_une_societe_il_ne_suit_que_ses_plans()
    {
        var client = await Prep.ClientAsync();
        var chef = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.DessinateurChef, Entites.Apt));
        var (ingChef, _) = await CompteAsync(Roles.IngenieurChef);
        var (_, desId) = await CompteAsync(Roles.Dessinateur);
        var projets = new Dictionary<string, Guid>();
        foreach (var entite in new[] { Entites.Apt, Entites.Bbr })
        {
            var pid = projets[entite] = (await Prep.ProjetAsync(client, entite)).Id();
            var dalle = await Prep.DalleAsync(pid);
            await Bd.FichierAsync("dalle", dalle);
            await Dir.PostOk($"/api/projets/{pid}/dalles/{dalle}/fichiers/valider");
            await Dir.PostOk($"/api/execution/{dalle}/dessinateurs", new { userId = desId });
            await ingChef.PostOk($"/api/projets/{pid}/dalles/{dalle}/remarques", new { niveau = "execution", texte = "Voir le voile" });
            await Dir.PostOk($"/api/projets/{pid}/remarques", new { texte = "Bonjour" });
        }
        var ids = (await chef.GetOk("/api/projets?liste=true&pageSize=100"))["items"]!.AsArray().Select(p => p!.Id()).ToList();
        Assert.Contains(projets[Entites.Apt], ids);
        Assert.DoesNotContain(projets[Entites.Bbr], ids);
        foreach (var texte in new[] { "prêts pour les plans", "est affecté à l'exécution", "Voir le voile" }) Assert.True(await RecuAsync(chef, projets[Entites.Apt], texte), texte);
        Assert.True(await RecuAsync(chef, projets[Entites.Apt], "Bonjour", "messages"));
        foreach (var source in new[] { "etapes", "messages" }) Assert.Empty(await AvisAsync(chef, source, projets[Entites.Bbr]));
    }

    /// <summary>Autres activités : le projet paraît quand l'étape en cours d'une zone est celle du bureau de dessin (« Plans d'exécution » au départ).</summary>
    [FactIntegration]
    public async Task Un_projet_d_une_autre_activite_parait_a_son_etape_de_plans()
    {
        await Prep.ActiviteSansDocumentsAsync("charpente_beton");
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), Entites.Bbr, "charpente_beton")).Id();
        var zone = await Prep.DalleAsync(pid);
        var (chef, _) = await CompteAsync(Roles.DessinateurChef);
        async Task<bool> Vu() => (await chef.GetOk("/api/projets?liste=true&pageSize=100"))["items"]!.AsArray().Any(p => p!.Id() == pid);
        async Task Faire()
        {
            var z = (await Dir.GetOk($"/api/projets/{pid}/suivi-activite"))["zones"]![0]!;
            var courante = z["etapes"]!.AsArray().First(e => e!["courante"]!.GetValue<bool>())!;
            await Dir.PostOk($"/api/projets/{pid}/suivi-activite/{courante["etapeZoneId"]!.GetValue<Guid>()}/faire", new { remarque = (string?)null });
        }
        Assert.False(await Vu());
        await Faire(); await Faire(); // Étude, puis bureau de contrôle.
        Assert.True(await Vu());
        await Faire(); // Plans d'exécution.
        Assert.False(await Vu());
        // La validation des fichiers et celle des plans restent propres à la post-tension.
        await Bd.FichierAsync("dalle", zone);
        await Session.Verifier(await Dir.PostAsync($"/api/projets/{pid}/dalles/{zone}/fichiers/valider"), System.Net.HttpStatusCode.Conflict, "autre activité");
        await Session.Verifier(await Dir.PostAsync($"/api/projets/{pid}/plans/valider", new { dalles = new[] { new { dalleId = zone } } }), System.Net.HttpStatusCode.Conflict, "autre activité");
    }

    [FactIntegration]
    public async Task Il_recoit_tous_les_avis_des_plans_en_plus_du_dessinateur_et_jamais_les_siens()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        await Prep.DevisValideAsync(pid);
        var bct = (await Dir.PostOk("/api/partenaires", new { type = "bct", exonereTva = false, nature = "autre", raisonSociale = $"BCT {Preparation.Lettres()}", contacts = Array.Empty<object>() })).Id();
        await Dir.PutOk($"/api/projets/{pid}/partenaires/bct", new { partenaireId = bct });
        var (chef, _) = await CompteAsync(Roles.DessinateurChef);
        var (autreChef, _) = await CompteAsync(Roles.DessinateurChef);
        var (des, desId) = await CompteAsync(Roles.Dessinateur);
        var (horsDalle, _) = await CompteAsync(Roles.Dessinateur);
        var (ingChef, _) = await CompteAsync(Roles.IngenieurChef);

        // Projet pas encore aux plans : ni ses messages ni ses remarques.
        await Dir.PostOk($"/api/projets/{pid}/remarques", new { texte = "Premier message" });
        await ingChef.PostOk($"/api/projets/{pid}/dalles/{dalle}/remarques", new { niveau = "execution", texte = "Trop tôt" });
        Assert.Empty(await AvisAsync(chef, "messages", pid));
        Assert.Empty(await AvisAsync(chef, "etapes", pid));

        // Fichiers validés : le projet le concerne, messages et remarques compris ; le dessinateur affecté reçoit la remarque de sa dalle.
        await Bd.FichierAsync("dalle", dalle);
        await Dir.PostOk($"/api/projets/{pid}/dalles/{dalle}/fichiers/valider");
        await chef.PostOk($"/api/execution/{dalle}/dessinateurs", new { userId = desId });
        Assert.True(await RecuAsync(chef, pid, "Premier message", "messages"));
        foreach (var s in new[] { chef, des }) Assert.True(await RecuAsync(s, pid, "Trop tôt"));
        // Une remarque de devis ou de pré-exécution suit l'accès aux devis, que le bureau de dessin n'a pas.
        foreach (var niveau in new[] { "devis", "pre_execution" }) await ingChef.PostOk($"/api/projets/{pid}/dalles/{dalle}/remarques", new { niveau, texte = "Prix à revoir" });
        foreach (var s in new[] { chef, des, horsDalle, ingChef }) Assert.False(await RecuAsync(s, pid, "Prix à revoir"));
        Assert.False(await RecuAsync(ingChef, pid, "Trop tôt"));
        // Message lu : l'avis s'éteint ; son propre message ne le prévient pas.
        await chef.PostOk($"/api/messagerie/{pid}/lu", new { });
        await chef.PostOk($"/api/projets/{pid}/remarques", new { texte = "Bien reçu" });
        Assert.Empty(await AvisAsync(chef, "messages", pid));
        Assert.True(await RecuAsync(autreChef, pid, "Bien reçu", "messages"));

        // Affectation : l'autre dessinateur en chef, pas celui qui affecte.
        Assert.True(await RecuAsync(autreChef, pid, "est affecté à l'exécution"));
        Assert.False(await RecuAsync(chef, pid, "est affecté à l'exécution"));

        // Dossier terminé, rouvert, étape 1.
        var v = (await des.PostOk($"/api/execution/{dalle}/dossiers", new { }))["dossiers"]![0]!.Id();
        foreach (var c in new[] { "plan", "modele" }) await Bd.FichierAsync("plan_execution", v, c);
        await des.PostOk($"/api/execution/dossiers/{v}/terminer");
        Assert.True(await RecuAsync(chef, pid, "Dossier de plans A terminé"));
        Assert.False(await RecuAsync(des, pid, "Dossier de plans A terminé"));
        await autreChef.PostOk($"/api/execution/dossiers/{v}/rouvrir");
        foreach (var s in new[] { chef, des }) Assert.True(await RecuAsync(s, pid, "rouvert : à reprendre"));
        Assert.False(await RecuAsync(autreChef, pid, "rouvert : à reprendre"));
        await des.PostOk($"/api/projets/{pid}/dalles/{dalle}/etapes/1/realiser", new { });
        Assert.True(await RecuAsync(chef, pid, "Plans d'exécution terminés"));
        Assert.False(await RecuAsync(chef, pid, "Dossier de plans A terminé"));

        // Envoi puis réponse favorable.
        await Dir.PostOk($"/api/projets/{pid}/plans/valider", new { dalles = new[] { new { dalleId = dalle } } });
        Assert.True(await RecuAsync(chef, pid, "bons pour envoi"));
        var b = (await des.PostOk($"/api/projets/{pid}/bordereau-bct", new
        {
            type = "bordereau_bct", dateCourrier = Preparation.Aujourdhui, lieu = "", objet = "", entreprise = "", modification = false, lignes = new[] { new { dalleId = dalle, numeroPlan = "", designation = "", nombre = 1 } },
        })).Id();
        await des.PostOk($"/api/projets/{pid}/bordereau-bct/{b}/signer");
        await des.PostOk($"/api/projets/{pid}/envois-bct", new { bordereauId = b, date = Preparation.Aujourdhui });
        Assert.True(await RecuAsync(chef, pid, "envoyés au bureau de contrôle"));
        Assert.False(await RecuAsync(des, pid, "envoyés au bureau de contrôle"));
        var e = (await des.GetOk($"/api/projets/{pid}/execution"))["dalles"]![0]!["bct"]!["attente"]!["envoiId"]!.GetValue<Guid>();
        await Dir.PostOk($"/api/projets/{pid}/envois-bct/reponse", new { rapportId = await Bd.FichierAsync("rapport_bct", e), date = Preparation.Aujourdhui, resultats = new[] { new { envoiId = e, valide = true } } });
        foreach (var s in new[] { chef, des }) Assert.True(await RecuAsync(s, pid, "validés par le bureau de contrôle"));
        Assert.Empty(await AvisAsync(horsDalle, "etapes", pid));
        // Plans validés : les nouveaux messages du projet ne le concernent plus... sauf qu'il a écrit dans ce fil ; l'autre, non.
        await Dir.PostOk($"/api/projets/{pid}/remarques", new { texte = "Coffrage prêt" });
        Assert.False(await RecuAsync(autreChef, pid, "Coffrage prêt", "messages"));
    }

    [FactIntegration]
    public async Task Un_refus_du_bureau_de_controle_le_previent_sans_affectation()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        var (chef, _) = await CompteAsync(Roles.DessinateurChef);
        await Bd.FixerEtapesAsync(pid, 1);
        await Bd.SqlAsync("INSERT INTO projets.envois_bct (\"Id\", \"DalleId\", \"Numero\", \"Lettre\", \"EnvoyeLe\", \"DeclarePar\", \"Repris\", \"Reponse\", \"Motif\", \"ReponsePar\", \"ReponseSaisieLe\", \"CreatedAt\") "
            + "VALUES (gen_random_uuid(), @id, 1, 'A', now(), 'Dessinateur', false, 'non_valide', 'Enrobage', 'Ingénieur', now(), now())", dalle);
        Assert.True(await RecuAsync(chef, pid, "Enrobage"));
    }
}
