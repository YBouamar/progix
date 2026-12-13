using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>
/// D'un prospect à un client, sans doublon (lot 5, spécification 3.3, décision D3).
/// <list type="bullet">
/// <item>Rattachement d'une fiche à un partenaire : à un partenaire choisi, ou à un partenaire créé par <see cref="IPartenairesEcriture.CreerAsync"/>.
/// ICE ou CIN déjà connu : la création est refusée et la fiche se rattache au partenaire trouvé ; même nom ou même téléphone : la création attend
/// une confirmation (ou le choix d'un des partenaires proposés).</item>
/// <item>Après le rattachement, identité légale et contacts vivent sur la fiche partenaire : ceux du prospect sont vidés de la fiche commerciale,
/// après avoir complété les coordonnées vides du partenaire existant et ajouté le contact qui lui manque.</item>
/// <item>Un partenaire n'a qu'une fiche : si le partenaire a déjà la sienne, le prospect y est réuni (affaires, chronologie, portefeuille).</item>
/// <item>Statut « client » (D3) : d'office dès la première facture (lue par <see cref="IChiffreAffairesClients"/>, cessions exclues) ; la fin de
/// l'ouverture de compte (lot 7) appelle <see cref="PasserClient"/>.</item>
/// </list>
/// Service enregistré dans le module (passe du 2026-12-13) : à injecter ; les anciens points d'accès le construisent encore avec ses dépendances.
/// </summary>
public class Rattachement(CommercialDbContext db, IPartenairesEcriture ecriture, IPartenairesLookup partenaires, IEnumerable<IChiffreAffairesClients> chiffres)
{
    /// <summary>Types de partenaire qui font un client (BUSINESS_RULES 14) ; type par défaut d'un partenaire créé depuis un prospect : client final.</summary>
    public const string TypeParDefaut = "client_final";
    public static readonly IReadOnlyList<string> TypesClient = ["client_final", "entreprise_construction"];

    public const string Morale = "morale", Physique = "physique", Autre = "autre";

    /// <summary>Résultat d'un rattachement : fiche finale (celle du partenaire s'il en avait déjà une), ou doublons et motif du refus.</summary>
    /// <param name="Existant">Vrai si la fiche s'est rattachée à un partenaire déjà présent (choisi ou trouvé par son ICE ou sa CIN).</param>
    public sealed record Resultat(Guid? FicheId, Guid? PartenaireId, bool Existant, DoublonsPartenaire Doublons, string? Refus);

    /// <summary>Nature d'un prospect : morale avec un ICE ou un RC, physique avec une CIN, sinon autre (un nom suffit).</summary>
    public static string NatureDe(string? ice, string? rc, string? cin) =>
        !string.IsNullOrWhiteSpace(ice) || !string.IsNullOrWhiteSpace(rc) ? Morale : !string.IsNullOrWhiteSpace(cin) ? Physique : Autre;

    /// <summary>
    /// Partenaire à créer depuis une fiche. Personne physique : le nom s'écrit « prénom nom » (règle du lot 1). Le contact du prospect devient un
    /// contact du partenaire, sauf pour une personne physique (le contact est la personne elle-même).
    /// </summary>
    public static NouveauPartenaire VersPartenaire(FicheCommerciale f, string type)
    {
        var nature = NatureDe(f.Ice, f.Rc, f.Cin);
        List<ContactPartenaire> contacts = nature != Physique && !string.IsNullOrWhiteSpace(f.ContactNom) && Fiches.Cle(f.ContactNom) != Fiches.Cle(f.RaisonSociale)
            ? [new ContactPartenaire(f.ContactNom.Trim(), f.ContactFonction, f.Telephone, f.Email)] : [];
        return new NouveauPartenaire(type, nature, f.RaisonSociale, f.Ice, f.Rc, f.IdentifiantFiscal, f.Patente, f.Cin, f.Adresse, f.Ville, f.Telephone, f.Email, contacts);
    }

    /// <summary>Passe la fiche au statut client (D3). Rend faux si elle l'était déjà.</summary>
    public static bool PasserClient(CommercialDbContext db, FicheCommerciale f, DateTime le, string motif)
    {
        if (f.Statut == StatutsTiers.Client) return false;
        f.Statut = StatutsTiers.Client;
        f.DevenuClientLe = le;
        f.UpdatedAt = DateTime.UtcNow;
        db.Activites.Add(new ActiviteCommerciale { Type = TypesActivite.Note, Contenu = $"Devenu client : {motif}.", FicheId = f.Id, AuteurNom = "PROGIX" });
        return true;
    }

