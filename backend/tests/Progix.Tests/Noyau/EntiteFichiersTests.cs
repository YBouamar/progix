using System.Runtime.CompilerServices;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Progix.Modules.Fichiers.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Tests.Noyau;

/// <summary>
/// Comptes limités à une société (décidé le 2026-12-12) : fichiers déposés contrôlés par leur rattachement,
/// créations désignant un projet de l'autre société traitées comme un projet inexistant.
/// </summary>
public class EntiteFichiersTests
{
    private static ClaimsPrincipal Personne(string? entite) =>
        new(new ClaimsIdentity(entite is null ? [] : [new Claim(Droits.ClaimEntite, entite)], "test"));

    private static ProjetResume Projet(Guid id, string entite) => new(id, "P", "Projet", entite, Guid.NewGuid(), "batiment", false, []);

    [Fact]
    public void Un_projet_de_l_autre_societe_est_invisible_d_un_compte_limite()
    {
        var apt = Projet(Guid.NewGuid(), Entites.Apt);
        Assert.Null(Personne(Entites.Bbr).SiVisible(apt));
        Assert.Same(apt, Personne(Entites.Apt).SiVisible(apt));
        Assert.Same(apt, Personne(null).SiVisible(apt));
        Assert.Null(Personne(null).SiVisible(null));
    }

    [Theory]
    [InlineData("/api/fichiers/0b8f5d2e-3c1a-4f6b-9d7e-1a2b3c4d5e6f/contenu", "fichiers")]
    [InlineData("/api/fichiers/0b8f5d2e-3c1a-4f6b-9d7e-1a2b3c4d5e6f", "fichiers")]
    [InlineData("/api/fichiers/envois/0b8f5d2e-3c1a-4f6b-9d7e-1a2b3c4d5e6f/morceaux/3", "fichiers/envois")]
    [InlineData("/api/fichiers/envois/0b8f5d2e-3c1a-4f6b-9d7e-1a2b3c4d5e6f/terminer", "fichiers/envois")]
    public void Un_fichier_ouvert_par_son_identifiant_est_une_piece_visee(string chemin, string famille)
    {
        var piece = ControleDroits.PieceVisee(chemin);
        Assert.NotNull(piece);
        Assert.Equal(famille, piece.Value.Famille);
    }

    [Fact]
    public void La_liste_des_fichiers_n_est_pas_une_piece_visee() => Assert.Null(ControleDroits.PieceVisee("/api/fichiers"));

    private sealed class ContexteFaux(string code, string? famille) : IContexteFichiers
    {
        public string Contexte => code;
        public IReadOnlyList<string> Categories => [];
        public bool PeutDeposer(ClaimsPrincipal user) => true;
        public Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default) => Task.FromResult<string?>(null);
        public string? FamillePiece => famille;
    }

    private sealed class Pieces(string famille, Guid id, string entite) : IEntitesPieces
    {
        public Task<string?> EntiteAsync(string f, Guid i, CancellationToken ct = default) => Task.FromResult(f == famille && i == id ? entite : null);
    }

    private sealed class Projets(ProjetResume projet) : IProjetsLookup
    {
        public Task<ProjetResume?> ProjetAsync(Guid id, bool avecDalles = false, CancellationToken ct = default) => Task.FromResult(id == projet.Id ? projet : null);
        public Task<IReadOnlyDictionary<Guid, ProjetResume>> ProjetsAsync(IEnumerable<Guid> ids, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> RechercherAsync(string texte, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ProjetSansDevis>> SansDevisAsync(IReadOnlyCollection<Guid> avecDevis, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<bool> AccesChantierAsync(Guid projetId, Guid userId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Intervenant>> IntervenantsAsync(Guid projetId, CancellationToken ct = default) => throw new NotSupportedException();
    }

    [Fact]
    public async Task La_societe_d_un_fichier_est_celle_de_sa_piece_ou_de_son_projet()
    {
        var facture = Guid.NewGuid();
        var projet = Projet(Guid.NewGuid(), Entites.Apt);
        var services = new ServiceCollection().AddSingleton<IEntitesPieces>(new Pieces("factures", facture, Entites.Bbr)).BuildServiceProvider();
        var entites = new EntitesFichiers(services,
            [new ContexteFaux("piece", "factures"), new ContexteFaux("projet", IContexteFichiers.FamilleProjet), new ContexteFaux("libre", null)], new Projets(projet));

        Assert.Equal(Entites.Bbr, await entites.EntiteAsync("piece", facture));
        Assert.Equal(Entites.Apt, await entites.EntiteAsync("projet", projet.Id));
        // Sans rattachement à une société, ou cible introuvable : rien à cacher.
        Assert.Null(await entites.EntiteAsync("libre", Guid.NewGuid()));
        Assert.Null(await entites.EntiteAsync("piece", Guid.NewGuid()));
        Assert.Null(await entites.EntiteAsync("inconnu", facture));
    }

    /// <summary>Tout type de fichier des modules déclare son rattachement : sinon ses fichiers resteraient visibles de l'autre société.</summary>
    [Fact]
    public void Chaque_contexte_de_fichiers_declare_son_rattachement()
    {
        var types = new[] { typeof(Progix.Modules.Projets.ProjetsModule), typeof(Progix.Modules.Devis.DevisModule), typeof(Progix.Modules.Facturation.FacturationModule),
                typeof(Progix.Modules.Negoce.NegoceModule) }
            .SelectMany(m => m.Assembly.GetTypes())
            .Where(t => typeof(IContexteFichiers).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })
            .ToList();
        Assert.True(types.Count >= 15);
        foreach (var t in types)
        {
            var contexte = (IContexteFichiers)RuntimeHelpers.GetUninitializedObject(t);
            Assert.False(string.IsNullOrEmpty(contexte.FamillePiece), $"{t.Name} ne déclare pas le rattachement de ses fichiers.");
        }
    }
}
