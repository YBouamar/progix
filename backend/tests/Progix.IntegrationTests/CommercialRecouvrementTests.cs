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
/// Carnet et recouvrement (lot 10) : balance du jour (D14) égale aux pièces ouvertes positives plus les bons non facturés, « dont impayés »
/// jamais ajouté et régularisation constatée (D15), recouvré 7 jours sans les effets reçus, plafond par société, photo hebdomadaire, suivi
/// d'un impayé avec la société contrôlée (réserve B3) ; carnet en HT (D16) avec l'affaire « estimé, à relier », prévisions et sortie à la livraison.
/// </summary>
public class CommercialRecouvrementTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Recouvrement = "/api/commercial/recouvrement";
    private const string Carnet = "/api/commercial/carnet";
    private static DateOnly J => Preparation.Aujourdhui;

    private sealed record Personne(Session Session, Guid Id);

    private async Task<Personne> PersonneAsync(string fonction, string? entite = null)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(fonction, entite));
        return new Personne(s, (await s.GetOk("/api/auth/me")).Id());
    }

    private async Task<T> AvecAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = Bd.Api.Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    private async Task<Guid> FicheAsync(Guid partenaireId, Guid commercialId)
    {
        var fiche = (await Dir.PostOk($"/api/commercial/fiches/partenaire/{partenaireId}")).Id();
        await Dir.PostOk($"/api/commercial/fiches/{fiche}/affecter", new { entite = Entites.Bbr, commercialId, date = J.AddDays(-90) });
        return fiche;
    }

    private Task<JsonNode> PaiementAsync(Guid projetId, Guid dalleId, decimal montant, string mode, DateOnly date, DateOnly? echeanceEffet = null) =>
        Dir.PostOk($"/api/projets/{projetId}/paiements", new
        {
            datePaiement = date, mode, reference = mode == "virement" ? "VIR-TEST" : $"N-{Preparation.Lettres(5)}", banque = (string?)null, echeanceEffet,
            motDePasse = BaseDeTest.MotDePasse, dalles = new[] { new { dalleId, montant } },
        });

    private async Task<decimal> ACouvrirAsync(Guid projetId, Guid dalleId) =>
        (await Dir.GetOk($"/api/projets/{projetId}/paiements"))["dalles"]!.AsArray().First(d => d!["dalleId"]!.GetValue<Guid>() == dalleId)!.Nombre("aCouvrir");

    private static JsonNode? Ligne(JsonNode balance, Guid client) =>
        balance["lignes"]!.AsArray().FirstOrDefault(l => l!["partenaireId"]!.GetValue<Guid>() == client && l.Texte("entite") == Entites.Bbr);

    [FactIntegration]
    public async Task La_balance_du_jour_additionne_restes_et_bons_garde_les_impayes_en_dont_et_constate_la_regularisation()
    {
        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var autreTc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var dcom = await PersonneAsync(Roles.DirecteurCommercial);
        var ccli = await PersonneAsync(Roles.ComptabiliteClient);
        var ccliApt = await PersonneAsync(Roles.ComptabiliteClient, Entites.Apt);

        // Client tenu par le technico-commercial chez BECOMAR, plafond de 1 DH (dépassé).
        var (p, client, dalles) = await Prep.ProjetLivrableAsync(Entites.Bbr, dalles: 2);
        var pid = p.Id();
        var fiche = await FicheAsync(client, tc.Id);
        await AvecAsync(async sp =>
        {
            var db = sp.GetRequiredService<CommercialDbContext>();
            (await db.Conditions.SingleAsync(c => c.FicheId == fiche && c.Entite == Entites.Bbr)).PlafondCredit = 1m;
            return await db.SaveChangesAsync();
        });

        // Dalle 1 livrée et facturée il y a 50 jours (échéance à 30 jours : échue) ; dalle 2 livrée, pas facturée.
        var bl1 = await Prep.BonLivraisonAsync(pid, [dalles[0]], J.AddDays(-50));
        var r = await Prep.CreerFactureAsync(Dir, pid, [bl1.Id()], J.AddDays(-50));
        await Session.Verifier(r, HttpStatusCode.OK, "facture");
        var facture = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        await Prep.BonLivraisonAsync(pid, [dalles[1]], J.AddDays(-3));
        // Chèque retourné impayé, puis un virement cette semaine ; un effet non échu reçu d'avance pour la dalle 2, pas encore facturée
        // (sur la dalle 1, il laisserait la facture non soldée jusqu'à son échéance, règle du lot 2, et le retour non régularisé).
        var cheque = (await PaiementAsync(pid, dalles[0], 1000m, "cheque", J.AddDays(-20)))["recuId"]!.GetValue<Guid>();
        await Dir.PostOk($"/api/encaissements/{cheque}/retour-impaye", new { date = J.AddDays(-10), motif = "provision insuffisante" });
        await PaiementAsync(pid, dalles[0], 500m, "virement", J.AddDays(-1));
        await PaiementAsync(pid, dalles[1], 300m, "effet", J.AddDays(-1), J.AddDays(30));

        // Critère du lot : total = pièces ouvertes positives + bons non facturés, lus par les contrats.
        var attendu = await AvecAsync(async sp =>
        {
            decimal t = 0;
            foreach (var src in sp.GetServices<ICreancesClients>()) t += (await src.PiecesOuvertesAsync(Entites.Bbr)).Where(x => x.ClientId == client && x.ResteTTC > 0).Sum(x => x.ResteTTC);
            return t;
        });
        var balance = await dcom.Session.GetOk($"{Recouvrement}?entite=BBR");
        var ligne = Ligne(balance, client)!;
        var solde = ligne["solde"]!;
        Assert.Equal(attendu, solde.Nombre("total"));
        Assert.Equal(solde.Nombre("factures") + solde.Nombre("blNonFactures"), solde.Nombre("total"));
        Assert.Equal(solde["tranches"]!.AsArray().Sum(x => x!.GetValue<decimal>()), solde.Nombre("factures"));
        Assert.True(solde.Nombre("blNonFactures") > 0);
        // Âge depuis la date de facture : 50 jours, tranche « 40 à 60 j », échue.
        Assert.Equal(solde.Nombre("factures"), solde["tranches"]!.AsArray()[2]!.GetValue<decimal>());
        Assert.Equal(solde.Nombre("factures"), solde.Nombre("echu"));
        // Impayé : un « dont », jamais ajouté ; l'effet d'avance ne porte sur aucune facture (effets en portefeuille : tests du lot 2 et unitaires).
        Assert.Equal(1000m, solde.Nombre("dontImpayes"));
        Assert.Equal(0m, solde.Nombre("dontEffets"));
        Assert.Equal((500m, 300m, 1), (ligne.Nombre("recouvre7j"), ligne.Nombre("effetsRecus7j"), ligne["impayes"]!.GetValue<int>()));
        Assert.True(ligne["depassePlafond"]!.GetValue<bool>());
        Assert.Equal(tc.Id, ligne["commercialId"]!.GetValue<Guid>());
        Assert.Equal(fiche, ligne["ficheId"]!.GetValue<Guid>());
        Assert.Equal(balance["totaux"]!.Nombre("total"), balance["lignes"]!.AsArray().Sum(x => x!["solde"]!.Nombre("total")));

        // Périmètre : le titulaire voit son client, un autre technico-commercial non ; un compte limité à APT ne voit rien de BECOMAR.
        Assert.NotNull(Ligne(await tc.Session.GetOk(Recouvrement), client));
        Assert.Null(Ligne(await autreTc.Session.GetOk(Recouvrement), client));
        Assert.DoesNotContain((await ccliApt.Session.GetOk(Recouvrement))["lignes"]!.AsArray(), l => l!.Texte("entite") == Entites.Bbr);

        // Pièces du client pour la relance.
        var detail = await tc.Session.GetOk($"{Recouvrement}/clients/{client}?entite=BBR");
        var f = detail["pieces"]!.AsArray().Single(x => x!.Id() == facture.Id())!;
        Assert.Equal(("de40a60j", 50, 20), (f.Texte("tranche"), f["age"]!.GetValue<int>(), f["joursRetard"]!.GetValue<int>()));
        Assert.Equal(HttpStatusCode.NotFound, (await autreTc.Session.GetAsync($"{Recouvrement}/clients/{client}?entite=BBR")).StatusCode);

        // Règlements de la semaine : le virement compte, l'effet reçu est à part.
        var reglements = await dcom.Session.GetOk($"{Recouvrement}/reglements?entite=BBR");
        var siens = reglements["items"]!.AsArray().Where(x => x!["partenaireId"]!.GetValue<Guid>() == client).ToList();
        Assert.Equal(2, siens.Count);
        Assert.False(siens.Single(x => x!.Texte("mode") == "effet")!["compteDansRecouvre"]!.GetValue<bool>());

        // Suivi de l'impayé : commentaire par la comptabilité client ; refusé au technico-commercial (droit) et au compte limité à APT (société).
        var impayes = await ccli.Session.GetOk($"{Recouvrement}/impayes?entite=BBR");
        Assert.Contains(impayes["items"]!.AsArray(), x => x!.Id() == cheque && !x!["regularise"]!.GetValue<bool>());
        var suivi = $"/api/commercial/impayes/projets/{cheque}/suivi";
        await ccli.Session.PostOk(suivi, new { commentaire = "Client relancé par téléphone, nouveau chèque promis." });
        Assert.Equal(HttpStatusCode.Forbidden, (await tc.Session.PostAsync(suivi, new { commentaire = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ccliApt.Session.PostAsync(suivi, new { commentaire = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ccliApt.Session.GetAsync(suivi)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await autreTc.Session.GetAsync(suivi)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ccli.Session.PostAsync(suivi, new { commentaire = "  " })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ccli.Session.GetAsync($"/api/commercial/impayes/inconnue/{cheque}/suivi")).StatusCode);
        var lu = await tc.Session.GetOk(suivi);
        Assert.Single(lu["suivis"]!.AsArray());
        Assert.False(lu["peutCommenter"]!.GetValue<bool>());

        // Photo hebdomadaire : relue à sa date, même total ; comparaison de la balance du jour avec elle.
        var datePhoto = J.AddDays(-7);
        await AvecAsync(sp => sp.GetRequiredService<PhotoBalanceHebdo>().PrendreAsync(datePhoto));
        Assert.Contains((await dcom.Session.GetOk($"{Recouvrement}/photos"))["dates"]!.AsArray(), d => d!.GetValue<string>() == datePhoto.ToString("yyyy-MM-dd"));
        var photo = await tc.Session.GetOk($"{Recouvrement}?situation={datePhoto:yyyy-MM-dd}");
        Assert.True(photo["photo"]!.GetValue<bool>());
        Assert.Equal(attendu, Ligne(photo, client)!["solde"]!.Nombre("total"));
        var compare = await dcom.Session.GetOk($"{Recouvrement}?entite=BBR&comparer={datePhoto:yyyy-MM-dd}");
        Assert.Equal(attendu, Ligne(compare, client)!.Nombre("totalCompare"));
        Assert.Equal(HttpStatusCode.NotFound, (await dcom.Session.GetAsync($"{Recouvrement}?situation=2001-01-01")).StatusCode);

        // Un virement solde la facture : la régularisation est constatée, plus de « dont impayés ».
        await PaiementAsync(pid, dalles[0], await ACouvrirAsync(pid, dalles[0]), "virement", J);
        var apres = Ligne(await dcom.Session.GetOk($"{Recouvrement}?entite=BBR"), client)!;
        Assert.Equal(0m, apres["solde"]!.Nombre("dontImpayes"));
        Assert.Equal(0, apres["impayes"]!.GetValue<int>());
        Assert.Contains((await ccli.Session.GetOk($"{Recouvrement}/impayes?entite=BBR&regularises=true"))["items"]!.AsArray(),
            x => x!.Id() == cheque && x!["regularise"]!.GetValue<bool>());
        Assert.DoesNotContain((await ccli.Session.GetOk($"{Recouvrement}/impayes?entite=BBR"))["items"]!.AsArray(), x => x!.Id() == cheque);
    }

    [FactIntegration]
    public async Task Le_carnet_lit_le_commande_moins_le_livre_compte_l_estime_a_relier_et_sort_l_affaire_livree()
    {
        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var autreTc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var manager = await PersonneAsync(Roles.ManagerCommercial);
        var (p, client, dalles) = await Prep.ProjetLivrableAsync(Entites.Bbr, dalles: 2);
        var fiche = await FicheAsync(client, tc.Id);
        async Task<Guid> AffaireAsync(string projet, decimal caEstime) => (await tc.Session.PostOk("/api/commercial/affaires", new
        {
            ficheId = fiche, entite = Entites.Bbr, projet, source = "terrain", ville = "Casablanca", caEstime, produits = new[] { "post_tension" },
        })).Id();

        // Affaire accrochée à la main, sans pièce : « estimé, à relier ». Affaire liée au projet (devis validé) : accrochée d'office.
        var estimee = await AffaireAsync("Villa Anfa", 500_000m);
        await tc.Session.PostOk($"/api/commercial/affaires/{estimee}/statut", new { statut = "accrochee" });
        var liee = await AffaireAsync("Résidence Atlas", 900_000m);
        await tc.Session.PostOk($"/api/commercial/affaires/{liee}/liens", new { type = TypesPiece.Projet, cibleId = p.Id() });
        await Prep.BonLivraisonAsync(p.Id(), [dalles[0]]);
        var commande = await AvecAsync(async sp => (await sp.GetRequiredService<IDevisLookup>().ValidesParProjetsAsync([p.Id()]))[p.Id()].NetHT);
        var livre = await AvecAsync(async sp => (await sp.GetRequiredService<ICarnetProjets>().LivraisonsAsync([p.Id()])).Single().LivreHT);
        Assert.True(livre > 0 && livre < commande);

        JsonNode LigneDe(JsonNode carnet, Guid affaire) => carnet["lignes"]!.AsArray().Single(x => x!["affaireId"]!.GetValue<Guid>() == affaire)!;
        var c = await tc.Session.GetOk(Carnet);
        Assert.Equal(2, c["lignes"]!.AsArray().Count);
        var e = LigneDe(c, estimee);
        Assert.Equal(("estime", true, 500_000m, 0m, 500_000m), (e.Texte("origine"), e["estimeARelier"]!.GetValue<bool>(), e.Nombre("commande"), e.Nombre("livre"), e.Nombre("reste")));
        var l = LigneDe(c, liee);
        Assert.Equal(("pieces", commande, livre, commande - livre), (l.Texte("origine"), l.Nombre("commande"), l.Nombre("livre"), l.Nombre("reste")));
        Assert.Equal(500_000m + commande - livre, c["totaux"]!.Nombre("reste"));
        Assert.Equal((1, 500_000m), (c["totaux"]!["estimeARelier"]!["nombre"]!.GetValue<int>(), c["totaux"]!["estimeARelier"]!.Nombre("montant")));
        // Nouveau technico-commercial sans CA sur trois mois : pas de visibilité.
        Assert.Null(c["visibilite"]);
        Assert.Empty(c["commerciaux"]!.AsArray());
        Assert.Empty((await autreTc.Session.GetOk(Carnet))["lignes"]!.AsArray());

        // Prévisions de livraison sur la grille : le titulaire sur ses affaires, la direction commerciale sur toutes ; un autre technico-commercial non.
        var mois = c["mois"]!.AsArray();
        int Annee(int i) => mois[i]!["annee"]!.GetValue<int>();
        int Mois(int i) => mois[i]!["mois"]!.GetValue<int>();
        var ok = await tc.Session.PutOk($"{Carnet}/previsions", new
        {
            lignes = new[]
            {
                new { affaireId = estimee, annee = Annee(0), mois = Mois(0), montant = (decimal?)100_000m },
                new { affaireId = liee, annee = Annee(1), mois = Mois(1), montant = (decimal?)50_000m },
            },
        });
        Assert.Equal(2, ok["enregistrees"]!.GetValue<int>());
        await manager.Session.PutOk($"{Carnet}/previsions", new { lignes = new[] { new { affaireId = estimee, annee = Annee(2), mois = Mois(2), montant = (decimal?)40_000m } } });
        Assert.Equal(HttpStatusCode.NotFound, (await autreTc.Session.PutAsync($"{Carnet}/previsions", new { lignes = new[] { new { affaireId = estimee, annee = Annee(0), mois = Mois(0), montant = (decimal?)1m } } })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await tc.Session.PutAsync($"{Carnet}/previsions", new { lignes = new[] { new { affaireId = estimee, annee = Annee(0), mois = Mois(0), montant = (decimal?)-1m } } })).StatusCode);
        var ouverte = await AffaireAsync("Immeuble Ville", 10_000m);
        Assert.Equal(HttpStatusCode.Conflict, (await tc.Session.PutAsync($"{Carnet}/previsions", new { lignes = new[] { new { affaireId = ouverte, annee = Annee(0), mois = Mois(0), montant = (decimal?)1m } } })).StatusCode);

        var relu = LigneDe(await tc.Session.GetOk(Carnet), estimee);
        Assert.Equal([100_000m, 0m, 40_000m, 0m, 0m, 0m], relu["previsions"]!.AsArray().Select(x => x!.GetValue<decimal>()).ToArray());
        Assert.Equal(360_000m, relu.Nombre("nonPlanifie"));
        // Montant vidé : la prévision est retirée.
        var retrait = await tc.Session.PutOk($"{Carnet}/previsions", new { lignes = new[] { new { affaireId = estimee, annee = Annee(2), mois = Mois(2), montant = (decimal?)null } } });
        Assert.Equal(1, retrait["retirees"]!.GetValue<int>());

        // Toutes les dalles livrées : l'affaire liée est entièrement livrée (D16) et sort du carnet.
        await Prep.BonLivraisonAsync(p.Id(), [dalles[1]]);
        var fin = await tc.Session.GetOk(Carnet);
        Assert.DoesNotContain(fin["lignes"]!.AsArray(), x => x!["affaireId"]!.GetValue<Guid>() == liee);
        Assert.Contains(fin["lignes"]!.AsArray(), x => x!["affaireId"]!.GetValue<Guid>() == estimee);
        // La direction filtre par commercial.
        var filtre = await manager.Session.GetOk($"{Carnet}?entite=BBR&commercialId={tc.Id}");
        Assert.All(filtre["lignes"]!.AsArray(), x => Assert.Equal(tc.Id, x!["commercialId"]!.GetValue<Guid>()));
        Assert.Contains(filtre["lignes"]!.AsArray(), x => x!["affaireId"]!.GetValue<Guid>() == estimee);
    }
}
