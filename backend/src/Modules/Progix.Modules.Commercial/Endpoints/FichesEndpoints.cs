using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Fiches commerciales (/api/commercial/fiches) et portefeuille clients (/api/commercial/clients), lot 5 : fiche, conditions par société (D13),
/// qualification, rattachement à un partenaire (spécification 3.3), affectation et historique du titulaire, chronologie, coordonnées.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// Téléphones et courriels masqués côté serveur sans le droit « com_coordonnees » (<see cref="Masquage"/>) : la valeur part à nul, avec
/// « masquee: true » quand elle existe ; une coordonnée vide se complète, une existante ne se lit ni ne se remplace.
/// </summary>
public static class FichesEndpoints
{
    /// <summary>Saisie d'une fiche (création d'un prospect et modification). Commercial, société et confirmation ne servent qu'à la création.</summary>
    public record SaisieFiche(string? RaisonSociale, string? Source, string? SourceDetail, string? Segment, string? Ville, string? Zone, string? Adresse,
        string? ContactNom, string? ContactFonction, string? Telephone, string? Email, string? Ice, string? Rc, string? IdentifiantFiscal, string? Patente, string? Cin,
        string? FormeJuridique, decimal? Capital, string? RepresentantLegal, string? ObjetSocial, string? Banque, List<string>? ProduitsInteret,
        Guid? CommercialId = null, string? Entite = null, bool? MalgreDoublonsProbables = null);

    public record SaisieConditions(string? CodeTarifaire, string? ModePaiement, string? DelaiPaiement, Guid? RegionId, decimal? AssuranceCredit);
    public record SaisieStatut(string? Statut);
    public record SaisieRattachement(Guid? PartenaireId, string? Type, bool? MalgreDoublonsProbables);
    public record SaisieAffectation(string? Entite, Guid? CommercialId, DateOnly? Date);
    public record SaisieActivite(string? Type, string? Contenu, DateTime? Date);
    public record SaisieContact(string? Nom, string? Fonction, string? Telephone, string? Email);
    public record SaisieCoordonnees(string? Telephone, string? Email, SaisieContact? Contact);
    public record SaisieArchive(bool? Archive);

    /// <summary>Types de comptes rendus saisis à la main (« changement de statut » est écrit par l'application).</summary>
    public static readonly string[] TypesSaisis =
        [TypesActivite.Appel, TypesActivite.VisiteChantier, TypesActivite.RendezVous, TypesActivite.Email, TypesActivite.Devis, TypesActivite.Relance, TypesActivite.Note];

    private static readonly Dictionary<string, string> LibellesStatut = new()
    {
        [StatutsProspect.Nouveau] = "Nouveau", [StatutsProspect.AQualifier] = "À qualifier", [StatutsProspect.Qualifie] = "Qualifié", [StatutsProspect.Abandonne] = "Abandonné",
    };

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/commercial/fiches").WithTags("Commercial : fiches").RequireAuthorization()
            .Exige(u => u.Peut(Droits.ComTiers) || u.Peut(Droits.ComProspects), "Vous n'avez pas accès aux fiches commerciales.");

        g.MapGet("/{id:guid}", async (Guid id, CommercialDbContext db, Perimetre perimetre, IPartenairesLookup partenaires, IPartenairesEcriture ecriture,
            IEnumerable<IChiffreAffairesClients> chiffres, ClaimsPrincipal user) =>
        {
            var f = await perimetre.Fiches(user).FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            var rattachement = new Rattachement(db, ecriture, partenaires, chiffres);

            // D3 : un prospect rattaché devient client dès sa première facture ; facturé sans ouverture de compte terminée : alerte, sans blocage.
            var alertes = new List<string>();
            IReadOnlySet<string> facturees = new HashSet<string>();
            if (f.PartenaireId is { } pid && (await rattachement.FacturesAsync([pid])).TryGetValue(pid, out var factures))
            {
                facturees = factures.Entites;
                if (Rattachement.PasserClient(db, f, factures.Premiere.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), $"première facture du {factures.Premiere:dd/MM/yyyy}"))
                    await db.SaveChangesAsync();
            }
            var conditions = (await db.Conditions.AsNoTracking().Where(c => c.FicheId == id).OrderBy(c => c.Entite).ToListAsync()).Where(c => user.VoitEntite(c.Entite)).ToList();
            foreach (var e in facturees.Where(user.VoitEntite).Order())
                if (conditions.FirstOrDefault(c => c.Entite == e)?.CompteOuvertLe is null)
                    alertes.Add($"Facturé chez {RefusEntite.Libelle(e)} sans ouverture de compte terminée.");

            var regions = await db.Regions.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Nom);
            var historique = (await db.Portefeuille.AsNoTracking().Where(h => h.FicheId == id).OrderBy(h => h.Entite).ThenByDescending(h => h.Du).ToListAsync())
                .Where(h => user.VoitEntite(h.Entite));
            var affaires = await perimetre.Affaires(user).AsNoTracking().Where(a => a.FicheId == id).OrderByDescending(a => a.CreatedAt)
                .Select(a => new { id = a.Id, code = a.Code, entite = a.Entite, projet = a.Projet, client = f.RaisonSociale, commercialNom = a.CommercialNom, statut = a.Statut, caEstime = a.CaEstime })
                .ToListAsync();
            var chronologie = await db.Activites.AsNoTracking().Where(a => a.FicheId == id).OrderByDescending(a => a.Date).Take(300)
                .Select(a => new { id = a.Id, type = a.Type, date = a.Date, contenu = a.Contenu, auteurNom = a.AuteurNom, affaireId = a.AffaireId }).ToListAsync();

