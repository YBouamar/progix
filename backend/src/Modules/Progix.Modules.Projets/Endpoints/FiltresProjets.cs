using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <summary>
/// Filtres de la page « Projets » (demandés le 2026-12-28). Ils se cumulent. Une personne ou un partenaire se choisit par son identifiant,
/// ou « aucun » pour les projets où il n'est pas renseigné. Seules les affectations en cours comptent.
/// </summary>
public record FiltresProjets(string? Client, string? IngenieurEtude, string? IngenieurExecution, string? ChefChantier, string? Dessinateur,
    string? Bet, string? Bct, string? Laboratoire, string? Architecte, string? Commercial, string? Type, string? Ouvrage,
    DateOnly? Du, DateOnly? Au, DateOnly? EtudeDu, DateOnly? EtudeAu)
{
    public const string Aucun = "aucun";

    /// <summary>Un identifiant illisible ne désigne personne : la liste est vide, elle ne montre pas tout.</summary>
    private static Guid Id(string v) => Guid.TryParse(v, out var id) ? id : Guid.Empty;

    public IQueryable<Projet> Appliquer(IQueryable<Projet> projets, ProjetsDbContext db)
    {
        if (!string.IsNullOrWhiteSpace(Client)) { var c = Id(Client); projets = projets.Where(p => p.ClientId == c); }
        if (!string.IsNullOrWhiteSpace(Type)) projets = projets.Where(p => p.TypeConstruction == Type);
        if (!string.IsNullOrWhiteSpace(Ouvrage)) projets = projets.Where(p => p.TypeOuvrage == Ouvrage);
        if (Commercial == Aucun) projets = projets.Where(p => p.CommercialId == null);
        else if (!string.IsNullOrWhiteSpace(Commercial)) { var c = Id(Commercial); projets = projets.Where(p => p.CommercialId == c); }

        foreach (var (fonction, choix) in new[] { (Fonctions.IngenieurEtude, IngenieurEtude), (Fonctions.Ingenieur, IngenieurExecution), (Fonctions.ChefChantier, ChefChantier) })
        {
            if (string.IsNullOrWhiteSpace(choix)) continue;
            var actives = db.Affectations.Where(a => a.Fonction == fonction && a.Fin == null);
            if (choix == Aucun) projets = projets.Where(p => !actives.Any(a => a.ProjetId == p.Id));
            else { var u = Id(choix); projets = projets.Where(p => actives.Any(a => a.ProjetId == p.Id && a.UserId == u)); }
        }

        // Un dessinateur est affecté à une dalle : le projet est le sien dès qu'une de ses dalles l'est.
        if (!string.IsNullOrWhiteSpace(Dessinateur))
        {
            var actives = from a in db.AffectationsExecution join d in db.Dalles on a.DalleId equals d.Id where a.Fin == null select new { d.ProjetId, a.UserId };
            if (Dessinateur == Aucun) projets = projets.Where(p => !actives.Any(a => a.ProjetId == p.Id));
            else { var u = Id(Dessinateur); projets = projets.Where(p => actives.Any(a => a.ProjetId == p.Id && a.UserId == u)); }
        }

        foreach (var (role, choix) in new[] { ("bet", Bet), ("bct", Bct), ("laboratoire", Laboratoire), ("architecte", Architecte) })
        {
            if (string.IsNullOrWhiteSpace(choix)) continue;
            var liens = db.ProjetPartenaires.Where(x => x.Role == role);
            if (choix == Aucun) projets = projets.Where(p => !liens.Any(x => x.ProjetId == p.Id));
            else { var id = Id(choix); projets = projets.Where(p => liens.Any(x => x.ProjetId == p.Id && x.PartenaireId == id)); }
        }

        if (Du is { } du) projets = projets.Where(p => p.DateCreation >= du);
        if (Au is { } au) projets = projets.Where(p => p.DateCreation <= au);
        if (EtudeDu is { } edu) projets = projets.Where(p => p.DateEtude >= edu);
        if (EtudeAu is { } eau) projets = projets.Where(p => p.DateEtude <= eau);
        return projets;
    }

    /// <summary>Choix proposés : seulement ce que portent les projets non supprimés, pour ne pas proposer un filtre sans résultat.</summary>
    public static async Task<object> ChoixAsync(ProjetsDbContext db, IPartenairesLookup partenaires, ClaimsPrincipal user)
    {
        // Les choix suivent la liste : rien n'y vient d'un projet que la personne n'y voit pas.
        var projets = PerimetreProjets.Liste(db, user, db.Projets.AsNoTracking().Where(p => !p.Supprime));
        var affectes = await (from a in db.Affectations.AsNoTracking() join p in projets on a.ProjetId equals p.Id where a.Fin == null
                              select new { a.Fonction, a.UserId, a.UserNom, a.CreatedAt }).ToListAsync();
        var dessin = await (from a in db.AffectationsExecution.AsNoTracking() join d in db.Dalles on a.DalleId equals d.Id join p in projets on d.ProjetId equals p.Id
                            where a.Fin == null select new { a.UserId, a.UserNom, a.CreatedAt }).ToListAsync();
        var liens = await (from x in db.ProjetPartenaires.AsNoTracking() join p in projets on x.ProjetId equals p.Id select new { x.Role, x.PartenaireId }).Distinct().ToListAsync();
        var clients = await projets.Select(p => p.ClientId).Distinct().ToListAsync();
        var commerciaux = await projets.Where(p => p.CommercialId != null).Select(p => new { Id = p.CommercialId!.Value, p.CommercialNom, p.CreatedAt }).ToListAsync();
        var noms = await partenaires.NomsAsync(clients.Concat(liens.Select(l => l.PartenaireId)).Distinct());

        // Le nom est celui de l'affectation la plus récente : une personne renommée n'apparaît qu'une fois.
        static object[] Trier(IEnumerable<(Guid Id, string? Nom, DateTime Le)> x) =>
            x.GroupBy(y => y.Id).Select(g => (Id: g.Key, Nom: g.OrderByDescending(y => y.Le).First().Nom ?? "")).OrderBy(y => y.Nom, StringComparer.CurrentCultureIgnoreCase)
                .Select(y => (object)new { id = y.Id, nom = y.Nom }).ToArray();
        object[] Personnes(string fonction) => Trier(affectes.Where(a => a.Fonction == fonction).Select(a => (a.UserId, (string?)a.UserNom, a.CreatedAt)));
        object[] Partenaires(string role) => Trier(liens.Where(l => l.Role == role).Select(l => (l.PartenaireId, noms.GetValueOrDefault(l.PartenaireId), default(DateTime))));
        return new
        {
            client = Trier(clients.Select(c => (c, noms.GetValueOrDefault(c), default(DateTime)))),
            ingenieurEtude = Personnes(Fonctions.IngenieurEtude), ingenieurExecution = Personnes(Fonctions.Ingenieur), chefChantier = Personnes(Fonctions.ChefChantier),
            dessinateur = Trier(dessin.Select(a => (a.UserId, (string?)a.UserNom, a.CreatedAt))),
            bet = Partenaires("bet"), bct = Partenaires("bct"), laboratoire = Partenaires("laboratoire"), architecte = Partenaires("architecte"),
            commercial = Trier(commerciaux.Select(c => (c.Id, c.CommercialNom, c.CreatedAt))),
        };
    }
}
