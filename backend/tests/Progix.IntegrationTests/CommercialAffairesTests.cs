using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Affaires (lot 6) : statuts automatiques d'après les pièces liées (avis des devis et des ventes, recalcul à l'ouverture et de nuit), recul
/// en négociation avec avis au commercial, liens refusés entre sociétés ou clients différents, devis signé réservé aux affaires du
/// technico-commercial, brouillons masqués, technicien d'étude, perte et concurrent, livraisons prévues, passage client de nuit.
/// </summary>
public class CommercialAffairesTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Affaires = "/api/commercial/affaires";

    private sealed record Personne(Session Session, Guid Id, string Nom);

    private async Task<Personne> PersonneAsync(string fonction, string? entite = null)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(fonction, entite));
        var moi = await s.GetOk("/api/auth/me");
        return new Personne(s, moi.Id(), moi.Texte("fullName"));
    }

    /// <summary>Fiche du client, tenue par le commercial chez BECOMAR.</summary>
    private async Task<Guid> FicheAsync(Guid partenaireId, Guid? commercialId = null, string entite = Entites.Bbr)
    {
        var fiche = (await Dir.PostOk($"/api/commercial/fiches/partenaire/{partenaireId}")).Id();
        if (commercialId is { } c) await Dir.PostOk($"/api/commercial/fiches/{fiche}/affecter", new { entite, commercialId = c });
        return fiche;
    }

    /// <summary>Commercial désigné par la direction pour ses affaires (le directeur n'a pas la qualité commercial).</summary>
    private Guid? _commercial;

    private async Task<Guid> CommercialAsync() => _commercial ??= (await PersonneAsync(Roles.TechnicoCommercial)).Id;

    private async Task<Guid> AffaireDirAsync(Guid ficheId) => await AffaireAsync(Dir, ficheId, commercialId: await CommercialAsync());

    private static async Task<Guid> AffaireAsync(Session s, Guid ficheId, string entite = Entites.Bbr, object? decideur = null, Guid? commercialId = null) =>
        (await s.PostOk(Affaires, new
        {
            ficheId, entite, commercialId, projet = $"Résidence {Preparation.Lettres()}", source = "terrain", ville = "Casablanca", caEstime = 1_200_000m,
            produits = new[] { "post_tension" }, decideurNom = "M. Bennis", decideurTelephone = decideur is null ? null : "0661000000",
        })).Id();

    private static Task<HttpResponseMessage> LierAsync(Session s, Guid affaire, string type, Guid cible) =>
        s.PostAsync($"{Affaires}/{affaire}/liens", new { type, cibleId = cible });

    /// <summary>Statut lu dans la liste (sans recalcul) : prouve l'effet des avis poussés par les modules.</summary>
    private async Task<string> StatutListeAsync(Guid affaire, string code)
    {
        var liste = await Dir.GetOk($"{Affaires}?q={code}");
        return liste["items"]!.AsArray().Single(x => x!.Id() == affaire)!.Texte("statut");
    }

    private async Task<string> CodeAsync(Guid affaire) => (await Dir.GetOk($"{Affaires}/{affaire}"))["affaire"]!.Texte("code");

    private async Task<T> AvecServiceAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = Bd.Api.Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    // ----- critères du lot

    [FactIntegration]
    public async Task Devis_lie_valide_accroche_l_affaire_puis_son_rejet_la_ramene_en_negociation_avec_un_avis_au_commercial()
    {
        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var client = await Prep.ClientAsync();
        var fiche = await FicheAsync(client, tc.Id);
        var affaire = await AffaireAsync(tc.Session, fiche);
        var code = await CodeAsync(affaire);
        var projet = (await Prep.ProjetAsync(client, Entites.Bbr)).Id();
        await Prep.DalleAsync(projet);

        // Lien par le technico-commercial ; D2 : le projet prend le commercial de l'affaire.
        await Session.Verifier(await LierAsync(tc.Session, affaire, TypesPiece.Projet, projet), HttpStatusCode.OK, "lien du projet");
        Assert.Equal(tc.Id, (await AvecServiceAsync(sp => sp.GetRequiredService<IProjetsLookup>().ProjetAsync(projet)))!.CommercialId);
        Assert.Equal("contact", await StatutListeAsync(affaire, code));

        var devis = await Prep.DevisValideAsync(projet);
        Assert.Equal("accrochee", await StatutListeAsync(affaire, code));
        var detail = await tc.Session.GetOk($"{Affaires}/{affaire}");
        Assert.NotNull(detail["affaire"]!["dateOffre"]);
        Assert.NotNull(detail["affaire"]!["dateAccroche"]);
        // Les pièces font foi : pas de retour à la main tant que le devis est validé, pas de clôture ratée.
        await Session.Verifier(await tc.Session.PostAsync($"{Affaires}/{affaire}/statut", new { statut = "negociation" }), HttpStatusCode.Conflict, "retour à la main");
        await Session.Verifier(await tc.Session.PostAsync($"{Affaires}/{affaire}/perte", new { motif = "prix" }), HttpStatusCode.Conflict, "perte d'une affaire accrochée");

        await Dir.PostOk($"/api/devis/{devis.Id()}/annuler", new { motif = "Le client renonce" });
        Assert.Equal("negociation", await StatutListeAsync(affaire, code));
        var avis = (await tc.Session.GetOk("/api/notifications/commercial"))["items"]!.AsArray();
        Assert.Contains(avis, x => x!.Texte("titre") == $"Affaire {code} revenue en négociation" && x!.Texte("lien") == $"/commercial/affaires/{affaire}");
        var chronologie = (await tc.Session.GetOk($"{Affaires}/{affaire}/activites")).AsArray();
        Assert.Contains(chronologie, x => x!.Texte("type") == "changement_statut" && x!.Texte("contenu").Contains("Accrochée → Négociation") && x!.Texte("auteurNom") == "PROGIX");
    }

    [FactIntegration]
    public async Task Une_nouvelle_version_fait_reculer_l_affaire_et_la_suppression_du_brouillon_la_raccroche()
    {
        var client = await Prep.ClientAsync();
        var affaire = await AffaireDirAsync(await FicheAsync(client));
        var code = await CodeAsync(affaire);
        var projet = (await Prep.ProjetAsync(client, Entites.Bbr)).Id();
        await Prep.DalleAsync(projet);
        await Session.Verifier(await LierAsync(Dir, affaire, TypesPiece.Projet, projet), HttpStatusCode.OK, "lien du projet");
        var v1 = await Prep.DevisValideAsync(projet);
        Assert.Equal("accrochee", await StatutListeAsync(affaire, code));

        var v2 = (await Dir.PostOk($"/api/devis/{v1.Id()}/nouvelle-version")).Id();
        Assert.Equal("negociation", await StatutListeAsync(affaire, code));
        Assert.Equal(HttpStatusCode.NoContent, (await Dir.Client.DeleteAsync($"/api/devis/{v2}")).StatusCode);
        Assert.Equal("accrochee", await StatutListeAsync(affaire, code));
    }

    [FactIntegration]
    public async Task Toutes_les_dalles_livrees_concretisent_l_affaire_a_la_livraison_et_par_le_recalcul_de_nuit()
    {
        var (p, client, dalles) = await Prep.ProjetLivrableAsync(Entites.Bbr, dalles: 2);
        var a1 = await AffaireDirAsync(await FicheAsync(client));
        await Session.Verifier(await LierAsync(Dir, a1, TypesPiece.Projet, p.Id()), HttpStatusCode.OK, "lien du projet");
        var code = await CodeAsync(a1);
        Assert.Equal("accrochee", await StatutListeAsync(a1, code));

        // Une dalle sur deux : toujours accrochée.
        await Prep.BonLivraisonAsync(p.Id(), [dalles[0]]);
        Assert.Equal("accrochee", (await Dir.GetOk($"{Affaires}/{a1}"))["affaire"]!.Texte("statut"));
        // Le bon de la dernière dalle envoie l'avis « livre » (passe du 2026-12-13) : concrétisée tout de suite.
        await Prep.BonLivraisonAsync(p.Id(), [dalles[1]]);
        Assert.Equal("concretisee", await StatutListeAsync(a1, code));

        // Avis perdu : le recalcul de nuit rattrape.
        var (p2, client2, dalles2) = await Prep.ProjetLivrableAsync(Entites.Bbr);
        var a2 = await AffaireDirAsync(await FicheAsync(client2));
        await Session.Verifier(await LierAsync(Dir, a2, TypesPiece.Projet, p2.Id()), HttpStatusCode.OK, "lien du second projet");
        var code2 = await CodeAsync(a2);
        using (Bd.Substituer<ISuiviAffaires>(new SuiviMuet()))
            await Prep.BonLivraisonAsync(p2.Id(), dalles2);
        // La liste ne recalcule pas (l'ouverture du détail, si).
        Assert.Equal("accrochee", await StatutListeAsync(a2, code2));
        var changements = await AvecServiceAsync(sp => sp.GetRequiredService<RecalculAffaires>().RecalculerAffairesAsync());
        Assert.True(changements >= 1);
        Assert.Equal("concretisee", await StatutListeAsync(a2, code2));
        Assert.Equal("concretisee", (await Dir.GetOk($"{Affaires}/{a2}"))["pieces"]!.Texte("niveau"));
    }

    /// <summary>Suivi qui ignore les avis, pour simuler un avis perdu.</summary>
    private sealed class SuiviMuet : ISuiviAffaires
    {
        public Task PieceChangeeAsync(EvenementPiece evenement, CancellationToken ct = default) => Task.CompletedTask;
    }

    [FactIntegration]
    public async Task Un_lien_est_refuse_entre_societes_ou_clients_differents_et_une_piece_n_est_liee_qu_a_une_affaire()
    {
        var client = await Prep.ClientAsync();
        var fiche = await FicheAsync(client);
        var affaire = await AffaireDirAsync(fiche);
        var autreClient = (await Prep.ProjetAsync(await Prep.ClientAsync(), Entites.Bbr)).Id();
        var autreSociete = (await Prep.ProjetAsync(client, Entites.Apt)).Id();
        var bon = (await Prep.ProjetAsync(client, Entites.Bbr)).Id();

        var r = await LierAsync(Dir, affaire, TypesPiece.Projet, autreClient);
        await Session.Verifier(r, HttpStatusCode.Conflict, "projet d'un autre client");
        Assert.Contains("autre client", await Session.Message(r));
        r = await LierAsync(Dir, affaire, TypesPiece.Projet, autreSociete);
        await Session.Verifier(r, HttpStatusCode.Conflict, "projet de l'autre société");
        Assert.Contains("sa société", await Session.Message(r));

        await Session.Verifier(await LierAsync(Dir, affaire, TypesPiece.Projet, bon), HttpStatusCode.OK, "lien du projet");
        var seconde = await AffaireDirAsync(fiche);
        r = await LierAsync(Dir, seconde, TypesPiece.Projet, bon);
        await Session.Verifier(r, HttpStatusCode.Conflict, "projet déjà lié");
        Assert.Contains("une seule affaire", await Session.Message(r));

        // Candidats : projets du client et de la société de l'affaire, pas encore liés.
        var candidats = await Dir.GetOk($"{Affaires}/{seconde}/candidats");
        var ids = candidats["projets"]!.AsArray().Select(x => x!.Id()).ToList();
        Assert.DoesNotContain(bon, ids);
        Assert.DoesNotContain(autreSociete, ids);
        Assert.DoesNotContain(autreClient, ids);

        // Un prospect pas encore rattaché ne lie aucune pièce.
        var prospect = (await Dir.PostOk("/api/commercial/prospects", new { raisonSociale = $"Prospect {Preparation.Lettres()}", source = "terrain", ville = "Rabat" })).Id();
        var affaireProspect = await AffaireDirAsync(prospect);
        r = await LierAsync(Dir, affaireProspect, TypesPiece.Projet, autreClient);
        await Session.Verifier(r, HttpStatusCode.Conflict, "lien sur un prospect");
        Assert.Contains("rattachez", await Session.Message(r));
    }

    [FactIntegration]
    public async Task Le_devis_signe_n_est_servi_qu_au_perimetre_de_l_affaire_et_les_brouillons_sont_masques_au_technico_commercial()
    {
        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var autreTc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var client = await Prep.ClientAsync();
        var affaire = await AffaireAsync(tc.Session, await FicheAsync(client, tc.Id));
        var projet = (await Prep.ProjetAsync(client, Entites.Bbr)).Id();
        await Prep.DalleAsync(projet);
        var valide = await Prep.DevisValideAsync(projet);
        var brouillon = (await Dir.PostOk("/api/devis", new { projetId = projet })).Id();
        await Session.Verifier(await LierAsync(tc.Session, affaire, TypesPiece.Projet, projet), HttpStatusCode.OK, "lien du projet");

        // Brouillons : masqués au technico-commercial, visibles de la direction (droit Devis).
        var piecesTc = (await tc.Session.GetOk($"{Affaires}/{affaire}/pieces"))["liens"]!.AsArray().Single()!["pieces"]!.AsArray();
        Assert.Equal([valide.Id()], piecesTc.Select(x => x!.Id()));
        Assert.Equal(valide.Texte("numero"), piecesTc[0]!.Texte("numero"));
        Assert.Equal(valide.Nombre("netHT"), piecesTc[0]!.Nombre("montantHT"));
        Assert.False(piecesTc[0]!["devisSigne"]!.GetValue<bool>());
        var piecesDir = (await Dir.GetOk($"{Affaires}/{affaire}/pieces"))["liens"]!.AsArray().Single()!["pieces"]!.AsArray();
        Assert.Contains(piecesDir, x => x!.Id() == brouillon);

        // PDF : le devis doit appartenir à un projet lié, l'affaire au périmètre ; ici aucun devis signé n'est déposé.
        var r = await tc.Session.GetAsync($"{Affaires}/{affaire}/pieces/{valide.Id()}/pdf");
        await Session.Verifier(r, HttpStatusCode.NotFound, "devis signé non déposé");
        Assert.Contains("Aucun devis signé", await Session.Message(r));
        r = await tc.Session.GetAsync($"{Affaires}/{affaire}/pieces/{brouillon}/pdf");
        await Session.Verifier(r, HttpStatusCode.NotFound, "brouillon");
        Assert.Contains("aucun projet lié", await Session.Message(r));
        var horsAffaire = (await Prep.ProjetAsync(client, Entites.Bbr)).Id();
        await Prep.DalleAsync(horsAffaire);
        var autreDevis = await Prep.DevisValideAsync(horsAffaire);
        r = await tc.Session.GetAsync($"{Affaires}/{affaire}/pieces/{autreDevis.Id()}/pdf");
        await Session.Verifier(r, HttpStatusCode.NotFound, "devis d'un projet non lié");
        await Session.Verifier(await autreTc.Session.GetAsync($"{Affaires}/{affaire}/pieces/{valide.Id()}/pdf"), HttpStatusCode.NotFound, "affaire d'un autre commercial");
        await Session.Verifier(await autreTc.Session.GetAsync($"{Affaires}/{affaire}"), HttpStatusCode.NotFound, "affaire d'un autre commercial");
        // Le chemin du devis reste fermé au technico-commercial.
        await Session.Verifier(await tc.Session.GetAsync($"/api/devis/{valide.Id()}/pdf"), HttpStatusCode.Forbidden, "PDF du module Devis");
    }

    [FactIntegration]
    public async Task Une_commande_de_vente_liee_accroche_sa_livraison_concretise_et_son_annulation_fait_reculer()
    {
        var article = await Prep.ArticleAsync(origine: "achete");
        await Session.Verifier(await Prep.MouvementAsync(article, "BBR", "entree", 1000), HttpStatusCode.OK, "entrée en stock");
        var client = await Prep.ClientAsync();
        var fiche = await FicheAsync(client);
        async Task<Guid> CommandeAsync() => (await Dir.PostOk("/api/negoce/commandes", new
        {
            entite = "BBR", clientId = client, projetId = (Guid?)null, dateDocument = Preparation.Aujourdhui, echeance = (DateOnly?)null, notes = (string?)null,
            lignes = new[] { new { articleId = article, quantite = 5m, prixUnitaire = (decimal?)100m } },
        })).Id();

        // Livrée en entier : concrétisée par l'avis de livraison.
        var a1 = await AffaireDirAsync(fiche);
        var c1 = await CommandeAsync();
        var lien = await LierAsync(Dir, a1, TypesPiece.CommandeVente, c1);
        await Session.Verifier(lien, HttpStatusCode.OK, "lien de la commande");
        Assert.Equal("accrochee", JsonNode.Parse(await lien.Content.ReadAsStringAsync())!.Texte("statut"));
        var ligne = (await Dir.GetOk($"/api/negoce/commandes/{c1}"))["lignes"]!.AsArray()[0]!.Id();
        await Dir.PostOk("/api/negoce/livraisons", new { commandeId = c1, dateDocument = Preparation.Aujourdhui, notes = (string?)null, lignes = new[] { new { ligneId = ligne, quantite = 5m } } });
        Assert.Equal("concretisee", await StatutListeAsync(a1, await CodeAsync(a1)));

        // Annulée : recul en négociation.
        var a2 = await AffaireDirAsync(fiche);
        var c2 = await CommandeAsync();
        await Session.Verifier(await LierAsync(Dir, a2, TypesPiece.CommandeVente, c2), HttpStatusCode.OK, "lien de la commande");
        await Dir.PostOk($"/api/negoce/commandes/{c2}/annuler", new { motif = "Le client renonce" });
        var code2 = await CodeAsync(a2);
        Assert.Equal("negociation", await StatutListeAsync(a2, code2));
        var liens = (await Dir.GetOk($"{Affaires}/{a2}/pieces"))["liens"]!.AsArray();
        Assert.Equal("annule", liens.Single()!["pieces"]!.AsArray().Single()!.Texte("etat"));
    }

    [FactIntegration]
    public async Task Le_technicien_d_etude_ecrit_l_etude_et_les_comptes_rendus_de_ses_affaires_sans_droit_commercial()
    {
        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var ingenieur = await PersonneAsync(Roles.Ingenieur);
        var affaire = await AffaireAsync(tc.Session, await FicheAsync(await Prep.ClientAsync(), tc.Id), decideur: true);

        // Avant d'être désigné, l'ingénieur ne voit pas l'affaire.
        await Session.Verifier(await ingenieur.Session.GetAsync($"{Affaires}/{affaire}"), HttpStatusCode.NotFound, "affaire avant désignation");
        await tc.Session.PutOk($"{Affaires}/{affaire}/etude", new
        {
            planArchiRecu = true, planArchiFormat = "DWG", planBARecu = false, planBAFormat = (string?)null, optimisationEtude = true, etudeComparative = false,
            etudeParasismique = false, planDePose = false, priseDeCotes = false, devisUnite = "m2", technicienId = ingenieur.Id, debutEtude = Preparation.Aujourdhui, dateOffre = (DateOnly?)null,
        });

        var liste = (await ingenieur.Session.GetOk(Affaires))["items"]!.AsArray();
        Assert.Equal([affaire], liste.Select(x => x!.Id()));
        await ingenieur.Session.PutOk($"{Affaires}/{affaire}/etude", new
        {
            planArchiRecu = true, planArchiFormat = "DWG", planBARecu = true, planBAFormat = "PDF", optimisationEtude = true, etudeComparative = true,
            etudeParasismique = false, planDePose = true, priseDeCotes = false, devisUnite = "m2", technicienId = ingenieur.Id, debutEtude = Preparation.Aujourdhui, dateOffre = Preparation.Aujourdhui,
        });
        await ingenieur.Session.PostOk($"{Affaires}/{affaire}/activites", new { type = "note", contenu = "Plans BA reçus, optimisation en cours." });
        await Session.Verifier(await ingenieur.Session.PostAsync($"{Affaires}/{affaire}/statut", new { statut = "en_etude" }), HttpStatusCode.Forbidden, "statut par le technicien");
        await Session.Verifier(await ingenieur.Session.PostAsync($"{Affaires}/{affaire}/activites", new { type = "note", contenu = "Relance", prochaineAction = "Appeler" }),
            HttpStatusCode.Forbidden, "prochaine action par le technicien");

        var detail = await ingenieur.Session.GetOk($"{Affaires}/{affaire}");
        Assert.True(detail["affaire"]!["planBARecu"]!.GetValue<bool>());
        Assert.True(detail["droits"]!["peutEtude"]!.GetValue<bool>());
        Assert.False(detail["droits"]!["peutModifier"]!.GetValue<bool>());
        // Coordonnées du décideur masquées à qui n'a pas le droit ; le technico-commercial qui enregistre ne les efface pas.
        Assert.True(detail["affaire"]!["decideurTelephone"]!["masquee"]!.GetValue<bool>());
        Assert.Null(detail["affaire"]!["decideurTelephone"]!["valeur"]);
        var vueTc = (await tc.Session.GetOk($"{Affaires}/{affaire}"))["affaire"]!;
        Assert.Null(vueTc["decideurTelephone"]!["valeur"]);
        await tc.Session.PutOk($"{Affaires}/{affaire}", new
        {
            projet = vueTc.Texte("projet"), source = "terrain", ville = "Rabat", produits = new[] { "post_tension" }, decideurNom = "M. Bennis", decideurTelephone = (string?)null,
        });
        Assert.Equal("0661000000", (await Dir.GetOk($"{Affaires}/{affaire}"))["affaire"]!["decideurTelephone"]!.Texte("valeur"));
    }

    [FactIntegration]
    public async Task La_perte_exige_un_motif_cree_le_concurrent_a_la_volee_et_une_affaire_rouverte_reprend_le_pipeline()
    {
        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var affaire = await AffaireAsync(tc.Session, await FicheAsync(await Prep.ClientAsync(), tc.Id));
        await tc.Session.PutOk($"{Affaires}/{affaire}/prochaine-action", new { action = "Relancer le BET", date = Preparation.Aujourdhui.AddDays(-2) });
        Assert.True((await tc.Session.GetOk(Affaires))["items"]!.AsArray().Single(x => x!.Id() == affaire)!["actionEnRetard"]!.GetValue<bool>());

        await Session.Verifier(await tc.Session.PostAsync($"{Affaires}/{affaire}/perte", new { concurrentNom = "Préfa Sud" }), HttpStatusCode.BadRequest, "perte sans motif");
        var concurrent = $"Préfa {Preparation.Lettres()}";
        await tc.Session.PostOk($"{Affaires}/{affaire}/perte", new { motif = "prix", detail = "Écart de 8 %", concurrentNom = concurrent, produitPerdu = "Hourdis" });
        var detail = await tc.Session.GetOk($"{Affaires}/{affaire}");
        Assert.Equal("ratee", detail["affaire"]!.Texte("statut"));
        Assert.Equal(concurrent, detail["concurrent"]!.Texte("nom"));
        Assert.Null(detail["affaire"]!["prochaineAction"]);
        Assert.NotNull(detail["affaire"]!["dateCloture"]);
        var concurrents = (await Dir.GetOk($"/api/commercial/prescripteurs/concurrents?q={Uri.EscapeDataString(concurrent)}")).AsArray();
        Assert.Contains(concurrents, x => x!.Texte("nom") == concurrent);

        // Concrétisée ne se choisit pas ; rouverte, l'affaire perd sa date de clôture.
        await Session.Verifier(await tc.Session.PostAsync($"{Affaires}/{affaire}/statut", new { statut = "concretisee" }), HttpStatusCode.Conflict, "concrétisée à la main");
        await tc.Session.PostOk($"{Affaires}/{affaire}/statut", new { statut = "negociation" });
        detail = await tc.Session.GetOk($"{Affaires}/{affaire}");
        Assert.Equal("negociation", detail["affaire"]!.Texte("statut"));
        Assert.Null(detail["affaire"]!["dateCloture"]);
    }

    [FactIntegration]
    public async Task Le_technico_commercial_ne_cree_pas_d_affaire_sur_le_client_d_un_autre_et_la_demande_d_etude_avertit_les_ingenieurs()
    {
        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var autre = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var fiche = await FicheAsync(await Prep.ClientAsync(), autre.Id);
        var r = await tc.Session.PostAsync(Affaires, new { ficheId = fiche, projet = "Villa", source = "terrain" });
        Assert.True(r.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden, $"{(int)r.StatusCode} reçu");

        // Le titulaire, lui, crée l'affaire ; il est son commercial même si la direction en désigne un autre plus tard.
        var affaire = await AffaireAsync(autre.Session, fiche);
        Assert.Equal(autre.Id, (await Dir.GetOk($"{Affaires}/{affaire}"))["affaire"]!["commercialId"]!.GetValue<Guid>());
        await Session.Verifier(await autre.Session.PutAsync($"{Affaires}/{affaire}", new { projet = "Villa", source = "terrain", commercialId = tc.Id }),
            HttpStatusCode.Forbidden, "changement de commercial par le technico-commercial");

        // La demande d'étude est devenue la demande de devis (2026-12-14) : l'avis part à qui décide (chef de projet).
        var chef = await PersonneAsync(Roles.ChefProjet);
        var demande = (await autre.Session.PostOk("/api/commercial/demandes-devis", new
        {
            ficheId = fiche, affaireId = affaire, typeConstruction = "immeuble", surface = 800m, activites = new[] { "post_tension" }, note = "Plans archi joints au dossier",
        })).Id();
        var avis = (await chef.Session.GetOk("/api/notifications/commercial"))["items"]!.AsArray();
        Assert.Contains(avis, x => x!.Texte("lien") == $"/demandes-devis/{demande}");
        var prerempli = await chef.Session.GetOk($"{Affaires}/{affaire}/demande-etude");
        Assert.Equal((await Dir.GetOk($"{Affaires}/{affaire}"))["affaire"]!.Texte("projet"), prerempli.Texte("libelle"));
        Assert.Equal(autre.Id, prerempli["commercialId"]!.GetValue<Guid>());
    }

    [FactIntegration]
    public async Task Les_livraisons_prevues_d_une_affaire_accrochee_se_saisissent_par_mois()
    {
        var affaire = await AffaireDirAsync(await FicheAsync(await Prep.ClientAsync()));
        var mois = new { annee = 2027, mois = 1, montant = (decimal?)250_000m };
        await Session.Verifier(await Dir.PutAsync($"{Affaires}/{affaire}/livraisons-prevues", new { lignes = new[] { mois } }), HttpStatusCode.Conflict, "prévision d'une affaire ouverte");
        await Dir.PostOk($"{Affaires}/{affaire}/statut", new { statut = "accrochee" });
        await Session.Verifier(await Dir.PutAsync($"{Affaires}/{affaire}/livraisons-prevues", new { lignes = new[] { new { annee = 2027, mois = 13, montant = (decimal?)1m } } }),
            HttpStatusCode.Conflict, "mois invalide");
        await Dir.PutOk($"{Affaires}/{affaire}/livraisons-prevues", new { lignes = new[] { mois, new { annee = 2027, mois = 2, montant = (decimal?)100_000m } } });
        await Dir.PutOk($"{Affaires}/{affaire}/livraisons-prevues", new { lignes = new[] { new { annee = 2027, mois = 2, montant = (decimal?)0m } } });
        var lignes = (await Dir.GetOk($"{Affaires}/{affaire}/livraisons-prevues"))["lignes"]!.AsArray();
        Assert.Equal(250_000m, lignes.Single()!.Nombre("montant"));

        // La logistique (droit carnet, sans droit sur les affaires) saisit aussi.
        var logistique = await PersonneAsync(Roles.ResponsableLogistique);
        await logistique.Session.PutOk($"{Affaires}/{affaire}/livraisons-prevues", new { lignes = new[] { new { annee = 2027, mois = 3, montant = (decimal?)50_000m } } });
        Assert.Equal(2, (await Dir.GetOk($"{Affaires}/{affaire}/livraisons-prevues"))["lignes"]!.AsArray().Count);
    }

    [FactIntegration]
    public async Task La_tache_de_nuit_passe_client_une_fiche_facturee_que_personne_n_ouvre()
    {
        // Partenaire d'un type non client : sa fiche naît prospect ; puis il devient client d'un projet facturé.
        var partenaire = (await Dir.PostOk("/api/partenaires", new
        {
            type = "architecte", exonereTva = false, nature = "morale", raisonSociale = $"Cabinet {Preparation.Lettres()}", ice = string.Concat(Enumerable.Range(0, 15).Select(_ => Random.Shared.Next(10))),
            rc = "RC" + Preparation.Lettres(4), identifiantFiscal = "12345678", patente = "87654321", adresse = "Rue de Fès", ville = "Rabat", contacts = Array.Empty<object>(),
        })).Id();
        var fiche = (await Dir.PostOk($"/api/commercial/fiches/partenaire/{partenaire}")).Id();
        Assert.Equal("prospect", (await Dir.GetOk($"/api/commercial/fiches/{fiche}"))["fiche"]!.Texte("statut"));
        await Prep.FactureAsync(Entites.Bbr, partenaire);

        var passages = await AvecServiceAsync(sp => sp.GetRequiredService<RecalculAffaires>().PasserClientsAsync());
        Assert.True(passages >= 1);
        var statut = await AvecServiceAsync(sp => sp.GetRequiredService<CommercialDbContext>().Fiches.Where(f => f.Id == fiche).Select(f => f.Statut).SingleAsync());
        Assert.Equal("client", statut);
    }
}