            object identite;
            object coordonnees;
            if (f.PartenaireId is { } partenaireId)
            {
                var legal = await partenaires.LegalAsync(partenaireId);
                var ident = (await partenaires.IdentitesAsync([partenaireId])).GetValueOrDefault(partenaireId);
                var type = (await partenaires.FichesAsync([partenaireId])).GetValueOrDefault(partenaireId)?.Type;
                var coord = (await partenaires.CoordonneesAsync([partenaireId])).GetValueOrDefault(partenaireId);
                identite = new
                {
                    source = "partenaire", type, typeLabel = LibellesTypesPartenaire.Libelle(type), nature = ident?.Nature ?? f.Nature, adresse = ident?.Adresse, ville = ident?.Ville, ice = ident?.Ice, rc = ident?.Rc,
                    cin = ident?.Cin, identifiantFiscal = legal?.IdentifiantFiscal, identifiants = legal?.Identifiants, manques = legal?.Manques ?? [],
                };
                coordonnees = new
                {
                    telephone = Coord(user, coord?.Telephone), email = Coord(user, coord?.Email),
                    contacts = (coord?.Contacts ?? []).Select(c => new { nom = c.Nom, fonction = c.Fonction, telephone = Coord(user, c.Telephone), email = Coord(user, c.Email) }),
                };
            }
            else
            {
                identite = new { source = "prospect", type = (string?)null, typeLabel = (string?)null, nature = f.Nature, adresse = f.Adresse, ville = f.Ville, ice = f.Ice, rc = f.Rc, identifiantFiscal = f.IdentifiantFiscal, patente = f.Patente, cin = f.Cin };
                coordonnees = new
                {
                    telephone = Coord(user, f.Telephone), email = Coord(user, f.Email),
                    contacts = string.IsNullOrWhiteSpace(f.ContactNom) ? [] : new[] { new { nom = f.ContactNom, fonction = f.ContactFonction, telephone = Coord(user, f.Telephone), email = Coord(user, f.Email) } },
                };
            }

