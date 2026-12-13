using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>État d'un lien d'affaire après lecture de sa pièce.</summary>
public static class EtatsLien
{
    /// <summary>Pièce du client et de la société de l'affaire : elle compte pour le statut.</summary>
    public const string Actif = "actif";
    /// <summary>Projet supprimé ou pièce de vente supprimée : le lien reste affiché « supprimée », il ne compte plus.</summary>
    public const string Supprime = "supprime";
    /// <summary>Le client du projet ou de la pièce a changé : le lien ne compte plus (recul, D4).</summary>
    public const string AutreClient = "autre_client";
    public const string AutreSociete = "autre_societe";
}

/// <summary>
/// Lecture des pièces liées aux affaires (lot 6, réserve L10 : la lecture fait foi) et recalcul de leur statut (décision D4, concrétisation D16).
/// Pièces lues par contrats : devis des projets (<see cref="IPiecesAffaire"/> source « projets »), commandé par projet
/// (<see cref="IDevisLookup.ValidesParProjetsAsync"/>), dalles livrées (<see cref="ICarnetProjets"/>), devis et commandes de vente
/// (<see cref="IPiecesAffaire"/> source « negoce ») et livraison complète des commandes (<see cref="ICarnetVentes"/>).
/// Seules comptent les pièces du client (partenaire de la fiche) et de la société de l'affaire, d'un projet non supprimé.
/// Recalcul à l'ouverture de l'affaire, à la création ou au retrait d'un lien, à chaque avis de <see cref="ISuiviAffaires"/> et chaque nuit.
/// Service enregistré dans le module par <see cref="Creer"/> (passe du 2026-12-13) : à injecter.
/// </summary>
public sealed class PiecesAffaires(CommercialDbContext db, IProjetsLookup projets, IDevisLookup devis, IEnumerable<IPiecesAffaire> sources,
    ICarnetProjets? carnetProjets, ICarnetVentes? carnetVentes, ServiceAvis avis, ILogger journal)
{
    /// <summary>Nom des traces écrites par l'application dans la chronologie.</summary>
    public const string Auteur = "PROGIX";

    public static PiecesAffaires Creer(IServiceProvider sp) => new(
        sp.GetRequiredService<CommercialDbContext>(), sp.GetRequiredService<IProjetsLookup>(), sp.GetRequiredService<IDevisLookup>(),
        sp.GetServices<IPiecesAffaire>(), sp.GetService<ICarnetProjets>(), sp.GetService<ICarnetVentes>(), sp.GetRequiredService<ServiceAvis>(),
        sp.GetRequiredService<ILoggerFactory>().CreateLogger<PiecesAffaires>());

    /// <summary>Lien lu : sa pièce principale et, selon le type, les devis du projet, le commandé, le livré ou les commandes de vente.</summary>
    public sealed record LienLu(LienAffaire Lien, string Etat, ProjetResume? Projet, CommandeProjet? Commande, LivraisonsProjet? Livraisons,
        IReadOnlyList<PieceAffaire> Pieces, IReadOnlyList<CommandeVenteResume> CommandesVente);

    public sealed record Lecture(Affaire Affaire, Guid? PartenaireId, IReadOnlyList<LienLu> Liens, Pipeline.EtatPieces Etat);

    private static DateOnly Jour(DateTime? d) => DateOnly.FromDateTime(d ?? DateTime.UtcNow);

    /// <summary>Lit les pièces liées des affaires données, en un appel par contrat.</summary>
    public async Task<IReadOnlyList<Lecture>> LireAsync(IReadOnlyList<Affaire> affaires, CancellationToken ct = default)
    {
        if (affaires.Count == 0) return [];
        var ids = affaires.Select(a => a.Id).ToList();
        var ficheIds = affaires.Select(a => a.FicheId).Distinct().ToList();
        var partenaires = await db.Fiches.AsNoTracking().Where(f => ficheIds.Contains(f.Id)).Select(f => new { f.Id, f.PartenaireId }).ToDictionaryAsync(f => f.Id, f => f.PartenaireId, ct);
        var liens = await db.Liens.AsNoTracking().Where(l => ids.Contains(l.AffaireId)).OrderBy(l => l.CreatedAt).ToListAsync(ct);

        var projetIds = liens.Where(l => l.Type == TypesPiece.Projet).Select(l => l.CibleId).Distinct().ToList();
        var projetsLus = projetIds.Count == 0 ? new Dictionary<Guid, ProjetResume>() : await projets.ProjetsAsync(projetIds, ct);
        var actifs = projetsLus.Values.Where(p => !p.Supprime).Select(p => p.Id).ToList();
        var sourceProjets = sources.FirstOrDefault(s => s.Source == SourcesPieces.Projets);
        var sourceNegoce = sources.FirstOrDefault(s => s.Source == SourcesPieces.Negoce);
        var devisProjets = actifs.Count > 0 && sourceProjets is not null ? await sourceProjets.PiecesAsync(actifs, ct) : [];
        var commandes = actifs.Count > 0 ? await devis.ValidesParProjetsAsync(actifs, ct) : new Dictionary<Guid, CommandeProjet>();
        var livraisons = commandes.Count > 0 && carnetProjets is not null
            ? (await carnetProjets.LivraisonsAsync(commandes.Keys.ToList(), ct)).GroupBy(l => l.ProjetId).ToDictionary(g => g.Key, g => g.First())
            : new Dictionary<Guid, LivraisonsProjet>();

        var venteIds = liens.Where(l => l.Type is TypesPiece.DevisVente or TypesPiece.CommandeVente).Select(l => l.CibleId).Distinct().ToList();
        var piecesVentes = venteIds.Count > 0 && sourceNegoce is not null ? await sourceNegoce.PiecesAsync(venteIds, ct) : [];
        var commandeIds = piecesVentes.Where(p => p.Type == TypesPiece.CommandeVente).Select(p => p.Id).Distinct().ToList();
        var commandesVentes = commandeIds.Count > 0 && carnetVentes is not null
            ? (await carnetVentes.CommandesAsync(commandeIds, null, null, ct)).GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First())
            : new Dictionary<Guid, CommandeVenteResume>();

        var resultat = new List<Lecture>();
        foreach (var a in affaires)
        {
            var partenaire = partenaires.GetValueOrDefault(a.FicheId);
            var lus = new List<LienLu>();
            var retenues = new List<Pipeline.Commande>();
            var commandesVues = new HashSet<Guid>();
            DateOnly? remis = null;
            void Remis(DateTime? le)
            {
                if (le is null) return;
                var j = Jour(le);
                if (remis is null || j < remis) remis = j;
            }
            string Etat(Guid clientId, string entite) =>
                clientId != partenaire ? EtatsLien.AutreClient : entite != a.Entite ? EtatsLien.AutreSociete : EtatsLien.Actif;

            foreach (var l in liens.Where(x => x.AffaireId == a.Id))
            {
                if (l.Type == TypesPiece.Projet)
                {
                    var p = projetsLus.GetValueOrDefault(l.CibleId);
                    if (p is null || p.Supprime)
                    {
                        lus.Add(new LienLu(l, EtatsLien.Supprime, p, null, null, [], []));
                        continue;
                    }
                    var etat = Etat(p.ClientId, p.Entite);
                    var pieces = devisProjets.Where(x => x.CibleId == p.Id).ToList();
                    var cmd = commandes.GetValueOrDefault(p.Id);
                    var liv = livraisons.GetValueOrDefault(p.Id);
                    if (etat == EtatsLien.Actif)
                    {
                        foreach (var d in pieces.Where(x => x.Etat != "brouillon")) Remis(d.EnvoyeLe);
                        if (cmd is not null)
                        {
                            var livrees = liv?.DallesLivrees.ToHashSet() ?? [];
                            retenues.Add(new Pipeline.Commande(Jour(cmd.PremiereValidation), cmd.DallesCommandees.Count > 0 && cmd.DallesCommandees.All(livrees.Contains)));
                        }
                    }
                    lus.Add(new LienLu(l, etat, p, cmd, liv, pieces, []));
                }
                else
                {
                    var pieces = l.Type == TypesPiece.DevisVente
                        ? piecesVentes.Where(x => x.Id == l.CibleId || (x.Type == TypesPiece.CommandeVente && x.CibleId == l.CibleId)).ToList()
                        : piecesVentes.Where(x => x.Id == l.CibleId).ToList();
                    var principale = pieces.FirstOrDefault(x => x.Id == l.CibleId);
                    var etat = principale is null ? EtatsLien.Supprime : Etat(principale.ClientId, principale.Entite);
                    var cmdsVente = pieces.Where(x => x.Type == TypesPiece.CommandeVente).Select(x => commandesVentes.GetValueOrDefault(x.Id)).OfType<CommandeVenteResume>().ToList();
                    if (etat == EtatsLien.Actif)
                    {
                        foreach (var d in pieces.Where(x => x.Type == TypesPiece.DevisVente)) Remis(d.EnvoyeLe);
                        foreach (var c in pieces.Where(x => x.Type == TypesPiece.CommandeVente && x.Etat != "annule" && x.ClientId == partenaire && x.Entite == a.Entite))
                            if (commandesVues.Add(c.Id))
                                retenues.Add(new Pipeline.Commande(Jour(c.ValideLe), commandesVentes.GetValueOrDefault(c.Id)?.EntierementLivree == true));
                    }
                    lus.Add(new LienLu(l, etat, null, null, null, pieces, cmdsVente));
                }
            }
            resultat.Add(new Lecture(a, partenaire, lus, new Pipeline.EtatPieces(lus.Count > 0, remis, retenues)));
        }
        return resultat;
    }

    private static readonly IReadOnlyDictionary<string, string> LibellesEvenement = new Dictionary<string, string>
    {
        [EvenementsPiece.Envoye] = "envoyé", [EvenementsPiece.Signe] = "signé", [EvenementsPiece.Valide] = "validé", [EvenementsPiece.Rejete] = "rejeté",
        [EvenementsPiece.Remplace] = "remplacé", [EvenementsPiece.Annule] = "annulé", [EvenementsPiece.Supprime] = "supprimé",
        [EvenementsPiece.CommandeCreee] = "commande créée", [EvenementsPiece.Livre] = "livraison", [EvenementsPiece.Restaure] = "restauré",
    };

    /// <summary>Motif d'un changement automatique, écrit dans la chronologie et dans l'avis de recul.</summary>
    public static string Motif(Pipeline.Decision d, string avant) => d.Statut switch
    {
        _ when d.Recul => "plus aucun devis lié validé ni commande de vente en cours",
        StatutsAffaire.DevisRemis => "devis lié envoyé au client ou devis de vente signé",
        StatutsAffaire.Accrochee when avant == StatutsAffaire.Concretisee => "commande plus entièrement livrée",
        StatutsAffaire.Accrochee => "devis lié validé ou commande de vente créée",
        StatutsAffaire.Concretisee => "toutes les zones du devis validé ont leur bon, ou toute la commande est livrée",
        _ => "pièces liées",
    };

    /// <summary>
    /// Recalcule le statut des affaires (suivies par le contexte) d'après leurs pièces, enregistre, trace chaque changement dans la chronologie
    /// et avertit le commercial d'un recul. <paramref name="pieceId"/> et <paramref name="evenement"/> précisent la cause (avis d'un module).
    /// Rend le nombre d'affaires dont le statut a changé.
    /// </summary>
    public async Task<int> RecalculerAsync(IReadOnlyList<Affaire> affaires, Guid? pieceId = null, string? evenement = null, CancellationToken ct = default)
    {
        var lectures = await LireAsync(affaires, ct);
        var reculs = new List<(Affaire Affaire, string Texte)>();
        var changements = 0;
        foreach (var l in lectures)
        {
            var a = l.Affaire;
            a.RecalculeLe = DateTime.UtcNow;
            var d = Pipeline.Decider(a.Statut, l.Etat);
            if (d.Statut is null) continue;
            var avant = a.Statut;
            var date = d.Statut == StatutsAffaire.DevisRemis ? l.Etat.RemisLe : l.Etat.AccrocheeLe;
            Pipeline.Appliquer(a, d.Statut, date ?? DateOnly.FromDateTime(DateTime.UtcNow));
            var cause = Cause(l, pieceId, evenement);
            var motif = Motif(d, avant) + (cause is null ? "" : $" ; {cause}");
            db.Activites.Add(new ActiviteCommerciale
            {
                Type = TypesActivite.ChangementStatut, AffaireId = a.Id, FicheId = a.FicheId, AuteurNom = Auteur,
                Contenu = $"Statut : {Pipeline.Libelle(avant)} → {Pipeline.Libelle(d.Statut)} ({motif}).",
            });
            if (d.Recul) reculs.Add((a, motif));
            changements++;
        }
        await db.SaveChangesAsync(ct);
        foreach (var (a, motif) in reculs)
        {
            try
            {
                await avis.AvertirAsync([a.CommercialId], GenresAvis.Alerte, $"Affaire {a.Code} revenue en négociation", $"{a.Projet} : {motif}.",
                    $"/commercial/affaires/{a.Id}", a.Entite, null, ct);
            }
            catch (Exception e) { journal.LogError(e, "Avis de recul de l'affaire {Code} en échec.", a.Code); }
        }
        return changements;
    }

    /// <summary>Pièce à l'origine d'un avis, désignée par son numéro : « DEV-00012-2026 v2 rejeté ».</summary>
    private static string? Cause(Lecture l, Guid? pieceId, string? evenement)
    {
        if (pieceId is null || evenement is null) return null;
        var piece = l.Liens.SelectMany(x => x.Pieces).FirstOrDefault(p => p.Id == pieceId);
        var quoi = LibellesEvenement.GetValueOrDefault(evenement, evenement);
        if (piece is null) return $"pièce {quoi}";
        return piece.Type == TypesPiece.Devis ? $"{piece.Numero} v{piece.Version} {quoi}" : $"{piece.Numero} {quoi}";
    }

    // ---------- Devis signé et cacheté (décision D8)

    /// <summary>Type de contenu d'un fichier déposé, d'après son extension (le devis signé est un PDF ou une image numérisée).</summary>
    public static string TypeContenu(string nom) => Path.GetExtension(nom).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".tif" or ".tiff" => "image/tiff",
        _ => "application/octet-stream",
    };

    /// <summary>
    /// Devis signé et cacheté par le client (contexte <see cref="IDevisDocuments.ContexteSigne"/>) : le dépôt le plus récent, lu par
    /// <see cref="IFichiersContenu"/>, ou null s'il n'y en a pas. Le PDF produit par PROGIX (signature électronique) n'est pas servi ici.
    /// </summary>
    public static async Task<(string Nom, string TypeContenu, MemoryStream Contenu)?> DevisSigneAsync(IFichiersContenu fichiers, Guid devisId, CancellationToken ct = default)
    {
        var depot = (await fichiers.ListerAsync(IDevisDocuments.ContexteSigne, devisId, null, ct)).OrderByDescending(f => f.Date).FirstOrDefault();
        if (depot is null) return null;
        var lu = await fichiers.LireAsync(IDevisDocuments.ContexteSigne, depot.Id, ct);
        if (lu is not { } x) return null;
        return (x.Fichier.Nom, TypeContenu(x.Fichier.Nom), x.Contenu);
    }
}
