using System.Security.Claims;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;
using static Progix.Modules.Commercial.Endpoints.FichesEndpoints;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Prospects (/api/commercial/prospects), lot 5 : liste, création sans doublon, import (aperçu puis confirmation, trame) et export Excel.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// Doublon refusé sur le nom normalisé parmi les fiches, et parmi les partenaires par le contrôle des doublons de la fiche partenaire
/// (<see cref="IPartenairesEcriture.DoublonsAsync"/>) : ICE, CIN ou même nom, le partenaire existant est proposé au lieu d'une création ;
/// même téléphone seulement, une confirmation suffit. Téléphones et courriels masqués sans le droit « com_coordonnees », jusque dans l'aperçu
/// d'un import.
/// </summary>
public static class ProspectsEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/commercial/prospects").WithTags("Commercial : prospects").RequireAuthorization();

        // Listes du formulaire, commerciaux proposés (pour qui affecte) et droits de l'écran.
        g.MapGet("/options", async (CommercialDbContext db, IUtilisateursLookup utilisateurs, ClaimsPrincipal user) =>
        {
            var listes = await db.Listes.AsNoTracking().Where(l => l.Actif && (l.Type == TypesListe.Source || l.Type == TypesListe.Segment || l.Type == TypesListe.Produit))
                .OrderBy(l => l.Ordre).Select(l => new { l.Type, code = l.Code, libelle = l.Libelle }).ToListAsync();
            var commerciaux = user.Peut(Droits.ComPortefeuille) ? await utilisateurs.ParQualiteAsync(Droits.QualiteCommercial) : [];
            var imposees = await utilisateurs.EntitesImposeesAsync(commerciaux.Select(c => c.Id));
            return Results.Ok(new
            {
                entiteParDefaut = Perimetre.SocieteParDefaut(user),
                sources = listes.Where(l => l.Type == TypesListe.Source).Select(l => new { l.code, l.libelle }),
                segments = listes.Where(l => l.Type == TypesListe.Segment).Select(l => new { l.code, l.libelle }),
                produits = listes.Where(l => l.Type == TypesListe.Produit).Select(l => new { l.code, l.libelle }),
                commerciaux = commerciaux.Select(c => new { id = c.Id, nom = c.Nom, entite = imposees.GetValueOrDefault(c.Id) }),
                droits = Droits_(user),
            });
        }).Exige(Droits.ComProspects);

        g.MapGet("/", async (string? q, string? source, string? statut, Guid? commercialId, bool? nonAffectes, bool? archives, int? page, int? taille, [AsParameters] FiltresProspects filtres,
            CommercialDbContext db, Perimetre perimetre, IPartenairesEcriture ecriture, IPartenairesLookup partenaires, IEnumerable<IChiffreAffairesClients> chiffres,
            ClaimsPrincipal user) =>
        {
            // D3 : un prospect rattaché qui a déjà une facture passe client avant d'être listé.
            var rattaches = await perimetre.Fiches(user).Where(f => f.Statut == StatutsTiers.Prospect && f.PartenaireId != null).ToListAsync();
            if (await new Rattachement(db, ecriture, partenaires, chiffres).VerifierFacturesAsync(rattaches) > 0) await db.SaveChangesAsync();

            var maintenant = DateTime.UtcNow;
            var debutMois = new DateTime(maintenant.Year, maintenant.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var debutAnnee = new DateTime(maintenant.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var visibles = perimetre.Fiches(user).AsNoTracking();
            var prospects = visibles.Where(f => f.Statut == StatutsTiers.Prospect && f.Archive == (archives == true));
            var actifs = prospects.Where(f => f.StatutProspect != StatutsProspect.Abandonne);

            var requete = filtres.Appliquer(Filtrer(db, user, prospects, q, source, statut, commercialId, nonAffectes));
            var total = await requete.CountAsync();
            var p = Math.Max(1, page ?? 1);
            var t = Math.Clamp(taille ?? 100, 1, 300);
            var fiches = await requete.OrderByDescending(f => f.UpdatedAt ?? f.CreatedAt).ThenBy(f => f.RaisonSociale).Skip((p - 1) * t).Take(t).ToListAsync();
            var ids = fiches.Select(f => f.Id).ToList();
            var titulaires = await Titulaires(db, user, ids);
            var dernieres = await db.Activites.AsNoTracking().Where(a => a.FicheId != null && ids.Contains(a.FicheId.Value)).GroupBy(a => a.FicheId!.Value)
                .Select(x => x.OrderByDescending(a => a.Date).Select(a => new { FicheId = a.FicheId!.Value, a.Date, a.Contenu }).First()).ToListAsync();
            var affaires = await db.Affaires.AsNoTracking().Where(a => ids.Contains(a.FicheId)).GroupBy(a => a.FicheId).Select(x => new { x.Key, N = x.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.N);

            return Results.Ok(new
            {
                total,
                compteurs = new
                {
                    actifs = await actifs.CountAsync(),
                    nouveauxMois = await prospects.CountAsync(f => f.CreatedAt >= debutMois),
                    devenusClientsAnnee = await visibles.CountAsync(f => f.DevenuClientLe >= debutAnnee),
                    parSource = await actifs.GroupBy(f => f.Source).Select(x => new { source = x.Key, nombre = x.Count() }).OrderByDescending(x => x.nombre).ToListAsync(),
                    parStatut = await prospects.GroupBy(f => f.StatutProspect).Select(x => new { statut = x.Key, nombre = x.Count() }).ToListAsync(),
                },
                droits = Droits_(user),
                coordonneesMasquees = !Perimetre.VoitCoordonnees(user),
                items = fiches.Select(f =>
                {
                    var tit = titulaires.GetValueOrDefault(f.Id) ?? [];
                    var derniere = dernieres.FirstOrDefault(d => d.FicheId == f.Id);
                    return new
                    {
                        id = f.Id, partenaireId = f.PartenaireId, raisonSociale = f.RaisonSociale, statut = f.Statut, statutProspect = f.StatutProspect,
                        source = f.Source, sourceDetail = f.SourceDetail, segment = f.Segment, ville = f.Ville, nature = f.Nature,
                        contactNom = f.ContactNom, contactFonction = f.ContactFonction, telephone = Coord(user, f.Telephone), email = Coord(user, f.Email),
                        produitsInteret = f.ProduitsInteret, archive = f.Archive, importRef = f.ImportRef, creeLe = f.CreatedAt,
                        commercialNom = tit.Count == 0 ? null : string.Join(", ", tit.Select(x => x.CommercialNom).Distinct()), titulaires = tit,
                        derniereActivite = derniere is null ? null : new { date = derniere.Date, contenu = derniere.Contenu },
                        affaires = affaires.GetValueOrDefault(f.Id),
                    };
                }),
            });
        }).Exige(Droits.ComProspects);

        g.MapPost("/", async (SaisieFiche s, CommercialDbContext db, Perimetre perimetre, IPartenairesEcriture ecriture, IUtilisateursLookup utilisateurs, ClaimsPrincipal user) =>
        {
            var erreurs = await ValiderAsync(db, s with { Source = s.Source ?? "terrain" });
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            var nom = Net(s.RaisonSociale)!;
            var cle = Fiches.Cle(nom);

            // Doublon parmi les fiches : refusé, la fiche existante est indiquée (sans l'ouvrir à qui ne la voit pas).
            var existante = await db.Fiches.AsNoTracking().Where(f => f.CleDoublon == cle).OrderBy(f => f.CreatedAt).FirstOrDefaultAsync();
            if (existante is not null)
            {
                var suivi = await db.Conditions.AsNoTracking().Where(c => c.FicheId == existante.Id && c.CommercialNom != null).Select(c => c.CommercialNom).ToListAsync();
                return Results.Conflict(new
                {
                    message = $"{(existante.Statut == StatutsTiers.Client ? "Un client" : "Un prospect")} nommé « {existante.RaisonSociale} » existe déjà"
                        + (suivi.Count > 0 ? $", suivi par {string.Join(", ", suivi.Distinct())}" : "") + ". Ouvrez sa fiche plutôt que d'en créer une nouvelle.",
                    // accessible : l'écran ne propose « Ouvrir la fiche » qu'à qui la voit (sinon le lien mènerait à une page introuvable).
                    fiche = new { id = existante.Id, raisonSociale = existante.RaisonSociale, statut = existante.Statut,
                        accessible = await perimetre.Fiches(user).AnyAsync(f => f.Id == existante.Id) },
                });
            }

            // Doublon parmi les partenaires : ICE, CIN ou même nom, le partenaire est proposé ; même téléphone, confirmation.
            var doublons = await ecriture.DoublonsAsync(nom, Net(s.Telephone), Net(s.Ice)?.Replace(" ", ""), Net(s.Cin)?.Replace(" ", ""));
            var proposes = doublons.Bloquants.Concat(doublons.Probables.Where(d => d.Motif != "telephone")).ToList();
            if (proposes.Count > 0)
                return Results.Conflict(new
                {
                    message = $"{proposes[0].Nom} existe déjà dans PROGIX ({Motif(proposes[0].Motif)}) : ouvrez sa fiche au lieu de créer un prospect.",
                    confirmable = false, partenaires = Doublons(doublons, user),
                });
            if (doublons.Probables.Count > 0 && s.MalgreDoublonsProbables != true)
                return Results.Conflict(new
                {
                    message = "Un client ou partenaire de PROGIX a le même téléphone : vérifiez qu'il ne s'agit pas du même avant de confirmer la création.",
                    confirmable = true, partenaires = Doublons(doublons, user),
                });

            var entite = s.Entite ?? Perimetre.SocieteParDefaut(user);
            if (!Entites.Labels.ContainsKey(entite)) return Conflit("Société inconnue.");
            if (user.RefusPiece(entite) is { } refus) return refus;
            var (commercial, erreurCommercial) = await TitulaireAsync(utilisateurs, user, s.CommercialId, entite);
            if (erreurCommercial is not null) return Conflit(erreurCommercial);

            var f = new FicheCommerciale { Statut = StatutsTiers.Prospect, StatutProspect = StatutsProspect.Nouveau };
            Appliquer(f, s with { Source = s.Source ?? "terrain" }, user, false);
            db.Fiches.Add(f);
            if (commercial is not null) await Portefeuille.AffecterAsync(db, f.Id, entite, commercial.Id, commercial.Nom, DateOnly.FromDateTime(DateTime.UtcNow));
            Tracer(db, f.Id, user, "Prospect créé.");
            await db.SaveChangesAsync();
            return Results.Ok(new { id = f.Id });
        }).Exige(Droits.ComProspects, Droits.Modification);

        // ---------- Export Excel de la liste filtrée (direction commerciale, réserve C12)

        g.MapGet("/export.xlsx", async (string? q, string? source, string? statut, Guid? commercialId, bool? nonAffectes, bool? archives,
            CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var prospects = perimetre.Fiches(user).AsNoTracking().Where(f => f.Statut == StatutsTiers.Prospect && f.Archive == (archives == true));
            var fiches = await Filtrer(db, user, prospects, q, source, statut, commercialId, nonAffectes).OrderBy(f => f.RaisonSociale).Take(10000).ToListAsync();
            var titulaires = await Titulaires(db, user, fiches.Select(f => f.Id));
            var libelles = await db.Listes.AsNoTracking().ToDictionaryAsync(l => (l.Type, l.Code), l => l.Libelle);
            string L(string type, string? code) => code is null ? "" : libelles.GetValueOrDefault((type, code), code);
            string C(string? v) => Masquage.EstMasquee(user, v) ? "Masqué" : Masquage.Coordonnee(user, v) ?? "";

            var societes = Entites.Labels.Where(e => user.VoitEntite(e.Key)).ToList();
            string[] entetes =
            [
                "Raison sociale", "Statut", "Source", "Précision", "Segment", "Ville", "Zone", "Adresse", "Contact", "Fonction", "Téléphone", "Email", "Produits",
                .. societes.Select(e => $"Commercial {e.Value}"), "ICE", "RC", "IF", "Patente", "CIN", "Forme juridique", "Rattaché à PROGIX", "Créé le",
            ];
            using var wb = new XLWorkbook();
            var ws = wb.AddWorksheet("Prospects");
            for (var c = 0; c < entetes.Length; c++) ws.Cell(1, c + 1).Value = entetes[c];
            var ligne = 2;
            foreach (var f in fiches)
            {
                var tit = titulaires.GetValueOrDefault(f.Id) ?? [];
                List<string> v =
                [
                    f.RaisonSociale, LibelleStatut(f.StatutProspect), L(TypesListe.Source, f.Source), f.SourceDetail ?? "", L(TypesListe.Segment, f.Segment), f.Ville ?? "",
                    f.Zone ?? "", f.Adresse ?? "", f.ContactNom ?? "", f.ContactFonction ?? "", C(f.Telephone), C(f.Email),
                    string.Join(", ", f.ProduitsInteret.Select(x => L(TypesListe.Produit, x))),
                    .. societes.Select(e => tit.FirstOrDefault(x => x.Entite == e.Key)?.CommercialNom ?? ""),
                    f.Ice ?? "", f.Rc ?? "", f.IdentifiantFiscal ?? "", f.Patente ?? "", f.Cin ?? "", f.FormeJuridique ?? "", f.PartenaireId is null ? "Non" : "Oui",
                    f.CreatedAt.ToString("dd/MM/yyyy"),
                ];
                for (var c = 0; c < v.Count; c++) ws.Cell(ligne, c + 1).SetValue(v[c]);
                ligne++;
            }
            var entete = ws.Range(1, 1, 1, entetes.Length);
            entete.Style.Font.Bold = true; entete.Style.Fill.BackgroundColor = XLColor.FromHtml("#1B2A6B"); entete.Style.Font.FontColor = XLColor.White;
            ws.Columns().AdjustToContents(1, Math.Min(ligne, 200));
            ws.SheetView.FreezeRows(1);
            using var sortie = new MemoryStream();
            wb.SaveAs(sortie);
            return Results.File(sortie.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"prospects-{DateTime.UtcNow:yyyy-MM-dd}.xlsx");
        }).Exige(Droits.ComExportProspects);

        // ---------- Import (aperçu, puis confirmation), repris d'Accroch'

        g.MapGet("/import/trame.xlsx", async (CommercialDbContext db) =>
        {
            var sources = await db.Listes.AsNoTracking().Where(l => l.Type == TypesListe.Source && l.Actif).OrderBy(l => l.Ordre).Select(l => l.Libelle).ToListAsync();
            return Results.File(ImportProspects.Trame(sources), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "trame-prospects.xlsx");
        }).Exige(Droits.ComImportProspects);

        // confirmer absent ou faux : aperçu seul. Vrai : création des lignes « à créer », les autres sont ignorées et listées.
        g.MapPost("/import", async (IFormFile fichier, [FromForm] string? source, [FromForm] string? sourceDetail, [FromForm] Guid? commercialId,
            [FromForm] string? entite, [FromForm] bool? confirmer, CommercialDbContext db, IPartenairesEcriture ecriture, IUtilisateursLookup utilisateurs,
            ClaimsPrincipal user) =>
        {
            if (fichier.Length == 0) return Conflit("Le fichier est vide.");
            if (fichier.Length > ImportProspects.TailleMax) return Conflit("Fichier trop volumineux (5 Mo au plus).");
            var src = Net(source) ?? "salon";
            if (!await db.Listes.AnyAsync(l => l.Type == TypesListe.Source && l.Code == src && l.Actif)) return Conflit("Source inconnue.");
            var detail = Net(sourceDetail);
            if (detail is { Length: > 200 }) return Conflit("La précision de la source compte 200 caractères au plus.");
            var societe = Net(entite) ?? Perimetre.SocieteParDefaut(user);
            if (!Entites.Labels.ContainsKey(societe)) return Conflit("Société inconnue.");
            if (user.RefusPiece(societe) is { } refus) return refus;
            var (parDefaut, erreurCommercial) = await TitulaireAsync(utilisateurs, user, commercialId, societe);
            if (erreurCommercial is not null) return Conflit(erreurCommercial);

            ImportProspects.Lecture lecture;
            try
            {
                using var flux = new MemoryStream();
                await fichier.CopyToAsync(flux);
                lecture = ImportProspects.Lire(flux.ToArray(), fichier.FileName);
            }
            catch (ImportProspects.ErreurImport e) { return Conflit(e.Message); }
            if (lecture.Lignes.Count == 0) return Conflit("Aucune ligne de prospect trouvée sous l'en-tête.");
            if (lecture.Lignes.Count > ImportProspects.LignesMax) return Conflit($"Le fichier contient {lecture.Lignes.Count} prospects : {ImportProspects.LignesMax} au plus par import.");

            var produits = await db.Listes.AsNoTracking().Where(l => l.Type == TypesListe.Produit && l.Actif).Select(l => new { l.Code, l.Libelle }).ToListAsync();
            var listeProduits = produits.Select(x => (x.Code, x.Libelle)).ToList();
            var cles = (await db.Fiches.AsNoTracking().Select(f => f.CleDoublon).ToListAsync()).ToHashSet();
            var constats = ImportProspects.Constater(lecture.Lignes, cles);
            // Le commercial d'une ligne ne compte que pour qui affecte les prospects ; il doit pouvoir tenir un client de la société choisie.
            var affecte = user.Peut(Droits.ComPortefeuille);
            var commerciaux = affecte ? (await utilisateurs.ParQualiteAsync(Droits.QualiteCommercial)).ToList() : [];
            var imposees = await utilisateurs.EntitesImposeesAsync(commerciaux.Select(c => c.Id));
            commerciaux = commerciaux.Where(c => imposees.GetValueOrDefault(c.Id) is not { } e || e == societe).ToList();

            var enregistrer = confirmer == true;
            var aujourdhui = DateOnly.FromDateTime(DateTime.UtcNow);
            var resultats = new List<object>();
            int aCreer = 0, dejaFiches = 0, dejaPartenaires = 0, erreurs = 0, nonAffectes = 0;
            for (var i = 0; i < lecture.Lignes.Count; i++)
            {
                var l = lecture.Lignes[i];
                var nom = l.RaisonSociale;
                var telephone = l[ImportProspects.Champs.Telephone];
                var email = ImportProspects.Email(l[ImportProspects.Champs.Email]);
                var commercial = ImportProspects.Commercial(l[ImportProspects.Champs.Commercial], commerciaux, c => c.Nom) ?? parDefaut;
                var codes = ImportProspects.Produits(l[ImportProspects.Champs.Produits], listeProduits);
                string statut, message = "";
                switch (constats[i])
                {
                    case ImportProspects.Constat.SansNom: statut = "erreur"; message = "Ligne sans nom."; break;
                    case ImportProspects.Constat.DejaFiche: statut = "doublon"; message = "Prospect ou client déjà présent : ligne ignorée."; break;
                    case ImportProspects.Constat.EnDoubleDansLeFichier: statut = "doublon"; message = "Même nom plus haut dans le fichier : ligne ignorée."; break;
                    default: statut = "a_creer"; break;
                }
                if (statut == "a_creer" && ErreurLigne(l, nom, telephone) is { } erreur) (statut, message) = ("erreur", erreur);
                if (statut == "a_creer")
                {
                    var doublons = await ecriture.DoublonsAsync(nom, telephone, null, null);
                    var partenaire = doublons.Bloquants.Concat(doublons.Probables.Where(d => d.Motif != "telephone")).FirstOrDefault();
                    if (partenaire is not null) (statut, message) = ("partenaire", $"Déjà dans PROGIX : {partenaire.Nom} ({Motif(partenaire.Motif)}). Ouvrez sa fiche plutôt que de créer un prospect.");
                    else if (doublons.Probables.FirstOrDefault() is { } memeTel) message = $"Même téléphone que {NomAuTelephone(memeTel, user)} : à vérifier.";
                }
                switch (statut)
                {
                    case "erreur": erreurs++; break;
                    case "doublon": dejaFiches++; break;
                    case "partenaire": dejaPartenaires++; break;
                    default:
                        aCreer++;
                        if (commercial is null) nonAffectes++;
                        if (enregistrer)
                        {
                            statut = "cree";
                            var f = new FicheCommerciale
                            {
                                RaisonSociale = nom, CleDoublon = Fiches.Cle(nom), Statut = StatutsTiers.Prospect, StatutProspect = StatutsProspect.Nouveau,
                                Source = src, SourceDetail = detail, ContactNom = Net(l.Contact), ContactFonction = Net(l[ImportProspects.Champs.ContactFonction]),
                                Telephone = Net(telephone), Email = email, Ville = Net(l[ImportProspects.Champs.Ville]), ProduitsInteret = codes, Nature = Rattachement.Autre,
                                ImportRef = l[ImportProspects.Champs.Reference] is { } r ? Tronquer($"{src}:{r}", 100) : null,
                            };
                            db.Fiches.Add(f);
                            if (commercial is not null) await Portefeuille.AffecterAsync(db, f.Id, societe, commercial.Id, commercial.Nom, aujourdhui);
                            var commentaire = l[ImportProspects.Champs.Commentaire];
                            Tracer(db, f.Id, user, Tronquer($"Importé depuis {fichier.FileName}{(detail is null ? "" : $" ({detail})")}.{(commentaire is null ? "" : $"\n{commentaire}")}", 4000));
                        }
                        break;
                }
                resultats.Add(new
                {
                    numero = l.Numero, raisonSociale = nom, contact = l.Contact, ville = l[ImportProspects.Champs.Ville],
                    telephone = Coord(user, telephone), email = Coord(user, email), produits = codes, commercialNom = commercial?.Nom, statut, message,
                });
            }
            if (enregistrer && aCreer > 0) await db.SaveChangesAsync();
            return Results.Ok(new
            {
                enregistre = enregistrer,
                colonnes = ImportProspects.Libelles.Where(x => lecture.Colonnes.Contains(x.Champ)).Select(x => x.Libelle),
                lignes = resultats.Count, aCreer, dejaFiches, dejaPartenaires, erreurs, nonAffectes,
                details = resultats,
            });
        }).DisableAntiforgery().Exige(Droits.ComImportProspects);
    }

    private static object Droits_(ClaimsPrincipal u) => new
    {
        peutCreer = u.Peut(Droits.ComProspects, Droits.Modification),
        peutImporter = u.Peut(Droits.ComImportProspects),
        peutExporter = u.Peut(Droits.ComExportProspects),
        peutAffecter = u.Peut(Droits.ComPortefeuille),
        peutArchiver = u.Peut(Droits.ComProspects, Droits.Suppression),
        voitCoordonnees = Perimetre.VoitCoordonnees(u),
    };

    private static string Motif(string motif) => motif switch
    {
        "ice" => "même ICE", "cin" => "même CIN", "nom" => "même nom", "telephone" => "même téléphone", _ => motif,
    };

    private static string LibelleStatut(string s) => s switch
    {
        StatutsProspect.Nouveau => "Nouveau", StatutsProspect.AQualifier => "À qualifier", StatutsProspect.Qualifie => "Qualifié", StatutsProspect.Abandonne => "Abandonné", _ => s,
    };

    private static string Tronquer(string s, int max) => s.Length <= max ? s : s[..max];

    /// <summary>Valeurs d'une ligne d'import trop longues pour la fiche (ou pour la fiche partenaire au rattachement).</summary>
    private static string? ErreurLigne(ImportProspects.LigneLue l, string nom, string? telephone)
    {
        if (nom.Length > 200) return "Nom trop long (200 caractères au plus).";
        if (telephone is { Length: > 30 }) return "Téléphone trop long (30 caractères au plus).";
        if (l.Contact is { Length: > 150 }) return "Nom du contact trop long (150 caractères au plus).";
        if (l[ImportProspects.Champs.ContactFonction] is { Length: > 100 }) return "Fonction trop longue (100 caractères au plus).";
        if (l[ImportProspects.Champs.Ville] is { Length: > 100 }) return "Ville trop longue (100 caractères au plus).";
        if (ImportProspects.Email(l[ImportProspects.Champs.Email]) is { Length: > 200 }) return "Adresse e-mail trop longue.";
        return null;
    }

    /// <summary>
    /// Titulaire d'un nouveau prospect : le commercial choisi par qui affecte les prospects ; sinon la personne elle-même si elle est commerciale
    /// (un technico-commercial garde ainsi la main sur ce qu'il saisit) ; sinon personne (prospect à affecter).
    /// </summary>
    private static async Task<(UtilisateurFiche? Commercial, string? Erreur)> TitulaireAsync(IUtilisateursLookup utilisateurs, ClaimsPrincipal user, Guid? choisi, string entite)
    {
        if (user.Peut(Droits.ComPortefeuille))
            return choisi is { } id ? await CommercialAsync(utilisateurs, id, entite) : (null, null);
        var moi = user.UserId();
        if (!(await utilisateurs.ParQualiteAsync(Droits.QualiteCommercial)).Any(u => u.Id == moi)) return (null, null);
        return await CommercialAsync(utilisateurs, moi, entite);
    }

    /// <summary>Filtres de la liste et de l'export : texte (nom, ville, contact), source, statut (abandonnés exclus par défaut), commercial.</summary>
    private static IQueryable<FicheCommerciale> Filtrer(CommercialDbContext db, ClaimsPrincipal user, IQueryable<FicheCommerciale> q, string? texte, string? source,
        string? statut, Guid? commercialId, bool? nonAffectes)
    {
        if (!string.IsNullOrWhiteSpace(texte))
        {
            var like = $"%{texte.Trim()}%";
            q = q.Where(f => EF.Functions.ILike(f.RaisonSociale, like) || EF.Functions.ILike(f.Ville ?? "", like) || EF.Functions.ILike(f.ContactNom ?? "", like));
        }
        if (!string.IsNullOrWhiteSpace(source)) q = q.Where(f => f.Source == source);
        if (!string.IsNullOrWhiteSpace(statut) && StatutsProspect.Tous.Contains(statut)) q = q.Where(f => f.StatutProspect == statut);
        else if (statut != "tous") q = q.Where(f => f.StatutProspect != StatutsProspect.Abandonne);
        if (!Perimetre.LimiteAuPortefeuille(user))
        {
            if (commercialId is { } cid) q = q.Where(f => db.Conditions.Any(c => c.FicheId == f.Id && c.CommercialId == cid));
            if (nonAffectes == true) q = q.Where(f => !db.Conditions.Any(c => c.FicheId == f.Id && c.CommercialId != null));
        }
        return q;
    }
}
