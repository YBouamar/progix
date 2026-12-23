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
    public async Task Seuls_le_chef_de_projet_et_le_directeur_affectent_des_ingenieurs_actifs()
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
        await Refuse(com.PutAsync($"{P}/{id}", new { libelle = "x" }), HttpStatusCode.Conflict, "modification d'une demande envoyée");
        await Refuse(ing.PostAsync(U("annuler-envoi")), HttpStatusCode.Forbidden, "annuler l'envoi, ingénieur");
        Assert.Equal("en_cours", (await Dir.PostOk(U("annuler-envoi"))).Texte("etat"));

        await Refuse(ing.PostAsync(U("annuler"), new { motif = "x" }), HttpStatusCode.Forbidden, "annuler, ingénieur");
        foreach (var motif in new[] { null, "  " }) await Refuse(Dir.PostAsync(U("annuler"), new { motif }), HttpStatusCode.BadRequest, "annulation sans motif");
        var annulee = await Dir.PostOk(U("annuler"), new { motif = "Client perdu" });
        Assert.Equal(("annulee", "Client perdu"), (annulee.Texte("etat"), annulee.Texte("annulationMotif")));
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
        Assert.Equal(L("hier", "jour", "demain", "loin", "sans"), Libelles(r));
        Assert.Equal((1, 2, 1), (r["compteurs"]!["retard"]!.GetValue<int>(), r["compteurs"]!["proche"]!.GetValue<int>(), r["compteurs"]!["aAffecter"]!.GetValue<int>()));
        Assert.Equal(["retard", "proche", "proche", "aucune", "aucune"], r["items"]!.AsArray().Select(x => x!.Texte("alerte")));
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
}
