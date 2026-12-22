using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Fiche projet du 2026-12-22 : bordereau au bureau de contrôle par un dessinateur, ingénieur du devis, liens vers les onglets.</summary>
public class FicheProjetTests(BaseDeTest bd) : TestIntegration(bd)
{
    private async Task<Session> CompteAsync(string role) => await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));

    private async Task<Guid> BctAsync(Guid projet)
    {
        var bct = (await Dir.PostOk("/api/partenaires", new
        {
            type = "bct", exonereTva = false, nature = "autre", raisonSociale = $"Bureau de contrôle {Preparation.Lettres()}", contacts = Array.Empty<object>(),
        })).Id();
        await Dir.PutOk($"/api/projets/{projet}/partenaires/bct", new { partenaireId = bct });
        return bct;
    }

    [FactIntegration]
    public async Task Un_dessinateur_etablit_signe_et_imprime_le_bordereau_au_BCT_et_aucun_autre_courrier()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        var des = await CompteAsync(Roles.Dessinateur);
        var chantier = await CompteAsync(Roles.ResponsableLogistique);
        string route = $"/api/projets/{pid}/bordereau-bct";
        // Type demandé ignoré : la route n'établit que le bordereau au bureau de contrôle.
        object Corps(string type) => new { type, dateCourrier = Preparation.Aujourdhui, lieu = "Casablanca", objet = "Plans", entreprise = "", modification = false, lignes = new[] { new { dalleId = dalle, numeroPlan = "", designation = "", nombre = 3 } } };

        await Session.Verifier(await des.PostAsync(route, Corps("bordereau_bct")), HttpStatusCode.Conflict, "bordereau sans bureau de contrôle au projet");
        await BctAsync(pid);
        var prep = await des.GetOk(route);
        Assert.True(prep["peutCreer"]!.GetValue<bool>());
        Assert.StartsWith("Bureau de contrôle", prep["preparation"]!.Texte("bct"));
        var c = await des.PostOk(route, Corps("attestation"));
        Assert.Equal("bordereau_bct", c.Texte("type"));
        Assert.StartsWith("01/", c.Texte("numero")); // Série propre au bureau destinataire, par an.
        var liste = (await des.GetOk(route))["bordereaux"]!.AsArray().Single()!;
        Assert.Equal(dalle, liste["dalles"]!.AsArray().Single()!.GetValue<Guid>());

        // Signé avant d'être imprimé, comme tout courrier.
        await Session.Verifier(await des.GetAsync($"{route}/{c.Id()}/pdf"), HttpStatusCode.Conflict, "impression avant signature");
        await des.PostOk($"{route}/{c.Id()}/signer");
        var pdf = await des.GetAsync($"{route}/{c.Id()}/pdf");
        await Session.Verifier(pdf, HttpStatusCode.OK, "impression");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        // Il figure parmi les courriers du projet pour le bureau.
        Assert.Contains((await Dir.GetOk($"/api/projets/{pid}/courriers"))["courriers"]!.AsArray(), x => x!.Id() == c.Id());

        // Les autres courriers restent fermés au dessinateur ; un bordereau au bureau d'études ne passe pas par cette route.
        await Session.Verifier(await des.GetAsync($"/api/projets/{pid}/courriers"), HttpStatusCode.Forbidden, "courriers du projet");
        await Session.Verifier(await des.PostAsync($"/api/projets/{pid}/courriers", Corps("bordereau_bct")), HttpStatusCode.Forbidden, "création par la route des courriers");
        await Session.Verifier(await des.PostAsync($"/api/courriers/{c.Id()}/annuler", new { motif = "x" }), HttpStatusCode.Forbidden, "annulation");
        await Session.Verifier(await chantier.GetAsync(route), HttpStatusCode.Forbidden, "autre fonction en lecture");
        await Session.Verifier(await chantier.PostAsync(route, Corps("bordereau_bct")), HttpStatusCode.Forbidden, "autre fonction");
    }

    [FactIntegration]
    public async Task L_ingenieur_du_devis_se_choisit_sur_un_brouillon_et_remet_la_relecture_a_faire()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        await Prep.DalleAsync(pid);
        await Prep.UtilisateurAsync(Roles.Ingenieur);
        var devis = (await Dir.PostOk("/api/devis", new { projetId = pid })).Id();
        await Dir.PostOk($"/api/devis/{devis}/relecture", new { valide = true });
        var ing = (await Dir.GetOk("/api/devis/ingenieurs")).AsArray()[0]!;
        var r = await Dir.PutOk($"/api/devis/{devis}/ingenieur", new { ingenieurId = ing.Id() });
        Assert.Equal(ing.Texte("nom"), r.Texte("ingenieur"));
        await Session.Verifier(await Dir.PostAsync($"/api/devis/{devis}/envoyer"), HttpStatusCode.Conflict, "envoi sans nouvelle relecture");
        var ligne = (await Dir.GetOk($"/api/devis?projetId={pid}"))["items"]!.AsArray().Single()!;
        Assert.Equal((ing.Id(), true), (ligne["ingenieurId"]!.GetValue<Guid>(), ligne["modifiable"]!.GetValue<bool>()));
        // Administrateur en consultation, dessinateur sans accès, inconnu refusé, devis émis figé.
        await Session.Verifier(await (await CompteAsync(Roles.Administrateur)).PutAsync($"/api/devis/{devis}/ingenieur", new { ingenieurId = ing.Id() }), HttpStatusCode.Forbidden, "administrateur");
        await Session.Verifier(await (await CompteAsync(Roles.Dessinateur)).PutAsync($"/api/devis/{devis}/ingenieur", new { ingenieurId = ing.Id() }), HttpStatusCode.Forbidden, "dessinateur");
        await Session.Verifier(await Dir.PutAsync($"/api/devis/{devis}/ingenieur", new { ingenieurId = Guid.NewGuid() }), HttpStatusCode.Conflict, "ingénieur inconnu");
        await Dir.PostOk($"/api/devis/{devis}/relecture", new { valide = true });
        await Dir.PostOk($"/api/devis/{devis}/envoyer");
        await Session.Verifier(await Dir.PutAsync($"/api/devis/{devis}/ingenieur", new { ingenieurId = (Guid?)null }), HttpStatusCode.Conflict, "devis envoyé");
    }

    [FactIntegration]
    public async Task L_onglet_execution_montre_les_plans_a_tous_et_les_dossiers_aux_fonctions_du_menu()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        var r = await (await CompteAsync(Roles.Dessinateur)).GetOk($"/api/projets/{pid}/execution");
        Assert.True(r["dossiers"]!.GetValue<bool>());
        var l = r["dalles"]!.AsArray().Single()!;
        Assert.Equal((dalle, "a_affecter"), (l["dalleId"]!.GetValue<Guid>(), l.Texte("etat")));
        Assert.Null(l["dossier"]);
        // Responsable administratif : le suivi des étapes 1 et 2, sans les dossiers du menu Exécution.
        Assert.False((await (await CompteAsync(Roles.ResponsableAdministratif)).GetOk($"/api/projets/{pid}/execution"))["dossiers"]!.GetValue<bool>());
        await Session.Verifier(await Dir.GetAsync($"/api/projets/{Guid.NewGuid()}/execution"), HttpStatusCode.NotFound, "projet inconnu");
    }

    [FactIntegration]
    public async Task Mes_dalles_portent_le_projet_le_niveau_et_le_lien_vers_le_bon_onglet()
    {
        var p = await Prep.ProjetAsync(await Prep.ClientAsync(), "APT");
        var dalle = await Prep.DalleAsync(p.Id());
        // Ingénieur affecté au seul projet du test : son tableau ne montre que lui.
        var login = await Prep.UtilisateurAsync(Roles.Ingenieur);
        var chef = await Bd.ConnecterAsync(login);
        await Dir.PostOk($"/api/projets/{p.Id()}/equipe", new { fonction = "ingenieur", userId = (await chef.GetOk("/api/auth/me")).Id() });
        async Task<JsonNode> Ligne() => (await chef.GetOk("/api/tableau-de-bord/mes-projets"))["dalles"]!.AsArray().Single(d => d!.Id() == dalle)!;
        await Bd.FixerEtapesAsync(p.Id(), 1);
        var l = await Ligne();
        Assert.Equal((p.Texte("libelle"), "1er étage"), (l.Texte("projet"), l.Texte("niveau")));
        Assert.Equal($"/projets/{p.Id()}?suivi={dalle}#execution", l.Texte("lien"));
        await Bd.FixerEtapesAsync(p.Id(), 2);
        Assert.Equal($"/projets/{p.Id()}?suivi={dalle}#chantier", (await Ligne()).Texte("lien"));
    }

    [FactIntegration]
    public async Task Une_zone_d_une_autre_activite_suit_ses_propres_etapes_sur_le_tableau_et_dans_ses_onglets()
    {
        await Prep.ActiviteSansDocumentsAsync("dalles_alveolees");
        var p = await Prep.ProjetAsync(await Prep.ClientAsync(), "BBR", "dalles_alveolees");
        var zone = await Prep.DalleAsync(p.Id());
        var ing = await CompteAsync(Roles.Ingenieur);
        await Dir.PostOk($"/api/projets/{p.Id()}/equipe", new { fonction = "ingenieur", userId = (await ing.GetOk("/api/auth/me")).Id() });
        async Task<JsonNode> Ligne() => (await ing.GetOk("/api/tableau-de-bord/mes-projets"))["dalles"]!.AsArray().Single(d => d!.Id() == zone)!;
        var l = await Ligne();
        Assert.Equal(("Étude", 1, 6, 0), (l.Texte("etapeLabel"), l["etape"]!.GetValue<int>(), l["total"]!.GetValue<int>(), l["faites"]!.GetValue<int>()));
        Assert.Equal((p.Texte("libelle"), "1er étage", $"/projets/{p.Id()}?suivi={zone}#execution"), (l.Texte("projet"), l.Texte("niveau"), l.Texte("lien")));
        Assert.True(l["aFaire"]!.GetValue<bool>());

        // Étude, validation du BCT et plans dans Exécution ; fabrication, livraison et pose dans Chantier.
        var etapes = (await Dir.GetOk($"/api/projets/{p.Id()}/suivi-activite"))["etapes"]!.AsArray().Select(e => e!.Texte("onglet"));
        Assert.Equal(["execution", "execution", "execution", "chantier", "chantier", "chantier"], etapes);
        await Prep.FaireEtapesSimplesAsync(p.Id());
        l = await Ligne();
        Assert.Equal(("Fabrication", $"/projets/{p.Id()}?suivi={zone}#chantier"), (l.Texte("etapeLabel"), l.Texte("lien")));
        // Un service reste entièrement dans Exécution.
        var service = await Prep.ProjetAsync(await Prep.ClientAsync(), "BBR", "renforcement");
        await Prep.DalleAsync(service.Id());
        Assert.All((await Dir.GetOk($"/api/projets/{service.Id()}/suivi-activite"))["etapes"]!.AsArray(), e => Assert.Equal("execution", e!.Texte("onglet")));
    }

    [FactIntegration]
    public async Task Le_bordereau_et_l_ingenieur_du_devis_refusent_un_compte_de_l_autre_societe()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(pid);
        await BctAsync(pid);
        object corps = new { type = "bordereau_bct", dateCourrier = Preparation.Aujourdhui, lieu = "Casablanca", objet = "Plans", entreprise = "", modification = false, lignes = new[] { new { dalleId = dalle, numeroPlan = "", designation = "", nombre = 1 } } };
        var c = await Dir.PostOk($"/api/projets/{pid}/bordereau-bct", corps);
        var devis = (await Dir.PostOk("/api/devis", new { projetId = pid })).Id();
        var des = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Dessinateur, "BBR"));
        var ing = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Ingenieur, "BBR"));
        foreach (var chemin in new[] { "", $"/{c.Id()}/pdf" })
            await Session.Verifier(await des.GetAsync($"/api/projets/{pid}/bordereau-bct{chemin}"), HttpStatusCode.Forbidden, $"bordereau APT{chemin}");
        await Session.Verifier(await des.PostAsync($"/api/projets/{pid}/bordereau-bct", corps), HttpStatusCode.Forbidden, "création d'un bordereau APT");
        await Session.Verifier(await des.PostAsync($"/api/projets/{pid}/bordereau-bct/{c.Id()}/signer"), HttpStatusCode.Forbidden, "signature d'un bordereau APT");
        await Session.Verifier(await ing.PutAsync($"/api/devis/{devis}/ingenieur", new { ingenieurId = (Guid?)null }), HttpStatusCode.NotFound, "ingénieur d'un devis APT");
        await Session.Verifier(await des.GetAsync($"/api/projets/{pid}/execution"), HttpStatusCode.Forbidden, "plans des dalles APT");
    }

    [FactIntegration]
    public async Task L_ingenieur_choisi_sur_un_devis_devient_celui_du_projet_et_de_ses_autres_brouillons()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        await Prep.DalleAsync(pid);
        var ing = await CompteAsync(Roles.Ingenieur);
        var moi = (await ing.GetOk("/api/auth/me")).Id();
        var devis = (await Dir.PostOk("/api/devis", new { projetId = pid })).Id();
        await Dir.PostOk("/api/devis", new { projetId = pid });
        await Dir.PutOk($"/api/devis/{devis}/ingenieur", new { ingenieurId = moi });
        Assert.All((await Dir.GetOk($"/api/devis?projetId={pid}"))["items"]!.AsArray(), d => Assert.Equal(moi, d!["ingenieurId"]!.GetValue<Guid>()));
        Assert.Equal(1, await Bd.EntierAsync($"SELECT count(*) FROM projets.affectations WHERE \"ProjetId\" = @id AND \"Fonction\" = 'ingenieur_devis' AND \"Fin\" IS NULL AND \"UserId\" = '{moi}'", pid));
    }
}
