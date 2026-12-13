using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Activité commerciale, lot 1 : contrats des modules Partenaires et Projets. Les contrats se prennent dans les services de l'API démarrée,
/// comme le module Commercial les recevra ; les vérifications passent par l'API, comme l'écran.
/// </summary>
public class CommercialPartenairesTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static readonly Random Hasard = new();
    private static string Chiffres(int n) => new(Enumerable.Range(0, n).Select(_ => (char)('0' + Hasard.Next(10))).ToArray());
    private static string Telephone() => "06" + Chiffres(8);

    private async Task<T> AvecService<T, TService>(Func<TService, Task<T>> action) where TService : notnull
    {
        using var scope = Bd.Api.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private Task<T> Ecriture<T>(Func<IPartenairesEcriture, Task<T>> action) => AvecService(action);

    private async Task<Guid> PartenaireAsync(string nom, string? ice, string telephone, string type = "client_final", string? email = null) =>
        (await Dir.PostOk("/api/partenaires", new
        {
            type, nature = "morale", raisonSociale = nom, ice, telephone, email, ville = "Rabat", exonereTva = false, contacts = Array.Empty<object>(),
        })).Id();

    private static NouveauPartenaire Nouveau(string nom, string? ice = null, string? telephone = null, string nature = "morale", string? cin = null) =>
        new("client_final", nature, nom, ice, null, null, null, cin, null, "Fès", telephone, null, []);

    [FactIntegration]
    public async Task Les_doublons_sont_les_memes_par_le_contrat_et_par_l_ecran()
    {
        var nom = $"Béton {Preparation.Lettres(8)} SARL";
        var ice = Chiffres(15);
        var tel = Telephone();
        var id = await PartenaireAsync(nom, ice, tel);
        var autreTel = Telephone();
        var memeTel = await PartenaireAsync($"Autre {Preparation.Lettres(8)}", null, "+212 " + tel[1..]);

        // Nom écrit autrement (casse, accents, ponctuation), téléphone avec indicatif.
        var saisi = nom.ToUpperInvariant().Replace("É", "E").Replace(" ", "-");
        var contrat = await Ecriture(e => e.DoublonsAsync(saisi, tel, ice, null));
        var bloquant = Assert.Single(contrat.Bloquants);
        Assert.Equal(id, bloquant.Id);
        Assert.Equal("ice", bloquant.Motif);
        // Le partenaire bloquant n'est pas répété parmi les probables ; celui au même téléphone l'est.
        Assert.DoesNotContain(contrat.Probables, p => p.Id == id);
        Assert.Contains(contrat.Probables, p => p.Id == memeTel && p.Motif == "telephone");

        var ecranBloquant = await Dir.GetOk($"/api/partenaires/doublon?ice={ice}");
        Assert.True(ecranBloquant["doublon"]!.GetValue<bool>());
        Assert.Equal(id, ecranBloquant.Id());

        var probables = await Ecriture(e => e.DoublonsAsync(saisi, tel, null, null));
        var ecran = (await Dir.GetOk($"/api/partenaires/doublons-probables?nom={Uri.EscapeDataString(saisi)}&telephone={tel}")).AsArray();
        Assert.Equal(probables.Probables.Select(p => p.Id).OrderBy(x => x), ecran.Select(x => x!.Id()).OrderBy(x => x));
        Assert.Contains(probables.Probables, p => p.Id == id && p.Motif == "nom");

        // Un autre téléphone et un autre nom : aucun doublon.
        Assert.Same(DoublonsPartenaire.Aucun, await Ecriture(e => e.DoublonsAsync($"Inconnu {Preparation.Lettres(10)}", autreTel, Chiffres(15), null)));
    }

    [FactIntegration]
    public async Task Une_personne_physique_saisie_a_l_ecran_retrouve_sa_fiche()
    {
        // L'écran envoie « prénom nom » ; la fiche affiche la civilité : le doublon probable est quand même trouvé.
        var nom = Preparation.Lettres(9);
        var id = (await Dir.PostOk("/api/partenaires", new
        {
            type = "client_final", nature = "physique", civilite = "Mme", prenom = "Salma", nomFamille = nom, cin = "Z" + Chiffres(6),
            nationalite = "Marocaine", exonereTva = false, contacts = Array.Empty<object>(),
        })).Id();
        var ecran = (await Dir.GetOk($"/api/partenaires/doublons-probables?nom={Uri.EscapeDataString($"Salma {nom}")}")).AsArray();
        Assert.Contains(ecran, x => x!.Id() == id);
        var contrat = await Ecriture(e => e.DoublonsAsync($"{nom} Salma", null, null, null));
        Assert.Contains(contrat.Probables, p => p.Id == id);
    }

    [FactIntegration]
    public async Task La_creation_refuse_un_ice_connu_et_demande_confirmation_sur_un_doublon_probable()
    {
        var nom = $"Promotion {Preparation.Lettres(8)}";
        var ice = Chiffres(15);
        var tel = Telephone();
        var existant = await PartenaireAsync(nom, ice, tel);

        var bloque = await Ecriture(e => e.CreerAsync(Nouveau("Tout autre nom", ice), malgreDoublonsProbables: true, "test"));
        Assert.Null(bloque.Id);
        Assert.Equal(existant, Assert.Single(bloque.Doublons.Bloquants).Id);
        Assert.Contains("existe déjà avec cet identifiant", bloque.Refus);

        var averti = await Ecriture(e => e.CreerAsync(Nouveau(nom), malgreDoublonsProbables: false, "test"));
        Assert.Null(averti.Id);
        Assert.Contains(averti.Doublons.Probables, p => p.Id == existant);
        Assert.NotNull(averti.Refus);

        var cree = await Ecriture(e => e.CreerAsync(Nouveau(nom, telephone: Telephone()) with
        {
            Contacts = [new ContactPartenaire("Karim Exemple", "Gérant", Telephone(), "karim@exemple.ma")],
        }, malgreDoublonsProbables: true, "test"));
        Assert.Null(cree.Refus);
        var fiche = await Dir.GetOk($"/api/partenaires/{cree.Id}");
        Assert.Equal(nom, fiche.Texte("nom"));
        Assert.Equal("client_final", fiche.Texte("type"));
        Assert.Equal("Karim Exemple", fiche["contacts"]!.AsArray().Single()!.Texte("nom"));
    }

    [FactIntegration]
    public async Task Une_personne_physique_se_cree_avec_sa_cin_et_une_cin_connue_bloque()
    {
        var cin = "K" + Chiffres(6);
        var nom = Preparation.Lettres(9);
        var cree = await Ecriture(e => e.CreerAsync(Nouveau($"Omar {nom}", nature: "physique", cin: cin.ToLowerInvariant()), false, "test"));
        Assert.Null(cree.Refus);
        var fiche = await Dir.GetOk($"/api/partenaires/{cree.Id}");
        Assert.Equal("Omar", fiche.Texte("prenom"));
        Assert.Equal(cin, fiche.Texte("cin"));

        var bloque = await Ecriture(e => e.CreerAsync(Nouveau($"Ali {Preparation.Lettres(9)}", nature: "physique", cin: cin), true, "test"));
        Assert.Null(bloque.Id);
        Assert.Equal("cin", Assert.Single(bloque.Doublons.Bloquants).Motif);
    }

    [FactIntegration]
    public async Task Une_coordonnee_existante_n_est_pas_remplacee_une_vide_se_complete()
    {
        var tel = Telephone();
        var id = await PartenaireAsync($"Coord {Preparation.Lettres(8)}", null, tel);

        var refus = await Ecriture(e => e.CompleterCoordonneesAsync(id, Telephone(), "nouveau@exemple.ma"));
        Assert.NotNull(refus);
        var fiche = await Dir.GetOk($"/api/partenaires/{id}");
        Assert.Equal(tel, fiche.Texte("telephone"));
        Assert.Null(fiche["email"]);

        Assert.Null(await Ecriture(e => e.CompleterCoordonneesAsync(id, null, "nouveau@exemple.ma")));
        fiche = await Dir.GetOk($"/api/partenaires/{id}");
        Assert.Equal("nouveau@exemple.ma", fiche.Texte("email"));
        Assert.Equal(tel, fiche.Texte("telephone"));

        Assert.NotNull(await Ecriture(e => e.CompleterCoordonneesAsync(Guid.NewGuid(), Telephone(), null)));
    }

    [FactIntegration]
    public async Task Un_contact_s_ajoute_et_les_coordonnees_se_lisent_avec_les_contacts()
    {
        var tel = Telephone();
        var id = await PartenaireAsync($"Contacts {Preparation.Lettres(8)}", null, tel, email: "fiche@exemple.ma");
        Assert.Null(await Ecriture(e => e.AjouterContactAsync(id, new ContactPartenaire("Nadia Exemple", "Acheteuse", "0522112233", null))));
        Assert.NotNull(await Ecriture(e => e.AjouterContactAsync(id, new ContactPartenaire("", null, null, null))));

        var coord = await AvecService<IReadOnlyDictionary<Guid, CoordonneesPartenaire>, IPartenairesLookup>(l => l.CoordonneesAsync([id, Guid.NewGuid()]));
        var c = Assert.Single(coord.Values);
        Assert.Equal(tel, c.Telephone);
        Assert.Equal("fiche@exemple.ma", c.Email);
        var contact = Assert.Single(c.Contacts);
        Assert.Equal(("Nadia Exemple", "Acheteuse", "0522112233"), (contact.Nom, contact.Fonction, contact.Telephone));
    }

    [FactIntegration]
    public async Task La_liste_des_clients_suit_la_regle_des_clients_sans_les_cessions()
    {
        var marque = Preparation.Lettres(10);
        var client = await PartenaireAsync($"Client {marque}", null, Telephone());
        var entreprise = await PartenaireAsync($"Entreprise {marque}", null, Telephone(), "entreprise_construction");
        var bet = await PartenaireAsync($"BET {marque}", null, Telephone(), "bet");
        var moa = await PartenaireAsync($"MOA {marque}", null, Telephone(), "maitre_ouvrage");
        var archive = await PartenaireAsync($"Archive {marque}", null, Telephone());
        await Dir.PostOk($"/api/partenaires/{archive}/archive?archive=true");
        // Un maître d'ouvrage devient client dès qu'il est client d'un projet.
        await Prep.ProjetAsync(moa, Entites.Bbr);

        var page = await AvecService<PageClients, IPartenairesLookup>(l => l.ClientsAsync(marque, 1, 50));
        Assert.Equal(new[] { client, entreprise, moa }.OrderBy(x => x), page.Items.Select(x => x.Id).OrderBy(x => x));
        Assert.Equal(3, page.Total);
        Assert.DoesNotContain(page.Items, x => x.Id == bet || x.Id == archive);
        Assert.Equal("maitre_ouvrage", page.Items.Single(x => x.Id == moa).Type);

        // Pagination.
        var premiere = await AvecService<PageClients, IPartenairesLookup>(l => l.ClientsAsync(marque, 1, 2));
        var seconde = await AvecService<PageClients, IPartenairesLookup>(l => l.ClientsAsync(marque, 2, 2));
        Assert.Equal(3, premiere.Total);
        Assert.Equal(2, premiere.Items.Count);
        Assert.Single(seconde.Items);
        Assert.Empty(premiere.Items.Select(x => x.Id).Intersect(seconde.Items.Select(x => x.Id)));

        // La fiche « société du groupe » (cession) n'est jamais un client commercial (décision D18).
        var groupe = await AvecService<PartenaireFiche?, IPartenairesLookup>(l => l.FicheGroupeAsync(CessionGroupe.Acheteur));
        Assert.NotNull(groupe);
        var tous = await AvecService<PageClients, IPartenairesLookup>(l => l.ClientsAsync(groupe!.Nom, 1, 100));
        Assert.DoesNotContain(tous.Items, x => x.Id == groupe!.Id);
    }

    [FactIntegration]
    public async Task Le_type_maitre_d_ouvrage_existe_et_n_ouvre_pas_de_situation_financiere()
    {
        var compteurs = (await Dir.GetOk("/api/partenaires/compteurs")).AsArray();
        Assert.Contains(compteurs, c => c!.Texte("type") == "maitre_ouvrage" && c!.Texte("label") == "Maître d'ouvrage");
        var id = await PartenaireAsync($"Al Omrane {Preparation.Lettres(8)}", null, Telephone(), "maitre_ouvrage");
        Assert.Equal("maitre_ouvrage", (await Dir.GetOk($"/api/partenaires/{id}")).Texte("type"));
    }

    [FactIntegration]
    public async Task Les_clients_des_projets_et_le_commercial_aligne_sur_l_affaire()
    {
        var clientId = await Prep.ClientAsync();
        var projet = await Prep.ProjetAsync(clientId, Entites.Bbr);
        var projetId = projet.Id();

        var clients = await AvecService<IReadOnlyCollection<Guid>, IProjetsLookup>(l => l.ClientsDesProjetsAsync());
        Assert.Contains(clientId, clients);

        // Un technico-commercial : accepté, le projet le porte.
        var nom = Preparation.Lettres(7);
        var liste = await Dir.PostOk("/api/commerciaux", new { prenom = "Vente", nom, email = $"{nom}@progix.example" });
        var tc = liste["commerciaux"]!.AsArray().Single(c => c!.Texte("nom") == $"Vente {nom}")!.Id();
        Assert.Null(await AvecService<string?, IProjetsStatut>(s => s.DefinirCommercialAsync(projetId, tc, "nom ignoré")));
        var lu = await Dir.GetOk($"/api/projets/{projetId}");
        Assert.Equal(tc, lu["commercialId"]!.GetValue<Guid>());
        Assert.Equal($"Vente {nom}", lu.Texte("commercial"));

        // Une personne sans la qualité commercial : refusée, rien ne change.
        var ingenieur = Preparation.Lettres(8);
        var u = await Dir.PostOk("/api/users", new { prenom = "Test", nom = ingenieur, email = $"{ingenieur}@progix.example", role = Roles.Ingenieur, password = BaseDeTest.MotDePasse });
        Assert.NotNull(await AvecService<string?, IProjetsStatut>(s => s.DefinirCommercialAsync(projetId, u.Id(), "Test")));
        Assert.Equal(tc, (await Dir.GetOk($"/api/projets/{projetId}"))["commercialId"]!.GetValue<Guid>());

        // Un projet supprimé ne change plus ; il ne compte plus parmi les clients des projets.
        await Dir.PostOk($"/api/projets/{projetId}/supprimer", new { motif = "test" });
        Assert.NotNull(await AvecService<string?, IProjetsStatut>(s => s.DefinirCommercialAsync(projetId, tc, "x")));
        Assert.NotNull(await AvecService<string?, IProjetsStatut>(s => s.DefinirCommercialAsync(Guid.NewGuid(), tc, "x")));
        Assert.DoesNotContain(clientId, await AvecService<IReadOnlyCollection<Guid>, IProjetsLookup>(l => l.ClientsDesProjetsAsync()));
        await Session.Verifier(await Dir.GetAsync($"/api/projets/{projetId}"), HttpStatusCode.OK, "projet supprimé encore lisible");
    }
}
