using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Projets.Infrastructure.Migrations;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Circuit du bureau de contrôle (décidé le 2026-12-22) : bordereau, envoi déclaré, réponse avec rapport, autant de fois que nécessaire.</summary>
public class CircuitBctTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static DateOnly Jour => HeureMaroc.Aujourdhui;

    private async Task<(Session Session, Guid Id)> CompteAsync(string role)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
        return (s, (await s.GetOk("/api/auth/me")).Id());
    }

    /// <summary>Projet en étude, avec son bureau de contrôle et des dalles.</summary>
    private async Task<(Guid Projet, List<Guid> Dalles)> ProjetAsync(int dalles = 1)
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var ids = new List<Guid>();
        for (var i = 0; i < dalles; i++) ids.Add(await Prep.DalleAsync(pid));
        await Prep.DevisValideAsync(pid);
        var bct = (await Dir.PostOk("/api/partenaires", new { type = "bct", exonereTva = false, nature = "autre", raisonSociale = $"Bureau de contrôle {Preparation.Lettres()}", contacts = Array.Empty<object>() })).Id();
        await Dir.PutOk($"/api/projets/{pid}/partenaires/bct", new { partenaireId = bct });
        return (pid, ids);
    }

    /// <summary>Dossier de plans ouvert avec son plan et son modèle, par la personne donnée.</summary>
    private async Task<Guid> PlansAsync(Session s, Guid dalle)
    {
        var v = (await s.PostOk($"/api/execution/{dalle}/dossiers", new { commentaire = "" }))["dossiers"]!.AsArray()[0]!.Id();
        await Bd.FichierAsync("plan_execution", v, "plan");
        await Bd.FichierAsync("plan_execution", v, "modele");
        return v;
    }

    private static object Corps(params Guid[] dalles) => new
    {
        type = "bordereau_bct", dateCourrier = Jour, lieu = "Casablanca", objet = "Plans", entreprise = "", modification = false,
        lignes = dalles.Select(d => new { dalleId = d, numeroPlan = "", designation = "", nombre = 3 }).ToArray(),
    };

    private static async Task<Guid> BordereauAsync(Session s, Guid pid, params Guid[] dalles)
    {
        var c = (await s.PostOk($"/api/projets/{pid}/bordereau-bct", Corps(dalles))).Id();
        await s.PostOk($"/api/projets/{pid}/bordereau-bct/{c}/signer");
        return c;
    }

    private static Task<HttpResponseMessage> EnvoyerAsync(Session s, Guid pid, Guid bordereau, DateOnly? date = null) =>
        s.PostAsync($"/api/projets/{pid}/envois-bct", new { bordereauId = bordereau, date = date ?? Jour });

    /// <summary>Plans approuvés (2026-12-31) puis déclarés bons pour envoi (2026-12-24), ici par le directeur.</summary>
    private async Task<JsonNode> BonsAsync(Guid pid, params Guid[] dalles)
    {
        var corps = new { dalles = dalles.Select(d => new { dalleId = d }) };
        await Dir.PostOk($"/api/projets/{pid}/plans/approuver", corps);
        return await Dir.PostOk($"/api/projets/{pid}/plans/valider", corps);
    }

    private static Task<HttpResponseMessage> RepondreAsync(Session s, Guid pid, Guid? rapport, params (Guid Envoi, bool Valide, string? Motif)[] r) =>
        s.PostAsync($"/api/projets/{pid}/envois-bct/reponse", new { rapportId = rapport, date = Jour, resultats = r.Select(x => new { envoiId = x.Envoi, valide = x.Valide, motif = x.Motif }) });

    private static async Task<JsonNode> BctAsync(Session s, Guid pid, Guid dalle) =>
        (await s.GetOk($"/api/projets/{pid}/execution"))["dalles"]!.AsArray().First(d => d!["dalleId"]!.GetValue<Guid>() == dalle)!["bct"]!;

    private async Task<int> EtapesAsync(Guid pid, Guid dalle) =>
        (await Dir.GetOk($"/api/projets/{pid}/dalles"))["dalles"]!.AsArray().First(d => d!.Id() == dalle)!["etapesFaites"]!.GetValue<int>();

    private static async Task RefuseAsync(HttpResponseMessage r, HttpStatusCode code, string contient)
    {
        await Session.Verifier(r, code, contient);
        Assert.Contains(contient, await Session.Message(r));
    }

    [FactIntegration]
    public async Task Refus_puis_second_envoi_puis_validation_avec_tout_l_historique()
    {
        var (pid, dalles) = await ProjetAsync();
        var dalle = dalles[0];
        var (des, desId) = await CompteAsync(Roles.Dessinateur);
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        await Dir.PostOk($"/api/execution/{dalle}/dessinateurs", new { userId = desId });
        await Dir.PostOk($"/api/projets/{pid}/equipe", new { fonction = "ingenieur", userId = ingId });
        Assert.Equal("a_generer", (await BctAsync(des, pid, dalle)).Texte("code"));

        // Bordereau : signé avant de servir ; l'étape 1 manque encore de ses plans.
        var b1 = (await des.PostOk($"/api/projets/{pid}/bordereau-bct", Corps(dalle))).Id();
        Assert.Equal("a_signer", (await BctAsync(des, pid, dalle)).Texte("code"));
        await RefuseAsync(await EnvoyerAsync(des, pid, b1), HttpStatusCode.Conflict, "Signez le bordereau");
        await des.PostOk($"/api/projets/{pid}/bordereau-bct/{b1}/signer");
        await RefuseAsync(await EnvoyerAsync(des, pid, b1), HttpStatusCode.Conflict, "Créez une version des plans");
        await PlansAsync(des, dalle);
        Assert.Equal("pret", (await BctAsync(des, pid, dalle)).Texte("code"));
        await RefuseAsync(await EnvoyerAsync(des, pid, b1, Jour.AddDays(1)), HttpStatusCode.Conflict, "futur");
        await RefuseAsync(await EnvoyerAsync(des, pid, b1, Jour.AddDays(-1)), HttpStatusCode.Conflict, "précéder");
        await BonsAsync(pid, dalle);

        // L'étape 2 ne se coche plus, même par le directeur.
        await Session.Verifier(await EnvoyerAsync(des, pid, b1), HttpStatusCode.OK, "envoi");
        Assert.Equal(1, await EtapesAsync(pid, dalle));
        await RefuseAsync(await Dir.PostAsync($"/api/projets/{pid}/dalles/{dalle}/etapes/2/realiser", new { }), HttpStatusCode.Conflict, "ne se coche plus");
        var etape2 = (await Dir.GetOk($"/api/projets/{pid}/dalles/{dalle}/etapes"))["etapes"]!.AsArray()[1]!;
        Assert.Equal((false, true), (etape2["peutRealiser"]!.GetValue<bool>(), etape2["peutForcer"]!.GetValue<bool>()));

        // Un seul envoi en attente ; les plans partis ne bougent plus.
        var v = await BctAsync(des, pid, dalle);
        Assert.Equal(("envoyee", $"Envoyée au BCT le {Jour:dd/MM/yyyy}"), (v.Texte("code"), v.Texte("label")));
        await RefuseAsync(await des.PostAsync($"/api/projets/{pid}/bordereau-bct", Corps(dalle)), HttpStatusCode.Conflict, "attend encore la réponse");
        await RefuseAsync(await EnvoyerAsync(des, pid, b1), HttpStatusCode.Conflict, "attend encore la réponse");
        await RefuseAsync(await des.PostAsync($"/api/execution/{dalle}/dossiers", new { }), HttpStatusCode.Conflict, "sont au bureau de contrôle");
        await RefuseAsync(await Dir.PostAsync($"/api/projets/{pid}/dalles/{dalle}/etapes/1/deverrouiller", new { motif = "x" }), HttpStatusCode.Conflict, "sont au bureau de contrôle");

        // Réponse : rapport et motif obligatoires.
        var e1 = v["attente"]!["envoiId"]!.GetValue<Guid>();
        await RefuseAsync(await RepondreAsync(ing, pid, null, (e1, false, "Enrobage insuffisant")), HttpStatusCode.Conflict, "Joignez le rapport");
        var r1 = await Bd.FichierAsync("rapport_bct", e1);
        await RefuseAsync(await RepondreAsync(ing, pid, r1, (e1, false, null)), HttpStatusCode.Conflict, "motif est obligatoire");
        await Session.Verifier(await RepondreAsync(ing, pid, r1, (e1, false, "Enrobage insuffisant")), HttpStatusCode.OK, "réponse");
        await RefuseAsync(await RepondreAsync(ing, pid, r1, (e1, true, null)), HttpStatusCode.Conflict, "déjà reçu sa réponse");
        Assert.Equal("Non validée (n° 1)", (await BctAsync(des, pid, dalle)).Texte("label"));
        Assert.Equal(1, await EtapesAsync(pid, dalle));
        // Le dessinateur affecté est prévenu ; l'auteur de la réponse ne l'est pas de son propre geste.
        async Task<bool> Prevenu(Session s) => (await s.GetOk("/api/notifications/etapes"))["items"]!.AsArray().Any(x => x!.Texte("genre") == "refus_bct" && x!["dalleId"]!.GetValue<Guid>() == dalle);
        Assert.True(await Prevenu(des));
        Assert.False(await Prevenu(ing));
        // Un bordereau qui a reçu une réponse ne s'annule plus ; la version refusée ne se rouvre pas.
        await RefuseAsync(await Dir.PostAsync($"/api/courriers/{b1}/annuler", new { motif = "x" }), HttpStatusCode.Conflict, "ne s'annule plus");
        var versionA = (await Dir.GetOk($"/api/execution/{dalle}"))["dossiers"]!.AsArray()[0]!.Id();
        await RefuseAsync(await Dir.PostAsync($"/api/execution/dossiers/{versionA}/rouvrir"), HttpStatusCode.Conflict, "ouvrez une modification");

        // Plans repris, nouveau bordereau, nouvel envoi, validés.
        await PlansAsync(des, dalle);
        await BonsAsync(pid, dalle);
        var b2 = await BordereauAsync(des, pid, dalle);
        await Session.Verifier(await EnvoyerAsync(des, pid, b2), HttpStatusCode.OK, "second envoi");
        var e2 = (await BctAsync(des, pid, dalle))["attente"]!["envoiId"]!.GetValue<Guid>();
        await Session.Verifier(await RepondreAsync(des, pid, await Bd.FichierAsync("rapport_bct", e2), (e2, true, null)), HttpStatusCode.OK, "validation");
        Assert.Equal(2, await EtapesAsync(pid, dalle));
        v = await BctAsync(ing, pid, dalle);
        Assert.Equal("validee", v.Texte("code"));
        var envois = v["envois"]!.AsArray();
        Assert.Equal([(2, "B", "valide"), (1, "A", "non_valide")], envois.Select(e => (e!["numero"]!.GetValue<int>(), e.Texte("version"), e.Texte("reponse"))));
        Assert.Equal(("Enrobage insuffisant", r1, b1), (envois[1]!.Texte("motif"), envois[1]!["rapportId"]!.GetValue<Guid>(), envois[1]!["bordereau"]!.Id()));
        await RefuseAsync(await Dir.PostAsync($"/api/projets/{pid}/bordereau-bct", Corps(dalle)), HttpStatusCode.Conflict, "déjà validés");

        // Étape 2 déverrouillée : un nouvel envoi redevient possible, l'historique demeure.
        await Dir.PostOk($"/api/projets/{pid}/dalles/{dalle}/etapes/2/deverrouiller", new { motif = "Plan à reprendre" });
        v = await BctAsync(des, pid, dalle);
        Assert.Equal(("a_generer", 2), (v.Texte("code"), v["envois"]!.AsArray().Count));
        var b3 = await BordereauAsync(des, pid, dalle);
        await RefuseAsync(await EnvoyerAsync(des, pid, b3), HttpStatusCode.Conflict, "revenus du bureau de contrôle");
        await BonsAsync(pid, dalle);
        await Session.Verifier(await EnvoyerAsync(des, pid, b3), HttpStatusCode.OK, "troisième envoi");
        Assert.Equal(3, (await BctAsync(des, pid, dalle))["attente"]!["numero"]!.GetValue<int>());
    }

    [FactIntegration]
    public async Task L_ingenieur_d_execution_valide_ou_renvoie_les_plans_avant_l_envoi()
    {
        var (pid, dalles) = await ProjetAsync();
        var dalle = dalles[0];
        var (des, desId) = await CompteAsync(Roles.Dessinateur);
        var (chef, _) = await CompteAsync(Roles.DessinateurChef);
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (autre, _) = await CompteAsync(Roles.Ingenieur);
        var (cp, _) = await CompteAsync(Roles.ChefProjet);
        var (ra, _) = await CompteAsync(Roles.ResponsableAdministratif);
        await Dir.PostOk($"/api/execution/{dalle}/dessinateurs", new { userId = desId });
        async Task<JsonNode> Plans(Session s) => (await s.GetOk($"/api/projets/{pid}/execution"))["dalles"]![0]!["plans"]!;
        async Task<string?> Avis(Session s, string contient) => (await s.GetOk("/api/notifications/etapes"))["items"]!.AsArray()
            .Where(x => x!["dalleId"]?.GetValue<Guid>() == dalle && x.Texte("texte").Contains(contient)).Select(x => x!.Texte("id")).SingleOrDefault();
        Task<HttpResponseMessage> Valider(Session s, string? cle = null) => s.PostAsync($"/api/projets/{pid}/plans/valider", new { dalles = new[] { new { dalleId = dalle, cle } } });
        Task<HttpResponseMessage> Approuver(Session s) => s.PostAsync($"/api/projets/{pid}/plans/approuver", new { dalles = new[] { new { dalleId = dalle } } });
        Task<HttpResponseMessage> Renvoyer(Session s, string? motif) => s.PostAsync($"/api/projets/{pid}/plans/renvoyer", new { dalleId = dalle, motif });

        await RefuseAsync(await Valider(Dir), HttpStatusCode.Conflict, "Aucune version");
        var v = await PlansAsync(des, dalle);
        var b = await BordereauAsync(des, pid, dalle);
        // Le dessinateur en chef d'abord : ni envoi, ni accord de l'ingénieur avant son approbation, même pour le directeur.
        await RefuseAsync(await EnvoyerAsync(Dir, pid, b), HttpStatusCode.Conflict, "pas approuvés par le dessinateur en chef");
        await RefuseAsync(await Valider(Dir), HttpStatusCode.Conflict, "d'abord être approuvés");
        // Rattaché comme ingénieur d'étude : il peut écrire sur le projet, pas encore approuver les plans.
        await Dir.PutOk($"/api/etudes/projets/{pid}/ingenieur", new { userId = ingId });
        foreach (var s in new[] { des, ing, ra }) await RefuseAsync(await Approuver(s), HttpStatusCode.Forbidden, "le dessinateur en chef, l'ingénieur en chef");
        Assert.NotNull(await Avis(chef, "Plans A prêts"));
        await Session.Verifier(await Renvoyer(chef, "Échelle absente"), HttpStatusCode.OK, "renvoi du dessinateur en chef");
        await RefuseAsync(await EnvoyerAsync(Dir, pid, b), HttpStatusCode.Conflict, "le dessinateur en chef a renvoyé les plans A : Échelle absente");
        Assert.NotNull(await Avis(des, "Échelle absente"));
        await Session.Verifier(await Approuver(chef), HttpStatusCode.OK, "approbation");
        await RefuseAsync(await Approuver(cp), HttpStatusCode.Conflict, "déjà approuvés");
        // Sans ingénieur d'exécution, le refus dit de l'affecter ; il vaut aussi pour le directeur et ne coche rien.
        await RefuseAsync(await EnvoyerAsync(Dir, pid, b), HttpStatusCode.Conflict, "affectez-le");
        Assert.Equal(0, await EtapesAsync(pid, dalle));
        await Dir.PostOk($"/api/projets/{pid}/equipe", new { fonction = "ingenieur", userId = ingId });
        await RefuseAsync(await EnvoyerAsync(des, pid, b), HttpStatusCode.Conflict, "n'a pas déclaré les plans A bons");
        var vue = await Plans(ing);
        Assert.Equal(("a_valider", true, true), (vue.Texte("code"), vue["peutValider"]!.GetValue<bool>(), vue["peutRenvoyer"]!.GetValue<bool>()));
        // Un autre ingénieur est arrêté avant : ce n'est pas son projet.
        await RefuseAsync(await Valider(autre), HttpStatusCode.Forbidden, PerimetreIngenieur.Refus);
        foreach (var s in new[] { des, chef, ra })
        {
            Assert.False((await Plans(s))["peutApprouver"]!.GetValue<bool>());
            await RefuseAsync(await Valider(s), HttpStatusCode.Forbidden, "l'ingénieur d'exécution du projet");
            Assert.False((await Plans(s))["peutValider"]!.GetValue<bool>());
        }
        Assert.NotNull(await Avis(ing, "Plans A approuvés"));
        Assert.Null(await Avis(autre, "approuvés"));

        // Renvoyés : motif obligatoire, dossier terminé rouvert, bureau de dessin prévenu.
        await des.PostOk($"/api/execution/dossiers/{v}/terminer");
        await RefuseAsync(await Renvoyer(ing, " "), HttpStatusCode.Conflict, "pourquoi");
        await Session.Verifier(await Renvoyer(ing, "Cotes manquantes"), HttpStatusCode.OK, "renvoi");
        await RefuseAsync(await EnvoyerAsync(des, pid, b), HttpStatusCode.Conflict, "Cotes manquantes");
        Assert.Equal("en_cours", (await des.GetOk($"/api/execution/{dalle}"))["dossiers"]![0]!.Texte("etat"));
        foreach (var s in new[] { des, chef }) Assert.NotNull(await Avis(s, "Cotes manquantes"));
        Assert.Null(await Avis(ing, "approuvés"));

        // Fichier ajouté : à approuver, ici par l'ingénieur en chef, et à valider de nouveau ; ce que l'ingénieur avait sous les yeux n'est plus à jour.
        var cle = (await Plans(ing)).Texte("cle");
        var annexe = await Bd.FichierAsync("plan_execution", v, "autre");
        Assert.NotNull(await Avis(chef, "Plans A prêts"));
        Assert.Null(await Avis(ing, "approuvés"));
        await Session.Verifier(await Approuver((await CompteAsync(Roles.IngenieurChef)).Session), HttpStatusCode.OK, "ingénieur en chef");
        Assert.NotNull(await Avis(ing, "Plans A approuvés"));
        await RefuseAsync(await Valider(ing, cle), HttpStatusCode.Conflict, "viennent de changer");
        await Session.Verifier(await Valider(ing, (await Plans(ing)).Texte("cle")), HttpStatusCode.OK, "validation");
        foreach (var s in new[] { des, chef, ra }) Assert.NotNull(await Avis(s, "bons pour envoi"));
        foreach (var s in new[] { Dir, cp, ing }) Assert.Null(await Avis(s, "bons pour envoi"));

        // Un fichier retiré après l'accord : l'envoi est de nouveau refusé, jusqu'à la validation du chef de projet.
        await Bd.SqlAsync("UPDATE fichiers.fichiers SET \"Supprime\" = true WHERE \"Id\" = @id", annexe);
        await RefuseAsync(await EnvoyerAsync(des, pid, b), HttpStatusCode.Conflict, "ont changé");
        await RefuseAsync(await Valider(cp), HttpStatusCode.Conflict, "d'abord être approuvés");
        await Session.Verifier(await Approuver(cp), HttpStatusCode.OK, "approbation du chef de projet");
        await Session.Verifier(await Valider(cp), HttpStatusCode.OK, "chef de projet");
        await Session.Verifier(await EnvoyerAsync(des, pid, b), HttpStatusCode.OK, "envoi");
        await RefuseAsync(await Valider(ing), HttpStatusCode.Conflict, "déjà partis");
        var avis = (await Plans(ing))["avis"]!.AsArray();
        Assert.Equal(["ingenieur True", "dessin True", "ingenieur True", "dessin True", "ingenieur False", "dessin True", "dessin False"], avis.Select(a => $"{a!.Texte("niveau")} {a!["bons"]!.GetValue<bool>()}"));

        // Réponse défavorable : la version A ne vaut plus, la MODIF repart de zéro.
        var e = (await BctAsync(des, pid, dalle))["attente"]!["envoiId"]!.GetValue<Guid>();
        await Session.Verifier(await RepondreAsync(des, pid, await Bd.FichierAsync("rapport_bct", e), (e, false, "Enrobage")), HttpStatusCode.OK, "refus");
        Assert.Equal("refuses_bct", (await Plans(ing)).Texte("code"));
        Assert.Null(await Avis(ing, "approuvés"));
        await PlansAsync(des, dalle);
        var b2 = await BordereauAsync(des, pid, dalle);
        await RefuseAsync(await EnvoyerAsync(des, pid, b2), HttpStatusCode.Conflict, "les plans B ne sont pas approuvés");
        Assert.NotNull(await Avis(chef, "Plans B prêts"));
        await Session.Verifier(await Approuver(chef), HttpStatusCode.OK, "approbation de B");
        await RefuseAsync(await EnvoyerAsync(des, pid, b2), HttpStatusCode.Conflict, "les plans B bons");
        Assert.NotNull(await Avis(ing, "Plans B approuvés"));
    }

    [FactIntegration]
    public async Task Forcer_l_etape_2_demande_le_rapport_du_bureau_de_controle()
    {
        var (pid, dalles) = await ProjetAsync();
        var dalle = dalles[0];
        Task<HttpResponseMessage> Forcer(int n, object corps) => Dir.PostAsync($"/api/projets/{pid}/dalles/{dalle}/etapes/{n}/forcer", corps);
        await Session.Verifier(await Forcer(1, new { motif = "Plans déjà faits" }), HttpStatusCode.OK, "étape 1, sans rapport");
        await RefuseAsync(await Forcer(2, new { motif = "Accord oral" }), HttpStatusCode.Conflict, "Joignez le rapport du bureau de contrôle");
        await RefuseAsync(await Forcer(2, new { motif = "Accord oral", rapportId = Guid.NewGuid() }), HttpStatusCode.Conflict, "Joignez le rapport");
        // Un fichier de la dalle qui n'est pas ce rapport ne compte pas.
        await RefuseAsync(await Forcer(2, new { motif = "Accord oral", rapportId = await Bd.FichierAsync("dalle", dalle) }), HttpStatusCode.Conflict, "Joignez le rapport");
        Assert.Equal(1, await EtapesAsync(pid, dalle));
        var rapport = await Bd.FichierAsync("rapport_bct_forcage", dalle);
        await RefuseAsync(await Forcer(2, new { motif = " ", rapportId = rapport }), HttpStatusCode.Conflict, "motif est obligatoire");
        await Session.Verifier(await Forcer(2, new { motif = "Rapport reçu par courriel", rapportId = rapport }), HttpStatusCode.OK, "forçage avec rapport");
        var etape = (await Dir.GetOk($"/api/projets/{pid}/dalles/{dalle}/etapes"))["etapes"]![1]!;
        Assert.Equal((true, rapport), (etape["forcee"]!.GetValue<bool>(), etape["rapportId"]!.GetValue<Guid>()));
        Assert.Equal(2, await EtapesAsync(pid, dalle));
    }

    [FactIntegration]
    public async Task Le_bordereau_revient_au_dessinateur_affecte_et_aux_quatre_fonctions_pour_chaque_dalle()
    {
        var (pid, dalles) = await ProjetAsync(2);
        var (affecte, id) = await CompteAsync(Roles.Dessinateur);
        var (autre, _) = await CompteAsync(Roles.Dessinateur);
        await Dir.PostOk($"/api/execution/{dalles[0]}/dessinateurs", new { userId = id });
        string route = $"/api/projets/{pid}/bordereau-bct", courriers = $"/api/projets/{pid}/courriers";

        await Session.Verifier(await affecte.PostAsync(route, Corps(dalles[0])), HttpStatusCode.OK, "dessinateur affecté");
        await RefuseAsync(await affecte.PostAsync(route, Corps([.. dalles])), HttpStatusCode.Forbidden, "dessinateur affecté à la dalle");
        await RefuseAsync(await autre.PostAsync(route, Corps(dalles[0])), HttpStatusCode.Forbidden, "dessinateur affecté à la dalle");
        var vue = await autre.GetOk(route);
        Assert.All(vue["preparation"]!["dalles"]!.AsArray(), d => Assert.False(d!["bordereauBct"]!.GetValue<bool>()));
        var c = vue["bordereaux"]!.AsArray().Single()!;
        Assert.False(c["peutSigner"]!.GetValue<bool>());
        await Session.Verifier(await autre.PostAsync($"{route}/{c["courrier"]!.Id()}/signer"), HttpStatusCode.Forbidden, "signature par un non affecté");

        foreach (var role in new[] { Roles.DessinateurChef, Roles.ChefProjet, Roles.ResponsableAdministratif })
            await Session.Verifier(await (await CompteAsync(role)).Session.PostAsync(route, Corps([.. dalles])), HttpStatusCode.OK, role);
        await Session.Verifier(await Dir.PostAsync(courriers, Corps([.. dalles])), HttpStatusCode.OK, "directeur, écran Courriers");
        // Ingénieurs et administrateur : plus de bordereau au bureau de contrôle, mais toujours au bureau d'études.
        var bet = (await Dir.PostOk("/api/partenaires", new { type = "bet", exonereTva = false, nature = "autre", raisonSociale = $"BET {Preparation.Lettres()}", contacts = Array.Empty<object>() })).Id();
        await Dir.PutOk($"/api/projets/{pid}/partenaires/bet", new { partenaireId = bet });
        foreach (var role in new[] { Roles.IngenieurChef, Roles.Ingenieur, Roles.Administrateur })
        {
            var (s, sid) = await CompteAsync(role);
            if (role == Roles.Ingenieur) await Dir.PutOk($"/api/etudes/projets/{pid}/ingenieur", new { userId = sid });
            await RefuseAsync(await s.PostAsync(courriers, Corps(dalles[0])), HttpStatusCode.Forbidden, "dessinateur affecté à la dalle");
            var types = (await s.GetOk(courriers))["types"]!.AsArray().Select(t => t!.Texte("code")).ToList();
            Assert.DoesNotContain("bordereau_bct", types);
            Assert.Contains("bordereau_bet", types);
            await Session.Verifier(await s.PostAsync(courriers, new
            {
                type = "bordereau_bet", dateCourrier = Jour, lieu = "", objet = "", entreprise = "", modification = false, lignes = new[] { new { dalleId = dalles[0], numeroPlan = "", designation = "", nombre = 1 } },
            }), HttpStatusCode.OK, $"bordereau au BET par {role}");
        }
        await Session.Verifier(await (await CompteAsync(Roles.ResponsableLogistique)).Session.GetAsync(route), HttpStatusCode.Forbidden, "autre fonction");
        // Affectation retirée : le droit tombe avec elle.
        await Dir.PostOk($"/api/execution/{dalles[0]}/dessinateurs/{id}/retirer");
        await Session.Verifier(await affecte.PostAsync(route, Corps(dalles[0])), HttpStatusCode.Forbidden, "affectation retirée");
    }

    [FactIntegration]
    public async Task Un_bordereau_de_plusieurs_dalles_donne_un_envoi_chacune_et_une_reponse_commune_dalle_par_dalle()
    {
        var (pid, dalles) = await ProjetAsync(2);
        var (chef, chefId) = await CompteAsync(Roles.DessinateurChef);
        foreach (var d in dalles) await chef.PostOk($"/api/execution/{d}/dessinateurs", new { userId = chefId });
        await PlansAsync(chef, dalles[0]);
        var b = await BordereauAsync(chef, pid, [.. dalles]);
        // Toutes ou aucune : la seconde n'a pas ses plans.
        await RefuseAsync(await EnvoyerAsync(chef, pid, b), HttpStatusCode.Conflict, "Créez une version");
        Assert.Equal(0, await EtapesAsync(pid, dalles[0]));
        await PlansAsync(chef, dalles[1]);
        // L'ingénieur en valide plusieurs d'un coup ; une seule dalle non validée retient tout l'envoi.
        await BonsAsync(pid, dalles[0]);
        await RefuseAsync(await EnvoyerAsync(chef, pid, b), HttpStatusCode.Conflict, "les plans A ne sont pas approuvés");
        await RefuseAsync(await Dir.PostAsync($"/api/projets/{pid}/plans/valider", new { dalles = dalles.Select(d => new { dalleId = d }) }), HttpStatusCode.Conflict, "déjà déclarés bons");
        await BonsAsync(pid, dalles[1]);
        await Session.Verifier(await EnvoyerAsync(chef, pid, b), HttpStatusCode.OK, "envoi des deux");

        var attente = (await BctAsync(chef, pid, dalles[0]))["attente"]!;
        var (e1, e2) = (attente["envoiId"]!.GetValue<Guid>(), attente["autres"]!.AsArray().Single()!["envoiId"]!.GetValue<Guid>());
        var rapport = await Bd.FichierAsync("rapport_bct", e1);
        await Session.Verifier(await RepondreAsync(chef, pid, rapport, (e1, true, null), (e2, false, "Ferraillage à revoir")), HttpStatusCode.OK, "réponse commune");
        Assert.Equal((2, 1), (await EtapesAsync(pid, dalles[0]), await EtapesAsync(pid, dalles[1])));
        var second = (await BctAsync(chef, pid, dalles[1]))["envois"]!.AsArray().Single()!;
        Assert.Equal((rapport, "Ferraillage à revoir"), (second["rapportId"]!.GetValue<Guid>(), second.Texte("motif")));
    }

    [FactIntegration]
    public async Task Annuler_le_bordereau_ou_l_envoi_rend_la_dalle_a_envoyer()
    {
        var (pid, dalles) = await ProjetAsync();
        await Dir.PostOk($"/api/execution/{dalles[0]}/dessinateurs", new { userId = (await CompteAsync(Roles.Dessinateur)).Id });
        await PlansAsync(Dir, dalles[0]);
        await BonsAsync(pid, dalles[0]);
        var b = await BordereauAsync(Dir, pid, dalles[0]);
        await Session.Verifier(await EnvoyerAsync(Dir, pid, b), HttpStatusCode.OK, "envoi");
        var e = (await BctAsync(Dir, pid, dalles[0]))["attente"]!["envoiId"]!.GetValue<Guid>();
        await Session.Verifier(await (await CompteAsync(Roles.Ingenieur)).Session.PostAsync($"/api/projets/{pid}/envois-bct/{e}/annuler", new { motif = "x" }), HttpStatusCode.Forbidden, "annulation par un ingénieur");
        await RefuseAsync(await Dir.PostAsync($"/api/projets/{pid}/envois-bct/{e}/annuler", new { motif = "" }), HttpStatusCode.Conflict, "motif");
        await Dir.PostOk($"/api/projets/{pid}/envois-bct/{e}/annuler", new { motif = "Déclaré trop tôt" });
        Assert.Equal("pret", (await BctAsync(Dir, pid, dalles[0])).Texte("code"));
        // Le même bordereau repart, puis il est annulé : son envoi tombe avec lui.
        await Session.Verifier(await EnvoyerAsync(Dir, pid, b), HttpStatusCode.OK, "envoi à nouveau");
        await Dir.PostOk($"/api/courriers/{b}/annuler", new { motif = "Erreur de plan" });
        var v = await BctAsync(Dir, pid, dalles[0]);
        Assert.Equal("a_generer", v.Texte("code"));
        Assert.Contains("Erreur de plan", v["envois"]![0]!.Texte("annuleMotif"));
        // Le rapport est un PDF ou une image.
        await Session.Verifier(await EnvoyerAsync(Dir, pid, await BordereauAsync(Dir, pid, dalles[0])), HttpStatusCode.OK, "envoi n° 3");
        e = (await BctAsync(Dir, pid, dalles[0]))["attente"]!["envoiId"]!.GetValue<Guid>();
        await RefuseAsync(await Dir.PostAsync("/api/fichiers/envois", new { contexte = "rapport_bct", cibleId = e, nom = "rapport.docx", taille = 10, contentType = "application/msword" }), HttpStatusCode.Conflict, "PDF ou une image");
    }

    [FactIntegration]
    public async Task Reprise_des_dates_d_envoi_notees_avant_le_circuit()
    {
        var (pid, dalles) = await ProjetAsync(4);
        var chef = (await CompteAsync(Roles.DessinateurChef)).Session;
        foreach (var d in dalles) await PlansAsync(chef, d);
        async Task Noter(Guid d) => await Bd.SqlAsync("UPDATE projets.versions_plans SET \"EnvoyeLe\" = '2026-12-01', \"Etat\" = 'termine', \"TermineLe\" = '2026-12-01', \"TerminePar\" = 'Ancien' WHERE \"DalleId\" = @id", d);
        foreach (var d in dalles.Take(3)) await Noter(d);
        // Première dalle en attente ; deuxième déjà validée ; troisième reprise en B depuis ; quatrième jamais envoyée.
        await Bd.SqlAsync("UPDATE projets.dalles SET \"EtapesFaites\" = 2 WHERE \"Id\" = @id", dalles[1]);
        await Bd.SqlAsync("INSERT INTO projets.etapes (\"Id\", \"DalleId\", \"Numero\", \"FaitPar\", \"FaitLe\", \"CreatedAt\") VALUES (gen_random_uuid(), @id, 2, 'Ingénieur', '2026-12-10', now())", dalles[1]);
        await PlansAsync(chef, dalles[2]);

        for (var i = 0; i < 2; i++) await Bd.SqlAsync(EnvoisBureauControle.Reprise + " SELECT @id;", pid); // Rejouable.
        var v = await BctAsync(Dir, pid, dalles[0]);
        Assert.Equal(("envoyee", "Envoyée au BCT le 01/12/2026"), (v.Texte("code"), v.Texte("label")));
        var e = v["envois"]!.AsArray().Single()!;
        Assert.True(e["repris"]!.GetValue<bool>());
        Assert.Null(e["bordereau"]);
        v = await BctAsync(Dir, pid, dalles[1]);
        Assert.Equal(("validee", "valide"), (v.Texte("code"), v["envois"]!.AsArray().Single()!.Texte("reponse")));
        Assert.Equal(2, await EtapesAsync(pid, dalles[1]));
        Assert.Equal("a_generer", (await BctAsync(Dir, pid, dalles[2])).Texte("code"));
        Assert.Empty((await BctAsync(Dir, pid, dalles[3]))["envois"]!.AsArray());
        // La réponse d'un envoi repris s'enregistre comme les autres ; l'étape 1, jamais cochée, se fait au passage.
        await Dir.PostOk($"/api/execution/{dalles[0]}/dessinateurs", new { userId = (await CompteAsync(Roles.Dessinateur)).Id });
        await Session.Verifier(await RepondreAsync(Dir, pid, await Bd.FichierAsync("rapport_bct", e.Id()), (e.Id(), true, null)), HttpStatusCode.OK, "réponse à un envoi repris");
        Assert.Equal(2, await EtapesAsync(pid, dalles[0]));
    }

    [FactIntegration]
    public async Task Le_directeur_fait_ce_que_font_les_autres_fonctions()
    {
        var (pid, dalles) = await ProjetAsync();
        // Remarque de dalle, dossier de plans, étape 1.
        Assert.True((await Dir.GetOk($"/api/projets/{pid}/remarques-dalles?niveau=execution"))["peutAjouter"]!.GetValue<bool>());
        await PlansAsync(Dir, dalles[0]);
        await Dir.PostOk($"/api/projets/{pid}/dalles/{dalles[0]}/etapes/1/realiser", new { });
        // Les règles d'état s'appliquent à lui : l'ordre des étapes, le projet supprimé.
        await Session.Verifier(await Dir.PostAsync($"/api/projets/{pid}/dalles/{dalles[0]}/etapes/3/realiser", new { }), HttpStatusCode.Conflict, "ordre des étapes");
        await Dir.PostOk($"/api/projets/{pid}/supprimer", new { motif = "Essai" });
        await RefuseAsync(await Dir.PostAsync($"/api/projets/{pid}/dalles/{dalles[0]}/remarques", new { niveau = "execution", texte = "x" }), HttpStatusCode.Conflict, "supprimé");
    }
}