    /// <summary>Première facture et sociétés facturées de chaque partenaire (factures non annulées, cessions exclues par les contrats).</summary>
    public async Task<IReadOnlyDictionary<Guid, (DateOnly Premiere, IReadOnlySet<string> Entites)>> FacturesAsync(IEnumerable<Guid> partenaireIds, CancellationToken ct = default)
    {
        var ids = partenaireIds.ToHashSet();
        var resultat = new Dictionary<Guid, (DateOnly, IReadOnlySet<string>)>();
        if (ids.Count == 0) return resultat;
        var lignes = new List<LigneChiffreAffaires>();
        var au = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1);
        foreach (var source in chiffres) lignes.AddRange(await source.LignesAsync(new DateOnly(2000, 1, 1), au, null, ct));
        foreach (var g in lignes.Where(l => l.Type == TypesPiece.Facture && ids.Contains(l.ClientId)).GroupBy(l => l.ClientId))
            resultat[g.Key] = (g.Min(l => l.Date), g.Select(l => l.Entite).ToHashSet());
        return resultat;
    }

    /// <summary>D3 : les fiches encore prospects dont le partenaire a déjà une facture passent client (sans enregistrer). Rend le nombre de passages.</summary>
    public async Task<int> VerifierFacturesAsync(IEnumerable<FicheCommerciale> fiches, CancellationToken ct = default)
    {
        var aVoir = fiches.Where(f => f.Statut == StatutsTiers.Prospect && f.PartenaireId is not null).ToList();
        if (aVoir.Count == 0) return 0;
        var factures = await FacturesAsync(aVoir.Select(f => f.PartenaireId!.Value), ct);
        var n = 0;
        foreach (var f in aVoir)
            if (factures.TryGetValue(f.PartenaireId!.Value, out var x)
                && PasserClient(db, f, x.Premiere.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), $"première facture du {x.Premiere:dd/MM/yyyy}"))
                n++;
        return n;
    }

    /// <summary>
    /// Fiche d'un partenaire existant (proposé au lieu d'un nouveau prospect) : la sienne, ou une fiche créée, cliente si le partenaire est d'un
    /// type client ou déjà facturé. Refus pour une société du groupe (cessions exclues, D18) ou un partenaire introuvable.
    /// </summary>
    public async Task<(FicheCommerciale? Fiche, string? Refus)> FichePourPartenaireAsync(Guid partenaireId, CancellationToken ct = default)
    {
        var fiche = await db.Fiches.FirstOrDefaultAsync(f => f.PartenaireId == partenaireId, ct);
        if (fiche is not null) return (fiche, null);
        var p = (await partenaires.FichesAsync([partenaireId], ct)).GetValueOrDefault(partenaireId);
        if (p is null) return (null, "Client ou partenaire introuvable.");
        if (p.EntiteGroupe is not null) return (null, "Une société du groupe n'a pas de fiche commerciale (cessions exclues).");
        var identite = (await partenaires.IdentitesAsync([partenaireId], ct)).GetValueOrDefault(partenaireId);
        var facture = (await FacturesAsync([partenaireId], ct)).TryGetValue(partenaireId, out var x) ? x.Premiere : (DateOnly?)null;
        fiche = new FicheCommerciale
        {
            PartenaireId = partenaireId, RaisonSociale = p.Nom, CleDoublon = Fiches.Cle(p.Nom), Source = "autre", Ville = identite?.Ville,
            Nature = identite?.Nature ?? Autre,
            Statut = TypesClient.Contains(p.Type) || facture is not null ? StatutsTiers.Client : StatutsTiers.Prospect,
            StatutProspect = TypesClient.Contains(p.Type) || facture is not null ? StatutsProspect.Qualifie : StatutsProspect.Nouveau,
            DevenuClientLe = facture?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
        };
        db.Fiches.Add(fiche);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // Création simultanée : l'index unique sur le partenaire a parlé, on relit.
            db.Entry(fiche).State = EntityState.Detached;
            fiche = await db.Fiches.FirstAsync(f => f.PartenaireId == partenaireId, ct);
        }
        return (fiche, null);
    }

    /// <summary>
    /// Rattache la fiche à un partenaire (choisi, ou créé avec le type donné) et enregistre. Voir la description de la classe pour les règles.
    /// </summary>
    public async Task<Resultat> RattacherAsync(FicheCommerciale f, Guid? partenaireId, string? type, bool malgreDoublonsProbables, Guid auteurId, string auteurNom,
        CancellationToken ct = default)
    {
        if (f.PartenaireId is not null) return new(null, null, false, DoublonsPartenaire.Aucun, "Cette fiche est déjà rattachée à un client ou partenaire.");
        Guid cible;
        bool existant;
        var doublons = DoublonsPartenaire.Aucun;
        if (partenaireId is { } choisi)
        {
            var p = (await partenaires.FichesAsync([choisi], ct)).GetValueOrDefault(choisi);
            if (p is null) return new(null, null, false, doublons, "Client ou partenaire introuvable.");
            if (p.EntiteGroupe is not null) return new(null, null, false, doublons, "Une société du groupe ne se rattache pas à une fiche commerciale.");
            (cible, existant) = (choisi, true);
        }
        else
        {
            var creation = await ecriture.CreerAsync(VersPartenaire(f, string.IsNullOrWhiteSpace(type) ? TypeParDefaut : type), malgreDoublonsProbables, auteurNom, ct);
            doublons = creation.Doublons;
            if (creation.Id is { } cree) (cible, existant) = (cree, false);
            // ICE ou CIN déjà connu : pas de création, la fiche se rattache au partenaire trouvé.
            else if (creation.Doublons.Bloquants.Count > 0) (cible, existant) = (creation.Doublons.Bloquants[0].Id, true);
            else return new(null, null, false, creation.Doublons, creation.Refus);
        }

        if (existant) await CompleterPartenaireAsync(cible, f, ct);
        var nom = (await partenaires.NomsAsync([cible], ct)).GetValueOrDefault(cible) ?? f.RaisonSociale;
        var nature = (await partenaires.IdentitesAsync([cible], ct)).GetValueOrDefault(cible)?.Nature;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var autre = await db.Fiches.FirstOrDefaultAsync(x => x.PartenaireId == cible && x.Id != f.Id, ct);
        FicheCommerciale finale;
        if (autre is not null)
        {
            if (await FusionnerAsync(f, autre, ct) is { } refus) return new(null, null, existant, doublons, refus);
            finale = autre;
        }
        else
        {
            f.PartenaireId = cible;
            finale = f;
        }
        var ancienNom = f.RaisonSociale;
        Vider(finale);
        finale.RaisonSociale = nom;
        finale.CleDoublon = Fiches.Cle(nom);
        finale.Nature = nature ?? finale.Nature;
        finale.UpdatedAt = DateTime.UtcNow;
        db.Activites.Add(new ActiviteCommerciale
        {
            Type = TypesActivite.Note, FicheId = finale.Id, AuteurId = auteurId, AuteurNom = auteurNom,
            Contenu = autre is not null ? $"Prospect « {ancienNom} » réuni à la fiche de {nom} (rattachement)."
                : existant ? $"Rattaché au client ou partenaire existant {nom}." : $"Client ou partenaire {nom} créé dans PROGIX et rattaché.",
        });
        await VerifierFacturesAsync([finale], ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(finale.Id, cible, existant, doublons, null);
    }

    /// <summary>
    /// Partenaire existant : ses coordonnées vides se complètent avec celles du prospect (une coordonnée renseignée ne se remplace jamais),
    /// et le contact du prospect s'ajoute s'il n'y figure pas déjà (même nom).
    /// </summary>
    private async Task CompleterPartenaireAsync(Guid partenaireId, FicheCommerciale f, CancellationToken ct)
    {
        // Une coordonnée à la fois : le contrat refuse tout si l'une des deux est déjà renseignée.
        if (!string.IsNullOrWhiteSpace(f.Telephone)) await ecriture.CompleterCoordonneesAsync(partenaireId, f.Telephone, null, ct);
        if (!string.IsNullOrWhiteSpace(f.Email)) await ecriture.CompleterCoordonneesAsync(partenaireId, null, f.Email, ct);
        if (string.IsNullOrWhiteSpace(f.ContactNom) || Fiches.Cle(f.ContactNom) == Fiches.Cle(f.RaisonSociale)) return;
        var coordonnees = (await partenaires.CoordonneesAsync([partenaireId], ct)).GetValueOrDefault(partenaireId);
        var cle = Fiches.Cle(f.ContactNom);
        if (coordonnees is not null && coordonnees.Contacts.Any(c => Fiches.Cle(c.Nom) == cle)) return;
        await ecriture.AjouterContactAsync(partenaireId, new ContactPartenaire(f.ContactNom.Trim(), f.ContactFonction, f.Telephone, f.Email), ct);
    }

    /// <summary>Contact et identité légale du prospect vidés : la fiche partenaire fait foi après le rattachement.</summary>
    public static void Vider(FicheCommerciale f)
    {
        f.ContactNom = f.ContactFonction = f.Telephone = f.Email = null;
        f.Ice = f.Rc = f.IdentifiantFiscal = f.Patente = f.Cin = null;
    }

    /// <summary>
    /// Réunit le prospect <paramref name="source"/> à la fiche déjà tenue pour le partenaire (sans enregistrer les entités suivies, les mises à jour
    /// directes partant dans la transaction en cours) : affaires, chronologie, réclamations, demandes de plafond et ouvertures passent à la fiche
    /// cible ; les conditions et l'historique d'une société absente de la cible y passent, ceux d'une société présente ne complètent qu'un titulaire
    /// manquant ; les champs communs vides de la cible reprennent ceux du prospect ; le prospect est supprimé. Refus si les deux fiches ont une
    /// ouverture de compte chez la même société.
    /// </summary>
    private async Task<string?> FusionnerAsync(FicheCommerciale source, FicheCommerciale cible, CancellationToken ct)
    {
        var ouvertures = await db.Ouvertures.Where(o => o.FicheId == source.Id || o.FicheId == cible.Id).Select(o => new { o.FicheId, o.Entite }).ToListAsync(ct);
        if (ouvertures.Where(o => o.FicheId == source.Id).Any(o => ouvertures.Any(c => c.FicheId == cible.Id && c.Entite == o.Entite)))
            return "Le prospect et la fiche du partenaire ont chacun une ouverture de compte chez la même société : à régler avant le rattachement.";

        await db.Affaires.Where(a => a.FicheId == source.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.FicheId, cible.Id), ct);
        await db.Activites.Where(a => a.FicheId == source.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.FicheId, cible.Id), ct);
        await db.Reclamations.Where(r => r.FicheId == source.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.FicheId, cible.Id), ct);
        await db.DemandesPlafond.Where(d => d.FicheId == source.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.FicheId, cible.Id), ct);
        await db.Ouvertures.Where(o => o.FicheId == source.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.FicheId, cible.Id), ct);

        var conditionsCible = await db.Conditions.Where(c => c.FicheId == cible.Id).ToListAsync(ct);
        var historique = await db.Portefeuille.Where(h => h.FicheId == source.Id).ToListAsync(ct);
        foreach (var c in await db.Conditions.Where(c => c.FicheId == source.Id).ToListAsync(ct))
        {
            var present = conditionsCible.FirstOrDefault(x => x.Entite == c.Entite);
            var lignes = historique.Where(h => h.Entite == c.Entite).ToList();
            if (present is null)
            {
                c.FicheId = cible.Id;
                lignes.ForEach(h => h.FicheId = cible.Id);
                continue;
            }
            if (present.CommercialId is null && c.CommercialId is not null)
            {
                (present.CommercialId, present.CommercialNom) = (c.CommercialId, c.CommercialNom);
                present.RegionId ??= c.RegionId;
                lignes.ForEach(h => h.FicheId = cible.Id);
            }
            else db.Portefeuille.RemoveRange(lignes);
            db.Conditions.Remove(c);
        }

        cible.Segment ??= source.Segment;
        cible.SourceDetail ??= source.SourceDetail;
        cible.Ville ??= source.Ville;
        cible.Zone ??= source.Zone;
        cible.Adresse ??= source.Adresse;
        cible.FormeJuridique ??= source.FormeJuridique;
        cible.Capital ??= source.Capital;
        cible.RepresentantLegal ??= source.RepresentantLegal;
        cible.ObjetSocial ??= source.ObjetSocial;
        cible.Banque ??= source.Banque;
        cible.ImportRef ??= source.ImportRef;
        cible.ProduitsInteret = cible.ProduitsInteret.Union(source.ProduitsInteret).ToList();
        if (cible.Archive && !source.Archive) cible.Archive = false;
        db.Fiches.Remove(source);
        return null;
    }
}
