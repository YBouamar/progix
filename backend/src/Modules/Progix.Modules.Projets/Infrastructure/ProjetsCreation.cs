using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Application;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Endpoints;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Projet créé par la validation d'une demande de devis (décidé le 2026-12-14) : mêmes contrôles qu'une création à l'écran (type et activité proposés,
/// client connu), numéro par société et par an, plus une dalle (ou zone) de la surface estimée pour que le devis brouillon puisse s'ouvrir.
/// </summary>
public class ProjetsCreation(ProjetsDbContext db, IPartenairesLookup partenaires, IUtilisateursLookup utilisateurs, ISynchroIngenieurDevis synchro) : IProjetsCreation
{
    public async Task<ProjetCree> CreerAsync(NouveauProjet n, string par, CancellationToken ct = default)
    {
        var libelle = n.Libelle.Trim();
        if (libelle.Length > 200) libelle = libelle[..200];
        var input = new ProjetInput(libelle, n.ClientId, null, null, n.Entite, n.TypeConstruction, n.Description, n.Adresse, n.Ville, null, null, n.Activite);
        var erreurs = await ProjetsEndpoints.Valider(input, partenaires, db, null);
        if (erreurs.Count > 0) return new(null, null, string.Join(" ", erreurs.Values.SelectMany(v => v)));
        // Le commercial de la demande devient celui du projet s'il est une personne active de qualité commercial (comme à l'écran).
        var commercial = n.CommercialId is Guid cid ? (await utilisateurs.ParQualiteAsync(Droits.QualiteCommercial, ct)).FirstOrDefault(u => u.Id == cid) : null;
        // Niveau de la zone créée : le rez-de-chaussée s'il est proposé, sinon le premier niveau proposé.
        var niveaux = await db.Niveaux.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Ordre).Select(x => x.Valeur).ToListAsync(ct);
        var niveau = niveaux.Contains(0) ? 0 : niveaux.FirstOrDefault();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        var p = new Projet
        {
            Code = $"{n.Entite}-{date.Year}-{await db.NumeroSuivantAsync($"projet:{n.Entite}:{date.Year}", ct):00000}",
            Entite = n.Entite, DateCreation = date, CreePar = par,
        };
        ProjetsEndpoints.Appliquer(p, input, commercial);
        p.Activite = n.Activite;
        db.Projets.Add(p);
        await db.SaveChangesAsync(ct);
        db.Dalles.Add(new Dalle
        {
            ProjetId = p.Id, Numero = await db.NumeroSuivantAsync($"dalle:{p.Id:N}", ct), Niveau = niveau,
            Detail = n.DetailZone.Length > 200 ? n.DetailZone[..200] : n.DetailZone, Surface = Math.Round(n.Surface, 2),
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(p.Id, p.Code, null);
    }

    public async Task<string?> AffecterIngenieurAsync(Guid projetId, string fonction, Guid userId, DateOnly lancement, CancellationToken ct = default)
    {
        if (!Fonctions.EstIngenieur(fonction)) return "Rôle d'ingénieur inconnu.";
        if (!await db.Projets.AnyAsync(p => p.Id == projetId && !p.Supprime, ct)) return "Projet introuvable.";
        var personne = (await utilisateurs.ParQualiteAsync(Droits.QualiteIngenieur, ct)).FirstOrDefault(u => u.Id == userId);
        if (personne is null) return "Ingénieur introuvable ou inactif.";
        await EquipeEndpoints.AffecterIngenieurAsync(db, projetId, fonction, personne, lancement);
        // L'ingénieur du devis du projet est aussi celui de ses brouillons (décidé le 2026-12-14).
        if (fonction == Fonctions.IngenieurDevis) await synchro.AppliquerAsync(projetId, personne.Id, personne.Nom, ct);
        return null;
    }
}