            var ecrire = PeutEcrire(user, f);
            return Results.Ok(new
            {
                fiche = new
                {
                    id = f.Id, partenaireId = f.PartenaireId, raisonSociale = f.RaisonSociale, statut = f.Statut, statutProspect = f.StatutProspect, source = f.Source,
                    sourceDetail = f.SourceDetail, segment = f.Segment, ville = f.Ville, zone = f.Zone, adresse = f.Adresse, nature = f.Nature, produitsInteret = f.ProduitsInteret,
                    formeJuridique = f.FormeJuridique, capital = f.Capital, representantLegal = f.RepresentantLegal, objetSocial = f.ObjetSocial, banque = f.Banque,
                    importRef = f.ImportRef, devenuClientLe = f.DevenuClientLe, archive = f.Archive, creeLe = f.CreatedAt,
                },
                identite,
                coordonnees,
                coordonneesMasquees = !Perimetre.VoitCoordonnees(user),
                conditions = conditions.Select(c => new
                {
                    entite = c.Entite, commercialId = c.CommercialId, commercialNom = c.CommercialNom, regionId = c.RegionId,
                    regionNom = c.RegionId is { } r ? regions.GetValueOrDefault(r) : null, codeClient = c.CodeClient, codeTarifaire = c.CodeTarifaire,
                    modePaiement = c.ModePaiement, delaiPaiement = c.DelaiPaiement, plafondCredit = c.PlafondCredit, plafondModalite = c.PlafondModalite,
                    assuranceCredit = c.AssuranceCredit, compteOuvertLe = c.CompteOuvertLe,
                }),
                historique = historique.Select(h => new { entite = h.Entite, commercialId = h.CommercialId, commercialNom = h.CommercialNom, du = h.Du, au = h.Au }),
                affaires,
                chronologie,
                alertes,
                droits = new
                {
                    peutModifier = ecrire,
                    peutQualifier = ecrire && f.Statut == StatutsTiers.Prospect,
                    peutRattacher = ecrire && f.PartenaireId is null,
                    peutAffecter = user.Peut(Droits.ComPortefeuille),
                    peutArchiver = f.Statut == StatutsTiers.Prospect && user.Peut(Droits.ComProspects, Droits.Suppression),
                    peutConditions = user.Peut(Droits.ComTiers, Droits.Modification),
                    voitCoordonnees = Perimetre.VoitCoordonnees(user),
                },
            });
        });

        // Modification de la fiche commune. Après le rattachement, nom, identité légale et coordonnées suivent la fiche partenaire.
        g.MapPut("/{id:guid}", async (Guid id, SaisieFiche s, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var f = await perimetre.Fiches(user).FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            if (!PeutEcrire(user, f)) return RefusEntite.Refuser("Vous ne pouvez pas modifier cette fiche.");
            var rattachee = f.PartenaireId is not null;
            var saisie = rattachee ? s with { RaisonSociale = f.RaisonSociale } : s;
            var erreurs = await ValiderAsync(db, saisie, f.Source, Masquage.EstMasquee(user, f.Telephone), Masquage.EstMasquee(user, f.Email));
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            var nom = Net(saisie.RaisonSociale)!;
            if (!rattachee && Fiches.Cle(nom) != f.CleDoublon && await db.Fiches.AnyAsync(x => x.Id != id && x.CleDoublon == Fiches.Cle(nom)))
                return Conflit($"Un prospect ou client nommé « {nom} » existe déjà.");
            Appliquer(f, saisie, user, rattachee);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Conditions par société (D13). Plafond et code client viennent des circuits (lot 7) ; région et assurance crédit : direction commerciale.
        g.MapPut("/{id:guid}/conditions/{entite}", async (Guid id, string entite, SaisieConditions s, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            if (!user.Peut(Droits.ComTiers, Droits.Modification)) return RefusEntite.Refuser("Vous ne pouvez pas modifier les conditions d'un client.");
            var f = await perimetre.Fiches(user).FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            if (!Entites.Labels.ContainsKey(entite)) return Conflit("Société inconnue.");
            if (user.RefusPiece(entite) is { } refus) return refus;
            var c = await db.Conditions.FirstOrDefaultAsync(x => x.FicheId == id && x.Entite == entite);
            if (Perimetre.LimiteAuPortefeuille(user) && c?.CommercialId != user.UserId())
                return RefusEntite.Refuser($"Vous n'êtes pas le commercial titulaire de ce client chez {RefusEntite.Libelle(entite)}.");
            var direction = user.Peut(Droits.ComPortefeuille);
            if (!direction && (s.RegionId != c?.RegionId || s.AssuranceCredit != c?.AssuranceCredit))
                return RefusEntite.Refuser("La région et l'assurance crédit se règlent par la direction commerciale.");
            var erreurs = new Dictionary<string, string[]>();
            if (Trop(s.CodeTarifaire, 40)) erreurs["codeTarifaire"] = ["Le code tarifaire compte 40 caractères au plus."];
            if (Trop(s.ModePaiement, 60)) erreurs["modePaiement"] = ["Le mode de paiement compte 60 caractères au plus."];
            if (Trop(s.DelaiPaiement, 60)) erreurs["delaiPaiement"] = ["Le délai de paiement compte 60 caractères au plus."];
            if (s.AssuranceCredit is < 0) erreurs["assuranceCredit"] = ["L'assurance crédit ne peut pas être négative."];
            if (s.RegionId is { } rid && !await db.Regions.AnyAsync(r => r.Id == rid)) erreurs["regionId"] = ["Région inconnue."];
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            if (c is null) { c = new ConditionsSociete { FicheId = id, Entite = entite }; db.Conditions.Add(c); }
            c.CodeTarifaire = Net(s.CodeTarifaire);
            c.ModePaiement = Net(s.ModePaiement);
            c.DelaiPaiement = Net(s.DelaiPaiement);
            if (direction) { c.RegionId = s.RegionId; c.AssuranceCredit = s.AssuranceCredit; }
            c.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Qualification : une note dans la chronologie (BUSINESS_RULES 15).
        g.MapPost("/{id:guid}/statut-prospect", async (Guid id, SaisieStatut s, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var f = await perimetre.Fiches(user).FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            if (!PeutEcrire(user, f)) return RefusEntite.Refuser("Vous ne pouvez pas qualifier ce prospect.");
            if (f.Statut != StatutsTiers.Prospect) return Conflit("Cette fiche est déjà cliente : sa qualification de prospect ne change plus.");
            if (s.Statut is null || !StatutsProspect.Tous.Contains(s.Statut)) return Conflit("Statut de prospect inconnu.");
            if (s.Statut == f.StatutProspect) return Results.NoContent();
            Tracer(db, f.Id, user, $"Prospect : {LibellesStatut[f.StatutProspect]} → {LibellesStatut[s.Statut]}.");
            f.StatutProspect = s.Statut;
            f.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Rattachement explicite à un partenaire (spécification 3.3) ; les autres déclencheurs (projet ou devis de vente depuis une affaire,
        // ouverture de compte) passent par le même service.
        g.MapPost("/{id:guid}/rattacher", async (Guid id, SaisieRattachement s, CommercialDbContext db, Perimetre perimetre, IPartenairesEcriture ecriture,
            IPartenairesLookup partenaires, IEnumerable<IChiffreAffairesClients> chiffres, ClaimsPrincipal user) =>
        {
            var f = await perimetre.Fiches(user).FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            if (!PeutEcrire(user, f)) return RefusEntite.Refuser("Vous ne pouvez pas rattacher cette fiche.");
            var r = await new Rattachement(db, ecriture, partenaires, chiffres).RattacherAsync(f, s.PartenaireId, s.Type, s.MalgreDoublonsProbables == true, user.UserId(), user.UserName());
            if (r.FicheId is null)
                return Results.Conflict(new
                {
                    message = r.Refus ?? "Rattachement refusé.",
                    confirmable = r.Doublons.Bloquants.Count == 0 && r.Doublons.Probables.Count > 0,
                    partenaires = Doublons(r.Doublons, user),
                });
            return Results.Ok(new { ficheId = r.FicheId, partenaireId = r.PartenaireId, existant = r.Existant, reunie = r.FicheId != id });
        });

        // Affectation du commercial titulaire chez une société, historisée (D2, D13).
        g.MapPost("/{id:guid}/affecter", async (Guid id, SaisieAffectation s, CommercialDbContext db, IUtilisateursLookup utilisateurs, ClaimsPrincipal user) =>
        {
            var f = await db.Fiches.FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            var entite = s.Entite ?? Perimetre.SocieteParDefaut(user);
            if (!Entites.Labels.ContainsKey(entite)) return Conflit("Société inconnue.");
            if (user.RefusPiece(entite) is { } refus) return refus;
            var date = s.Date ?? DateOnly.FromDateTime(DateTime.UtcNow);
            if (date > DateOnly.FromDateTime(DateTime.UtcNow)) return Conflit("La date d'affectation ne peut pas être dans le futur.");
            string? nom = null;
            if (s.CommercialId is { } cid)
            {
                var (commercial, erreur) = await CommercialAsync(utilisateurs, cid, entite);
                if (commercial is null) return Conflit(erreur!);
                nom = commercial.Nom;
            }
            var avant = await db.Conditions.Where(c => c.FicheId == id && c.Entite == entite).Select(c => c.CommercialNom).FirstOrDefaultAsync();
            if (await Portefeuille.AffecterAsync(db, id, entite, s.CommercialId, nom, date))
                Tracer(db, id, user, $"Portefeuille {RefusEntite.Libelle(entite)} : {nom ?? "non affecté"}{(avant is null ? "" : $" (avant : {avant})")}.");
            f.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).Exige(Droits.ComPortefeuille);

        g.MapGet("/{id:guid}/activites", async (Guid id, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            if (!await perimetre.Fiches(user).AnyAsync(x => x.Id == id)) return Results.NotFound();
            return Results.Ok(await db.Activites.AsNoTracking().Where(a => a.FicheId == id).OrderByDescending(a => a.Date)
                .Select(a => new { id = a.Id, type = a.Type, date = a.Date, contenu = a.Contenu, auteurNom = a.AuteurNom, affaireId = a.AffaireId }).ToListAsync());
        });

        // Compte rendu dans la chronologie de la fiche.
        g.MapPost("/{id:guid}/activites", async (Guid id, SaisieActivite s, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var f = await perimetre.Fiches(user).FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            if (!PeutEcrire(user, f)) return RefusEntite.Refuser("Vous ne pouvez pas écrire dans la chronologie de cette fiche.");
            var erreurs = new Dictionary<string, string[]>();
            var type = s.Type ?? TypesActivite.Note;
            if (!TypesSaisis.Contains(type)) erreurs["type"] = ["Type de compte rendu inconnu."];
            var contenu = (s.Contenu ?? "").Trim();
            if (contenu.Length < 2) erreurs["contenu"] = ["Écrivez le compte rendu."];
            else if (contenu.Length > 4000) erreurs["contenu"] = ["Le compte rendu compte 4000 caractères au plus."];
            var date = s.Date?.ToUniversalTime() ?? DateTime.UtcNow;
            if (date > DateTime.UtcNow.AddMinutes(5)) erreurs["date"] = ["La date ne peut pas être dans le futur."];
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            var a = new ActiviteCommerciale { Type = type, Date = date, Contenu = contenu, FicheId = id, AuteurId = user.UserId(), AuteurNom = user.UserName() };
            db.Activites.Add(a);
            f.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { id = a.Id });
        });

        // Compléter une coordonnée vide (téléphone, courriel, contact) : ouvert à qui ne voit pas les coordonnées ; une existante ne se remplace pas.
        g.MapPost("/{id:guid}/coordonnees", async (Guid id, SaisieCoordonnees s, CommercialDbContext db, Perimetre perimetre, IPartenairesEcriture ecriture, ClaimsPrincipal user) =>
        {
            var f = await perimetre.Fiches(user).FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            if (!PeutEcrire(user, f)) return RefusEntite.Refuser("Vous ne pouvez pas modifier cette fiche.");
            var tel = Net(s.Telephone);
            var mail = Net(s.Email);
            var contact = s.Contact is { } sc && Net(sc.Nom) is { } cn ? new ContactPartenaire(cn, Net(sc.Fonction), Net(sc.Telephone), Net(sc.Email)) : null;
            if (tel is null && mail is null && contact is null) return Conflit("Aucune coordonnée à compléter.");
            if (tel is { Length: > 30 } || contact?.Telephone is { Length: > 30 }) return Conflit("Le téléphone compte 30 caractères au plus.");
            if ((mail is not null && (mail.Length > 200 || !mail.Contains('@'))) || (contact?.Email is { } ce && !ce.Contains('@'))) return Conflit("Adresse e-mail invalide.");

            if (f.PartenaireId is { } pid)
            {
                if ((tel is not null || mail is not null) && await ecriture.CompleterCoordonneesAsync(pid, tel, mail) is { } refus) return Conflit(refus);
                if (contact is not null && await ecriture.AjouterContactAsync(pid, contact) is { } refusContact) return Conflit(refusContact);
                Tracer(db, id, user, "Coordonnées complétées sur la fiche partenaire.");
            }
            else
            {
                // Prospect : tout ou rien, sans comparer à la valeur existante (le refus ne doit rien révéler).
                var dejas = new List<string>();
                if (tel is not null && Net(f.Telephone) is not null) dejas.Add("le téléphone");
                if (mail is not null && Net(f.Email) is not null) dejas.Add("le courriel");
                if (contact is not null && Net(f.ContactNom) is not null) dejas.Add("le contact");
                if (dejas.Count > 0) return Conflit($"Déjà renseigné : {string.Join(", ", dejas)}. Une coordonnée existante ne se remplace pas.");
                if (contact is not null)
                {
                    if (contact.Nom.Length > 150 || contact.Fonction is { Length: > 100 }) return Conflit("Le nom du contact compte 150 caractères au plus et sa fonction 100.");
                    f.ContactNom = contact.Nom;
                    f.ContactFonction = contact.Fonction;
                    tel ??= Net(f.Telephone) is null ? contact.Telephone : null;
                    mail ??= Net(f.Email) is null ? contact.Email : null;
                }
                if (tel is not null) f.Telephone = tel;
                if (mail is not null) f.Email = mail;
                Tracer(db, id, user, "Coordonnées complétées.");
            }
            f.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Archiver ou restaurer un prospect (abandon définitif), réservé au niveau « suppression ».
        g.MapPost("/{id:guid}/archive", async (Guid id, SaisieArchive s, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var f = await perimetre.Fiches(user).FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            if (f.Statut != StatutsTiers.Prospect) return Conflit("Seul un prospect s'archive.");
            var archive = s.Archive ?? true;
            if (f.Archive == archive) return Results.NoContent();
            f.Archive = archive;
            f.UpdatedAt = DateTime.UtcNow;
            Tracer(db, id, user, archive ? "Prospect archivé." : "Prospect restauré.");
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).Exige(Droits.ComProspects, Droits.Suppression);

        // Fiche d'un partenaire existant, proposé au lieu d'un nouveau prospect (ou ouvert depuis le portefeuille). Un technico-commercial la prend
        // dans son portefeuille si personne ne la tient chez sa société ; tenue par un autre, elle lui reste fermée.
        g.MapPost("/partenaire/{partenaireId:guid}", async (Guid partenaireId, CommercialDbContext db, Perimetre perimetre, IPartenairesEcriture ecriture,
            IPartenairesLookup partenaires, IEnumerable<IChiffreAffairesClients> chiffres, IUtilisateursLookup utilisateurs, ClaimsPrincipal user) =>
        {
            if (!user.Peut(Droits.ComProspects, Droits.Modification) && !user.Peut(Droits.ComTiers, Droits.Modification) && Perimetre.LimiteAuPortefeuille(user))
                return RefusEntite.Refuser("Vous ne pouvez pas ouvrir la fiche de ce client.");
            var (f, refusFiche) = await new Rattachement(db, ecriture, partenaires, chiffres).FichePourPartenaireAsync(partenaireId);
            if (f is null) return Conflit(refusFiche!);
            if (Perimetre.LimiteAuPortefeuille(user) && !await perimetre.Fiches(user).AnyAsync(x => x.Id == f.Id))
            {
                var entite = Perimetre.SocieteParDefaut(user);
                var titulaire = await db.Conditions.Where(c => c.FicheId == f.Id && c.Entite == entite && c.CommercialId != null).Select(c => c.CommercialNom).FirstOrDefaultAsync();
                if (titulaire is not null)
                    return RefusEntite.Refuser($"{f.RaisonSociale} est suivi par {titulaire} chez {RefusEntite.Libelle(entite)} : demandez à la direction commerciale de vous l'affecter.");
                var (moi, erreur) = await CommercialAsync(utilisateurs, user.UserId(), entite);
                if (moi is null) return Conflit(erreur!);
                await Portefeuille.AffecterAsync(db, f.Id, entite, moi.Id, moi.Nom, DateOnly.FromDateTime(DateTime.UtcNow));
                Tracer(db, f.Id, user, $"Portefeuille {RefusEntite.Libelle(entite)} : {moi.Nom}.");
                await db.SaveChangesAsync();
            }
            return Results.Ok(new { id = f.Id, statut = f.Statut });
        });

        // ---------- Portefeuille clients (/api/commercial/clients)

        app.MapGet("/api/commercial/clients", async (string? q, Guid? commercialId, int? page, int? taille, CommercialDbContext db, Perimetre perimetre,
            IPartenairesLookup partenaires, ClaimsPrincipal user) =>
        {
            var p = Math.Max(1, page ?? 1);
            var t = Math.Clamp(taille ?? 50, 1, 100);
            // Technico-commercial ou filtre par commercial : les fiches clientes du portefeuille.
            if (Perimetre.LimiteAuPortefeuille(user) || commercialId is not null)
            {
                var fiches = perimetre.Fiches(user).AsNoTracking().Where(f => f.Statut == StatutsTiers.Client && f.PartenaireId != null);
                if (commercialId is { } cid) fiches = fiches.Where(f => db.Conditions.Any(c => c.FicheId == f.Id && c.CommercialId == cid));
                if (!string.IsNullOrWhiteSpace(q))
                {
                    var like = $"%{q.Trim()}%";
                    fiches = fiches.Where(f => EF.Functions.ILike(f.RaisonSociale, like) || EF.Functions.ILike(f.Ville ?? "", like));
                }
                var total = await fiches.CountAsync();
                var lignes = await fiches.OrderBy(f => f.RaisonSociale).Skip((p - 1) * t).Take(t).ToListAsync();
                var titulaires = await Titulaires(db, user, lignes.Select(f => f.Id));
                var types = await partenaires.FichesAsync(lignes.Select(f => f.PartenaireId!.Value));
                return Results.Ok(new
                {
                    total,
                    items = lignes.Select(f => new
                    {
                        partenaireId = f.PartenaireId, ficheId = (Guid?)f.Id, nom = f.RaisonSociale, type = types.GetValueOrDefault(f.PartenaireId!.Value)?.Type, typeLabel = LibellesTypesPartenaire.Libelle(types.GetValueOrDefault(f.PartenaireId!.Value)?.Type), ville = f.Ville,
                        statut = f.Statut, titulaires = titulaires.GetValueOrDefault(f.Id) ?? [],
                    }),
                });
            }
            // Direction : tous les clients de PROGIX (BUSINESS_RULES 14, cessions exclues), avec leur fiche quand elle existe.
            var page1 = await partenaires.ClientsAsync(q, p, t);
            var ids = page1.Items.Select(c => c.Id).ToList();
            var parPartenaire = await db.Fiches.AsNoTracking().Where(f => f.PartenaireId != null && ids.Contains(f.PartenaireId.Value)).ToDictionaryAsync(f => f.PartenaireId!.Value);
            var tit = await Titulaires(db, user, parPartenaire.Values.Select(f => f.Id));
            return Results.Ok(new
            {
                total = page1.Total,
                items = page1.Items.Select(c =>
                {
                    var f = parPartenaire.GetValueOrDefault(c.Id);
                    return new
                    {
                        partenaireId = (Guid?)c.Id, ficheId = f?.Id, nom = c.Nom, type = (string?)c.Type, typeLabel = LibellesTypesPartenaire.Libelle(c.Type), ville = c.Ville, statut = f?.Statut ?? StatutsTiers.Client,
                        titulaires = f is null ? [] : tit.GetValueOrDefault(f.Id) ?? [],
                    };
                }),
            });
        }).WithTags("Commercial : fiches").RequireAuthorization().Exige(Droits.ComTiers);
    }

    // ---------- Aides communes aux points d'accès du lot 5

    /// <summary>Coordonnée telle que l'écran la reçoit : valeur nulle et « masquee » quand elle existe sans être lisible.</summary>
    internal static object Coord(ClaimsPrincipal u, string? valeur) => new { valeur = Masquage.Coordonnee(u, valeur), masquee = Masquage.EstMasquee(u, valeur) };

    /// <summary>Écrire sur une fiche : un prospect avec le droit prospects ou fiches en modification, un client avec le droit fiches.</summary>
    internal static bool PeutEcrire(ClaimsPrincipal u, FicheCommerciale f) =>
        u.Peut(Droits.ComTiers, Droits.Modification) || (f.Statut == StatutsTiers.Prospect && u.Peut(Droits.ComProspects, Droits.Modification));

    internal static IResult Conflit(string message) => Results.Conflict(new { message });

    internal static string? Net(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static bool Trop(string? s, int max) => (Net(s)?.Length ?? 0) > max;

    internal static void Tracer(CommercialDbContext db, Guid ficheId, ClaimsPrincipal user, string contenu) =>
        db.Activites.Add(new ActiviteCommerciale { Type = TypesActivite.Note, Contenu = contenu, FicheId = ficheId, AuteurId = user.UserId(), AuteurNom = user.UserName() });

    /// <summary>Libellé d'un partenaire trouvé par son seul téléphone, pour qui ne voit pas les coordonnées.</summary>
    internal const string PartenaireAuTelephone = "Un client ou partenaire de PROGIX (même téléphone)";

    /// <summary>
    /// Doublons à montrer. Un partenaire trouvé par son seul téléphone n'est pas nommé à qui ne voit pas les coordonnées (technico-commercial) :
    /// sinon taper un numéro dirait qui le porte, alors que ce numéro lui est masqué. Il reste signalé, sans identifiant ni nom.
    /// </summary>
    internal static object Doublons(DoublonsPartenaire d, ClaimsPrincipal user) => new
    {
        bloquants = d.Bloquants.Select(x => new { id = (Guid?)x.Id, nom = x.Nom, type = (string?)x.Type, typeLabel = (string?)LibellesTypesPartenaire.Libelle(x.Type), ville = x.Ville, motif = x.Motif }),
        probables = d.Probables.Select(x => x.Motif == "telephone" && !Perimetre.VoitCoordonnees(user)
            ? new { id = (Guid?)null, nom = PartenaireAuTelephone, type = (string?)null, typeLabel = (string?)null, ville = (string?)null, motif = x.Motif }
            : new { id = (Guid?)x.Id, nom = x.Nom, type = (string?)x.Type, typeLabel = (string?)LibellesTypesPartenaire.Libelle(x.Type), ville = x.Ville, motif = x.Motif }),
    };

    /// <summary>Nom d'un partenaire trouvé par son téléphone, ou une mention neutre pour qui ne voit pas les coordonnées.</summary>
    internal static string NomAuTelephone(DoublonPartenaire d, ClaimsPrincipal user) => Perimetre.VoitCoordonnees(user) ? d.Nom : PartenaireAuTelephone;

    /// <summary>Titulaires par fiche (sociétés visibles par la personne).</summary>
    internal static async Task<Dictionary<Guid, List<Titulaire>>> Titulaires(CommercialDbContext db, ClaimsPrincipal user, IEnumerable<Guid> ficheIds)
    {
        var ids = ficheIds.ToList();
        var lignes = await db.Conditions.AsNoTracking().Where(c => ids.Contains(c.FicheId) && c.CommercialId != null).OrderBy(c => c.Entite)
            .Select(c => new { c.FicheId, c.Entite, c.CommercialId, c.CommercialNom }).ToListAsync();
        return lignes.Where(c => user.VoitEntite(c.Entite)).GroupBy(c => c.FicheId)
            .ToDictionary(x => x.Key, x => x.Select(c => new Titulaire(c.Entite, c.CommercialId!.Value, c.CommercialNom ?? "")).ToList());
    }

    internal record Titulaire(string Entite, Guid CommercialId, string CommercialNom);

    /// <summary>
    /// Commercial titulaire possible : une personne active de qualité commercial, qui n'est pas limitée à l'autre société (elle ne verrait pas la fiche).
    /// </summary>
    internal static async Task<(UtilisateurFiche? Commercial, string? Erreur)> CommercialAsync(IUtilisateursLookup utilisateurs, Guid id, string entite)
    {
        var c = (await utilisateurs.ParQualiteAsync(Droits.QualiteCommercial)).FirstOrDefault(u => u.Id == id);
        if (c is null) return (null, "Le commercial doit être une personne active proposée comme commercial.");
        var imposee = (await utilisateurs.EntitesImposeesAsync([id])).GetValueOrDefault(id);
        if (imposee is not null && imposee != entite) return (null, $"{c.Nom} est limité à {RefusEntite.Libelle(imposee)} : il ne peut pas tenir ce client chez {RefusEntite.Libelle(entite)}.");
        return (c, null);
    }

    /// <summary>
    /// Contrôle de la saisie d'une fiche. Longueurs alignées sur la fiche partenaire (pour que le rattachement ne soit pas refusé ensuite) ;
    /// ICE de 15 chiffres ; une personne physique (CIN sans ICE ni RC) s'écrit « prénom nom ». Les valeurs masquées ne sont pas contrôlées.
    /// </summary>
    internal static async Task<Dictionary<string, string[]>> ValiderAsync(CommercialDbContext db, SaisieFiche s, string? sourceActuelle = null,
        bool telephoneMasque = false, bool emailMasque = false)
    {
        var e = new Dictionary<string, string[]>();
        var nom = Net(s.RaisonSociale);
        if (nom is null || nom.Length < 2) e["raisonSociale"] = ["La raison sociale est obligatoire."];
        else if (nom.Length > 200) e["raisonSociale"] = ["La raison sociale compte 200 caractères au plus."];
        else if (Rattachement.NatureDe(s.Ice, s.Rc, s.Cin) == Rattachement.Physique && nom.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 2)
            e["raisonSociale"] = ["Personne physique (CIN) : indiquez le prénom puis le nom."];
        var listes = await db.Listes.AsNoTracking().Where(l => l.Type == TypesListe.Source || l.Type == TypesListe.Segment || l.Type == TypesListe.Produit)
            .Select(l => new { l.Type, l.Code, l.Actif }).ToListAsync();
        bool Connu(string type, string code, string? actuel = null) => listes.Any(l => l.Type == type && l.Code == code && (l.Actif || code == actuel));
        if (Net(s.Source) is not { } source || !Connu(TypesListe.Source, source, sourceActuelle)) e["source"] = ["Choisissez la source du prospect."];
        if (Net(s.Segment) is { } segment && !listes.Any(l => l.Type == TypesListe.Segment && l.Code == segment)) e["segment"] = ["Segment inconnu."];
        if ((s.ProduitsInteret ?? []).Any(p => !listes.Any(l => l.Type == TypesListe.Produit && l.Code == p))) e["produitsInteret"] = ["Produit d'intérêt inconnu."];
        if (!emailMasque && Net(s.Email) is { } mail && (mail.Length > 200 || !mail.Contains('@'))) e["email"] = ["Adresse e-mail invalide."];
        if (!telephoneMasque && Trop(s.Telephone, 30)) e["telephone"] = ["Le téléphone compte 30 caractères au plus."];
        if (Net(s.Ice)?.Replace(" ", "") is { } ice && (ice.Length != 15 || !ice.All(char.IsAsciiDigit))) e["ice"] = ["L'ICE compte 15 chiffres."];
        foreach (var (champ, valeur, max, libelle) in new[]
        {
            ("rc", s.Rc, 40, "Le RC"), ("identifiantFiscal", s.IdentifiantFiscal, 30, "L'identifiant fiscal"), ("patente", s.Patente, 30, "La patente"), ("cin", s.Cin, 20, "La CIN"),
            ("sourceDetail", s.SourceDetail, 200, "La précision de la source"), ("ville", s.Ville, 100, "La ville"), ("zone", s.Zone, 100, "La zone"), ("adresse", s.Adresse, 300, "L'adresse"),
            ("contactNom", s.ContactNom, 150, "Le nom du contact"), ("contactFonction", s.ContactFonction, 100, "La fonction du contact"),
            ("formeJuridique", s.FormeJuridique, 60, "La forme juridique"), ("representantLegal", s.RepresentantLegal, 150, "Le représentant légal"),
            ("objetSocial", s.ObjetSocial, 500, "L'objet social"), ("banque", s.Banque, 100, "La banque"),
        })
            if (Trop(valeur, max)) e[champ] = [$"{libelle} compte {max} caractères au plus."];
        if (s.Capital is < 0) e["capital"] = ["Le capital ne peut pas être négatif."];
        return e;
    }

    /// <summary>
    /// Écrit la saisie sur la fiche. Rattachée : seuls les champs communs (source, segment, ville, produits, identité complémentaire) changent.
    /// Téléphone et courriel : la nouvelle valeur seulement pour qui les voit, ou si l'ancienne était vide (<see cref="Masquage.AEnregistrer"/>).
    /// </summary>
    internal static void Appliquer(FicheCommerciale f, SaisieFiche s, ClaimsPrincipal user, bool rattachee)
    {
        f.Source = Net(s.Source)!;
        f.SourceDetail = Net(s.SourceDetail);
        f.Segment = Net(s.Segment);
        f.Ville = Net(s.Ville);
        f.Zone = Net(s.Zone);
        f.Adresse = Net(s.Adresse);
        f.ProduitsInteret = (s.ProduitsInteret ?? []).Distinct().ToList();
        f.FormeJuridique = Net(s.FormeJuridique);
        f.Capital = s.Capital;
        f.RepresentantLegal = Net(s.RepresentantLegal);
        f.ObjetSocial = Net(s.ObjetSocial);
        f.Banque = Net(s.Banque);
        if (!rattachee)
        {
            f.RaisonSociale = Net(s.RaisonSociale)!;
            f.CleDoublon = Fiches.Cle(f.RaisonSociale);
            f.ContactNom = Net(s.ContactNom);
            f.ContactFonction = Net(s.ContactFonction);
            f.Telephone = Net(Masquage.AEnregistrer(user, f.Telephone, Net(s.Telephone)));
            f.Email = Net(Masquage.AEnregistrer(user, f.Email, Net(s.Email)));
            f.Ice = Net(s.Ice)?.Replace(" ", "");
            f.Rc = Net(s.Rc);
            f.IdentifiantFiscal = Net(s.IdentifiantFiscal);
            f.Patente = Net(s.Patente);
            f.Cin = Net(s.Cin)?.Replace(" ", "").ToUpperInvariant();
            f.Nature = Rattachement.NatureDe(f.Ice, f.Rc, f.Cin);
        }
        f.UpdatedAt = DateTime.UtcNow;
    }
}
