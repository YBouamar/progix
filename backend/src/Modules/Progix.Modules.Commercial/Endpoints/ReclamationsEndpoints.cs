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
/// Réclamations (/api/commercial/reclamations) : enregistrement, traitement par le responsable désigné, vérification et analyse par la Qualité,
/// réaffectation par le directeur commercial. Chaque point d'accès pose sa propre condition d'accès : le contrôle par chemin de
/// ControleDroits ne couvre pas /api/commercial. Le périmètre (<see cref="Perimetre.Reclamations"/>) fait aussi voir au responsable désigné et à
/// l'auteur leurs réclamations sans autre droit (décision D17) ; une réclamation de l'autre société reste inexistante (404).
/// </summary>
public static class ReclamationsEndpoints
{
    private static readonly (string Code, string Libelle)[] LibellesSupports =
        [(SupportsReclamation.Mail, "Courriel"), (SupportsReclamation.Fax, "Fax"), (SupportsReclamation.Verbal, "Verbal"), (SupportsReclamation.Telephone, "Téléphone"), (SupportsReclamation.Ecrit, "Écrit")];
    private static readonly (string Code, string Libelle)[] LibellesOrigines =
        [(OriginesReclamation.Decideur, "Décideur"), (OriginesReclamation.ResponsableChantier, "Responsable de chantier"), (OriginesReclamation.TechnicienSuivi, "Technicien de suivi"), (OriginesReclamation.TechnicoCommercial, "Technico-commercial")];
    private static readonly (string Code, string Libelle)[] LibellesTraitements =
        [(TypesTraitement.Corriger, "Corriger"), (TypesTraitement.Indemniser, "Indemniser"), (TypesTraitement.Remplacer, "Remplacer"), (TypesTraitement.Autre, "Autre")];
    private static readonly (string Code, string Libelle)[] LibellesDelais =
        [(DelaisReclamation.H24, "24 h"), (DelaisReclamation.H48, "48 h"), (DelaisReclamation.Plus48h, "Plus de 48 h")];

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/commercial/reclamations").WithTags("Commercial").RequireAuthorization();

        // Liste, indicateurs et filtres : tout compte connecté, le périmètre limite ce qu'il voit.
        g.MapGet("/", async (string? etape, bool? retard, string? q, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var maintenant = DateTime.UtcNow;
            var visibles = perimetre.Reclamations(user).AsNoTracking();
            var requete = from r in visibles join f in db.Fiches.AsNoTracking() on r.FicheId equals f.Id select new { r, client = f.RaisonSociale };
            if (retard == true) requete = requete.Where(x => x.r.Etape == EtapesReclamation.Traitement && x.r.Echeance < maintenant);
            else if (!string.IsNullOrWhiteSpace(etape)) requete = requete.Where(x => x.r.Etape == etape);
            else requete = requete.Where(x => x.r.Etape != EtapesReclamation.Cloturee);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var t = q.Trim().ToLower();
                // Recherche : numéro, client, projet et description de la réclamation.
                requete = requete.Where(x => x.r.Numero.ToLower().Contains(t) || x.client.ToLower().Contains(t) || (x.r.Projet != null && x.r.Projet.ToLower().Contains(t))
                    || x.r.Description.ToLower().Contains(t));
            }
            var lignes = await requete.OrderBy(x => x.r.Echeance).ThenByDescending(x => x.r.DateReception).Take(300).ToListAsync();

            var debutAnnee = new DateTime(maintenant.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var ouvertes = await visibles.CountAsync(r => r.Etape != EtapesReclamation.Cloturee);
            var horsDelai = await visibles.CountAsync(r => r.Etape == EtapesReclamation.Traitement && r.Echeance < maintenant);
            var cloturees = await visibles.Where(r => r.ClotureeLe >= debutAnnee && r.TraitementViseLe != null).Select(r => new { r.CreatedAt, Vise = r.TraitementViseLe!.Value }).ToListAsync();
            var nbCloturees = await visibles.CountAsync(r => r.ClotureeLe >= debutAnnee);
            var verifiees = await visibles.CountAsync(r => r.VerificationViseeLe >= debutAnnee);
            var efficaces = await visibles.CountAsync(r => r.VerificationViseeLe >= debutAnnee && r.VerificationResultat == ResultatsVerification.Efficace);
            return Results.Ok(new
            {
                peutSaisir = user.Peut(Droits.ComReclamations, Droits.Modification),
                indicateurs = new
                {
                    ouvertes, horsDelai, clotureesAnnee = nbCloturees, verifiees, efficaces,
                    delaiMoyenHeures = cloturees.Count == 0 ? (double?)null : Math.Round(cloturees.Average(c => (c.Vise - c.CreatedAt).TotalHours)),
                },
                items = lignes.Select(x => Resume(x.r, x.client, maintenant)),
            });
        });

        // Options du formulaire : services actifs avec leurs responsables possibles (D17), délais, listes. Pour qui saisit ou réaffecte.
        g.MapGet("/options", async (CommercialDbContext db, IUtilisateursLookup utilisateurs, ClaimsPrincipal user) =>
        {
            if (!user.Peut(Droits.ComReclamations, Droits.Modification) && !user.Peut(Droits.ComReclamationsReaffectation))
                return RefusEntite.Refuser("Vous ne pouvez ni enregistrer ni réaffecter une réclamation.");
            var parametres = await Parametres(db);
            var services = await db.Services.AsNoTracking().Where(s => s.Actif).OrderBy(s => s.Ordre).ToListAsync();
            var personnes = await utilisateurs.ParFonctionsAsync(services.SelectMany(x => x.Fonctions));
            var imposees = await utilisateurs.EntitesImposeesAsync(personnes.Select(p => p.Id));
            var listes = await db.Listes.AsNoTracking().Where(l => l.Actif && (l.Type == TypesListe.Produit || l.Type == TypesListe.NatureService)).OrderBy(l => l.Ordre).ToListAsync();
            return Results.Ok(new
            {
                entiteParDefaut = Perimetre.SocieteParDefaut(user),
                joursVerification = CircuitReclamation.JoursVerification(parametres),
                delais = LibellesDelais.Select(d => new { code = d.Code, libelle = d.Libelle, heures = CircuitReclamation.Heures(d.Code, parametres) }),
                supports = LibellesSupports.Select(x => new { code = x.Code, libelle = x.Libelle }),
                origines = LibellesOrigines.Select(x => new { code = x.Code, libelle = x.Libelle }),
                typesTraitement = LibellesTraitements.Select(x => new { code = x.Code, libelle = x.Libelle }),
                produits = listes.Where(l => l.Type == TypesListe.Produit).Select(l => new { code = l.Code, libelle = l.Libelle }),
                natures = listes.Where(l => l.Type == TypesListe.NatureService).Select(l => new { code = l.Code, libelle = l.Libelle }),
                services = services.Select(s => new
                {
                    code = s.Code, libelle = s.Libelle,
                    responsables = personnes.Where(p => s.Fonctions.Contains(p.Role))
                        .Select(p => new { id = p.Id, nom = p.Nom, fonction = p.Role, entite = imposees.GetValueOrDefault(p.Id) }),
                }),
            });
        });

        g.MapGet("/{id:guid}", async (Guid id, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var r = await perimetre.Reclamations(user).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            var maintenant = DateTime.UtcNow;
            var fiche = await db.Fiches.AsNoTracking().FirstOrDefaultAsync(f => f.Id == r.FicheId);
            var affaire = r.AffaireId is { } a ? await db.Affaires.AsNoTracking().Where(x => x.Id == a).Select(x => new { x.Id, x.Code, x.Projet }).FirstOrDefaultAsync() : null;
            var moi = user.UserId();
            var chronologie = await db.Activites.AsNoTracking().Where(x => x.FicheId == r.FicheId && x.Contenu.Contains(r.Numero)).OrderBy(x => x.Date)
                .Select(x => new { x.Id, x.Date, x.Contenu, par = x.AuteurNom }).ToListAsync();
            return Results.Ok(new
            {
                reclamation = Detail(r, fiche?.RaisonSociale ?? "", fiche?.PartenaireId, affaire, maintenant),
                droits = new
                {
                    peutTraiter = r.Etape == EtapesReclamation.Traitement && PeutTraiter(user, r, moi),
                    peutVerifier = r.Etape == EtapesReclamation.Verification && user.Peut(Droits.ComReclamationsQualite),
                    peutAnalyser = r.Etape == EtapesReclamation.Analyse && user.Peut(Droits.ComReclamationsQualite),
                    peutReaffecter = r.Etape == EtapesReclamation.Traitement && user.Peut(Droits.ComReclamationsReaffectation),
                },
                chronologie,
            });
        });

        // Clients proposés à la saisie, limités à ce que la personne peut viser : un technico-commercial, les clients de son portefeuille
        // (société imposée respectée) ; les autres, les clients de PROGIX (cessions exclues). Aucune coordonnée.
        g.MapGet("/clients", async (string? q, int? pageSize, CommercialDbContext db, Perimetre perimetre, IPartenairesLookup partenaires, ClaimsPrincipal user) =>
        {
            if (!user.Peut(Droits.ComReclamations, Droits.Modification)) return RefusEntite.Refuser("Vous ne pouvez pas enregistrer une réclamation.");
            var taille = Math.Clamp(pageSize ?? 8, 1, 50);
            var texte = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
            if (!Perimetre.LimiteAuPortefeuille(user))
            {
                var page = await partenaires.ClientsAsync(texte, 1, taille);
                return Results.Ok(new { total = page.Total, items = page.Items.Select(c => new { id = c.Id, nom = c.Nom, typeLabel = LibellesTypesPartenaire.Libelle(c.Type) ?? c.Type }) });
            }
            var moi = user.UserId();
            var imposee = user.EntiteImposee();
            var portefeuille = db.Conditions.Where(c => c.CommercialId == moi && (imposee == null || c.Entite == imposee)).Select(c => c.FicheId);
            var requete = db.Fiches.AsNoTracking().Where(f => portefeuille.Contains(f.Id) && f.Statut == StatutsTiers.Client && f.PartenaireId != null);
            if (texte is not null) requete = requete.Where(f => EF.Functions.ILike(f.RaisonSociale, $"%{texte}%"));
            var total = await requete.CountAsync();
            var items = await requete.OrderBy(f => f.RaisonSociale).Take(taille).Select(f => new { id = f.PartenaireId!.Value, nom = f.RaisonSociale, typeLabel = "Client" }).ToListAsync();
            return Results.Ok(new { total, items });
        });

        g.MapPost("/", async (CreerInput input, CommercialDbContext db, Perimetre perimetre, Fiches fiches, NumerotationCommercial numerotation, ServiceAvis avis,
            IProjetsLookup projets, IUtilisateursLookup utilisateurs, ClaimsPrincipal user) =>
        {
            if (!user.Peut(Droits.ComReclamations, Droits.Modification)) return RefusEntite.Refuser("Vous ne pouvez pas enregistrer une réclamation.");
            var maintenant = DateTime.UtcNow;
            var aujourdhui = DateOnly.FromDateTime(maintenant);

            // Contrôle de la saisie.
            var erreurs = new Dictionary<string, string[]>();
            var description = (input.Description ?? "").Trim();
            if (description.Length < 5) erreurs["description"] = ["Décrivez la réclamation."];
            else if (description.Length > 4000) erreurs["description"] = ["La description est trop longue (4000 caractères au plus)."];
            if (input.Support is null || !CircuitReclamation.Supports.Contains(input.Support)) erreurs["support"] = ["Indiquez le support."];
            if (input.Origine is null || !CircuitReclamation.Origines.Contains(input.Origine)) erreurs["origine"] = ["Indiquez l'origine."];
            var delai = input.Delai ?? DelaisReclamation.H48;
            if (!CircuitReclamation.Delais.Contains(delai)) erreurs["delai"] = ["Délai inconnu."];
            var dateReception = input.DateReception ?? aujourdhui;
            if (dateReception > aujourdhui) erreurs["dateReception"] = ["La date de réception ne peut pas être dans le futur."];
            if ((input.PieceType is null) != (input.PieceId is null) || (input.PieceType is not null && !CircuitReclamation.TypesPiece.Contains(input.PieceType)))
                erreurs["piece"] = ["Indiquez le type de la pièce (bon de livraison ou facture) et son identifiant."];
            if (input.Projet is { Length: > 200 }) erreurs["projet"] = ["Le nom du projet est trop long."];
            if (input.Ville is { Length: > 100 }) erreurs["ville"] = ["La ville est trop longue."];
            if (input.NatureAutre is { Length: > 300 }) erreurs["natureAutre"] = ["La précision de la nature est trop longue."];
            var produits = (input.NatureProduits ?? []).Distinct().ToList();
            var natures = (input.NatureServices ?? []).Distinct().ToList();
            var autre = string.IsNullOrWhiteSpace(input.NatureAutre) ? null : input.NatureAutre.Trim();
            if (CircuitReclamation.ErreurNature(produits, natures, autre) is { } sansNature) erreurs["nature"] = [sansNature];
            else
            {
                var connus = await db.Listes.AsNoTracking().Where(l => l.Type == TypesListe.Produit || l.Type == TypesListe.NatureService).Select(l => new { l.Type, l.Code }).ToListAsync();
                if (produits.Any(p => !connus.Any(c => c.Type == TypesListe.Produit && c.Code == p)) || natures.Any(n => !connus.Any(c => c.Type == TypesListe.NatureService && c.Code == n)))
                    erreurs["nature"] = ["Nature de réclamation inconnue."];
            }
            if (input.ServiceCode is null) erreurs["serviceCode"] = ["Choisissez le service concerné."];
            if (input.ResponsableId is null) erreurs["responsableId"] = ["Choisissez le responsable du traitement."];
            if (input.FicheId is null && input.PartenaireId is null) erreurs["ficheId"] = ["Choisissez le client."];
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);

            // Client : une fiche au statut client (jamais un prospect), dans le portefeuille d'un technico-commercial.
            var fiche = input.FicheId is { } fid ? await db.Fiches.FirstOrDefaultAsync(f => f.Id == fid) : await fiches.PourPartenaireAsync(input.PartenaireId!.Value);
            if (fiche is null) return Conflit("Client introuvable.");
            if (fiche.Statut != StatutsTiers.Client) return Conflit("Une réclamation se rattache à un client, pas à un prospect.");
            if (Perimetre.LimiteAuPortefeuille(user) && !await perimetre.FichesDuPortefeuille(user.UserId()).ContainsAsync(fiche.Id))
                return RefusEntite.Refuser("Ce client ne fait pas partie de votre portefeuille.");

            // Société : celle de l'affaire ou du projet liés, sinon la société choisie, sinon celle du compte.
            string? entite = null;
            Affaire? affaire = null;
            if (input.AffaireId is { } aid)
            {
                affaire = await db.Affaires.AsNoTracking().FirstOrDefaultAsync(a => a.Id == aid);
                if (affaire is null || affaire.FicheId != fiche.Id) return Conflit("Cette affaire n'est pas celle de ce client.");
                entite = affaire.Entite;
            }
            if (input.ProjetId is { } pid)
            {
                var projet = await projets.ProjetAsync(pid);
                if (projet is null) return Conflit("Projet introuvable.");
                if (fiche.PartenaireId != projet.ClientId) return Conflit("Ce projet n'est pas celui de ce client.");
                if (entite is not null && entite != projet.Entite) return Conflit("L'affaire et le projet relèvent de sociétés différentes.");
                entite = projet.Entite;
            }
            entite ??= input.Entite ?? Perimetre.SocieteParDefaut(user);
            if (!Entites.Labels.ContainsKey(entite)) return Conflit("Société inconnue.");
            if (user.RefusPiece(entite) is { } refus) return refus;

            // Service actif et responsable de ce service (décision D17).
            var service = await db.Services.AsNoTracking().FirstOrDefaultAsync(s => s.Code == input.ServiceCode && s.Actif);
            if (service is null) return Conflit("Service inconnu ou désactivé.");
            var (responsable, erreurResponsable) = await ResponsableAsync(utilisateurs, service, input.ResponsableId!.Value, entite);
            if (responsable is null) return Conflit(erreurResponsable!);

            var parametres = await Parametres(db);
            var r = new Reclamation
            {
                Entite = entite, DateReception = dateReception, FicheId = fiche.Id, AffaireId = affaire?.Id, ProjetId = input.ProjetId,
                PieceType = input.PieceType, PieceId = input.PieceId,
                Projet = string.IsNullOrWhiteSpace(input.Projet) ? affaire?.Projet : input.Projet.Trim(),
                Ville = string.IsNullOrWhiteSpace(input.Ville) ? affaire?.Ville ?? fiche.Ville : input.Ville.Trim(),
                Description = description, Support = input.Support!, Origine = input.Origine!, NatureProduits = produits, NatureServices = natures, NatureAutre = autre,
                EnregistreeParId = user.UserId(), EnregistreeParNom = user.UserName(),
            };
            r.Numero = await numerotation.ProchainAsync(Domain.TypesNumero.Reclamation, entite, maintenant.Year);
            CircuitReclamation.Demarrer(r, service.Code, responsable.Id, responsable.Nom, delai, maintenant, parametres);
            db.Reclamations.Add(r);
            Tracer(db, r, user, $"Réclamation {r.Numero} enregistrée.");
            await db.SaveChangesAsync();
            await avis.AvertirAsync([responsable.Id], GenresAvis.Affecte, $"Réclamation à traiter : {r.Numero} ({fiche.RaisonSociale})",
                $"Échéance de traitement : {r.Echeance:dd/MM/yyyy HH:mm} (UTC).", Lien(r), r.Entite, user.UserName());
            return Results.Ok(new { id = r.Id, numero = r.Numero });
        });

        // Le responsable désigné (ou le directeur commercial) vise le traitement : la Qualité est avertie.
        g.MapPost("/{id:guid}/traiter", async (Guid id, TraiterInput input, CommercialDbContext db, Perimetre perimetre, ServiceAvis avis, ClaimsPrincipal user) =>
        {
            var r = await perimetre.Reclamations(user).FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (!PeutTraiter(user, r, user.UserId())) return RefusEntite.Refuser("Seul le responsable désigné peut viser le traitement.");
            if (r.Etape != EtapesReclamation.Traitement) return Conflit("Cette réclamation n'est plus à l'étape de traitement.");
            var maintenant = DateTime.UtcNow;
            if (input.VerificationPrevueLe is { } prevue && prevue < DateOnly.FromDateTime(maintenant)) return Conflit("La date de vérification prévue ne peut pas être passée.");
            if (CircuitReclamation.Traiter(r, user.UserId(), input.TypeTraitement, input.TypeTraitementAutre, input.ActionMenee, input.VerificationPrevueLe, maintenant, await Parametres(db)) is { } erreur)
                return Conflit(erreur);
            Tracer(db, r, user, $"Réclamation {r.Numero} : traitement visé, vérification prévue le {r.VerificationPrevueLe:dd/MM/yyyy}.");
            await db.SaveChangesAsync();
            await avis.AvertirDetenteursAsync(Droits.ComReclamationsQualite, GenresAvis.AValider, $"Traitement à vérifier : {r.Numero} ({await Client(db, r)})",
                "Le responsable a visé le traitement.", Lien(r), r.Entite, user.UserName());
            return Results.Ok(new { etape = r.Etape });
        });

        g.MapPost("/{id:guid}/verifier", async (Guid id, VerifierInput input, CommercialDbContext db, Perimetre perimetre, ServiceAvis avis, ClaimsPrincipal user) =>
        {
            var r = await perimetre.Reclamations(user).FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (!user.Peut(Droits.ComReclamationsQualite)) return RefusEntite.Refuser("La vérification revient au service Qualité.");
            var depart = r.Etape;
            if (CircuitReclamation.Verifier(r, user.UserId(), input.Resultat, input.Commentaire, DateTime.UtcNow, await Parametres(db)) is { } erreur) return Conflit(erreur);
            var renvoyee = r.Etape == EtapesReclamation.Traitement && depart == EtapesReclamation.Verification;
            if (renvoyee) Tracer(db, r, user, $"Réclamation {r.Numero} renvoyée en traitement (relance {r.NombreRelances}) : {r.VerificationCommentaire}");
            await db.SaveChangesAsync();
            if (renvoyee && r.ResponsableId is { } responsable)
                await avis.AvertirAsync([responsable], GenresAvis.Affecte, $"Réclamation renvoyée en traitement : {r.Numero} ({await Client(db, r)})",
                    r.VerificationCommentaire ?? "", Lien(r), r.Entite, user.UserName());
            return Results.Ok(new { etape = r.Etape, nombreRelances = r.NombreRelances });
        });

        g.MapPost("/{id:guid}/analyser", async (Guid id, AnalyserInput input, CommercialDbContext db, Perimetre perimetre, ServiceAvis avis, ClaimsPrincipal user) =>
        {
            var r = await perimetre.Reclamations(user).FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (!user.Peut(Droits.ComReclamationsQualite)) return RefusEntite.Refuser("L'analyse revient au service Qualité.");
            if (CircuitReclamation.Analyser(r, user.UserId(), input.Commentaire, input.ActionCorrective, input.FicheProgresNumero, DateTime.UtcNow) is { } erreur) return Conflit(erreur);
            Tracer(db, r, user, $"Réclamation {r.Numero} clôturée.");
            await db.SaveChangesAsync();
            // Clôture : l'auteur et le commercial titulaire du client chez la société.
            var commercial = await db.Conditions.AsNoTracking().Where(c => c.FicheId == r.FicheId && c.Entite == r.Entite).Select(c => c.CommercialId).FirstOrDefaultAsync();
            var destinataires = new List<Guid> { r.EnregistreeParId };
            if (commercial is { } c) destinataires.Add(c);
            await avis.AvertirAsync(destinataires, GenresAvis.Affecte, $"Réclamation clôturée : {r.Numero} ({await Client(db, r)})", "L'analyse est faite, la réclamation est clôturée.",
                Lien(r), r.Entite, user.UserName());
            return Results.Ok(new { etape = r.Etape });
        });

        g.MapPost("/{id:guid}/reaffecter", async (Guid id, ReaffecterInput input, CommercialDbContext db, Perimetre perimetre, ServiceAvis avis, IUtilisateursLookup utilisateurs,
            ClaimsPrincipal user) =>
        {
            var r = await perimetre.Reclamations(user).FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (!user.Peut(Droits.ComReclamationsReaffectation)) return RefusEntite.Refuser("Réservé au directeur commercial.");
            if (r.Etape != EtapesReclamation.Traitement) return Conflit("Seule une réclamation en traitement peut être réaffectée.");
            if (input.ResponsableId is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["responsableId"] = ["Choisissez un responsable."] });
            var service = await db.Services.AsNoTracking().FirstOrDefaultAsync(s => s.Code == (input.ServiceCode ?? r.ServiceCode) && (s.Actif || s.Code == r.ServiceCode));
            if (service is null) return Conflit("Service inconnu ou désactivé.");
            var (responsable, erreurResponsable) = await ResponsableAsync(utilisateurs, service, input.ResponsableId.Value, r.Entite);
            if (responsable is null) return Conflit(erreurResponsable!);
            var ancien = r.ResponsableNom;
            if (CircuitReclamation.Reaffecter(r, service.Code, responsable.Id, responsable.Nom, input.Delai, DateTime.UtcNow, await Parametres(db)) is { } erreur) return Conflit(erreur);
            Tracer(db, r, user, $"Réclamation {r.Numero} réaffectée à {responsable.Nom} ({service.Libelle}), ancien responsable : {ancien}.");
            await db.SaveChangesAsync();
            await avis.AvertirAsync([responsable.Id], GenresAvis.Affecte, $"Réclamation à traiter : {r.Numero} ({await Client(db, r)})",
                $"Nouvelle échéance de traitement : {r.Echeance:dd/MM/yyyy HH:mm} (UTC).", Lien(r), r.Entite, user.UserName());
            return Results.Ok(new { etape = r.Etape, echeance = r.Echeance });
        });
    }

    /// <summary>Le responsable désigné traite sans autre droit ; le directeur commercial (droit de réaffectation) traite aussi.</summary>
    private static bool PeutTraiter(ClaimsPrincipal user, Reclamation r, Guid moi) => r.ResponsableId == moi || user.Peut(Droits.ComReclamationsReaffectation);

    private static string Lien(Reclamation r) => $"/commercial/reclamations/{r.Id}";

    private static IResult Conflit(string message) => Results.Conflict(new { message });

    private static async Task<IReadOnlyDictionary<string, string>> Parametres(CommercialDbContext db) =>
        await db.Parametres.AsNoTracking().ToDictionaryAsync(p => p.Cle, p => p.Valeur);

    private static async Task<string> Client(CommercialDbContext db, Reclamation r) =>
        await db.Fiches.AsNoTracking().Where(f => f.Id == r.FicheId).Select(f => f.RaisonSociale).FirstOrDefaultAsync() ?? "";

    /// <summary>Trace dans la chronologie du client (et de l'affaire liée), écrite au nom de la personne qui agit.</summary>
    private static void Tracer(CommercialDbContext db, Reclamation r, ClaimsPrincipal user, string contenu) =>
        db.Activites.Add(new ActiviteCommerciale { Type = TypesActivite.Note, Contenu = contenu, FicheId = r.FicheId, AffaireId = r.AffaireId, AuteurId = user.UserId(), AuteurNom = user.UserName() });

    /// <summary>
    /// Le responsable doit faire partie des fonctions du service choisi, être actif, et ne pas être limité à l'autre société (il n'y verrait rien).
    /// </summary>
    private static async Task<(UtilisateurFiche? Responsable, string? Erreur)> ResponsableAsync(IUtilisateursLookup utilisateurs, ServiceReclamation service, Guid id, string entite)
    {
        var personne = (await utilisateurs.ParFonctionsAsync(service.Fonctions)).FirstOrDefault(p => p.Id == id);
        if (personne is null) return (null, $"Le responsable doit être une personne active du service {service.Libelle}.");
        var imposee = (await utilisateurs.EntitesImposeesAsync([id])).GetValueOrDefault(id);
        if (imposee is not null && imposee != entite) return (null, $"Ce responsable est limité à {RefusEntite.Libelle(imposee)} : il ne verrait pas cette réclamation.");
        return (personne, null);
    }

    private static object Resume(Reclamation r, string client, DateTime maintenant) => new
    {
        id = r.Id, numero = r.Numero, entite = r.Entite, dateReception = r.DateReception, ficheId = r.FicheId, client, projet = r.Projet, ville = r.Ville,
        natureProduits = r.NatureProduits, natureServices = r.NatureServices, natureAutre = r.NatureAutre,
        etape = r.Etape, serviceCode = r.ServiceCode, responsableId = r.ResponsableId, responsableNom = r.ResponsableNom,
        delai = r.Delai, echeance = r.Echeance, horsDelai = CircuitReclamation.HorsDelai(r, maintenant), nombreRelances = r.NombreRelances, clotureeLe = r.ClotureeLe,
    };

    private static object Detail(Reclamation r, string client, Guid? partenaireId, object? affaire, DateTime maintenant) => new
    {
        id = r.Id, numero = r.Numero, entite = r.Entite, dateReception = r.DateReception, ficheId = r.FicheId, partenaireId, client, affaire,
        projetId = r.ProjetId, pieceType = r.PieceType, pieceId = r.PieceId, projet = r.Projet, ville = r.Ville, description = r.Description,
        support = r.Support, origine = r.Origine, natureProduits = r.NatureProduits, natureServices = r.NatureServices, natureAutre = r.NatureAutre,
        etape = r.Etape, enregistreeParId = r.EnregistreeParId, enregistreeParNom = r.EnregistreeParNom, creeLe = r.CreatedAt,
        serviceCode = r.ServiceCode, responsableId = r.ResponsableId, responsableNom = r.ResponsableNom, delai = r.Delai, echeance = r.Echeance,
        horsDelai = CircuitReclamation.HorsDelai(r, maintenant), escaladeLe = r.EscaladeLe, nombreRelances = r.NombreRelances,
        typeTraitement = r.TypeTraitement, typeTraitementAutre = r.TypeTraitementAutre, actionMenee = r.ActionMenee, traitementViseLe = r.TraitementViseLe,
        verificationPrevueLe = r.VerificationPrevueLe, verificationResultat = r.VerificationResultat, verificationCommentaire = r.VerificationCommentaire, verificationViseeLe = r.VerificationViseeLe,
        analyseCommentaire = r.AnalyseCommentaire, actionCorrective = r.ActionCorrective, ficheProgresNumero = r.FicheProgresNumero, analyseLe = r.AnalyseLe, clotureeLe = r.ClotureeLe,
    };

    public record CreerInput(Guid? FicheId, Guid? PartenaireId, Guid? AffaireId, Guid? ProjetId, string? PieceType, Guid? PieceId, string? Projet, string? Ville, DateOnly? DateReception,
        string? Support, string? Origine, string? Description, List<string>? NatureProduits, List<string>? NatureServices, string? NatureAutre,
        string? ServiceCode, Guid? ResponsableId, string? Delai, string? Entite);

    public record TraiterInput(string? TypeTraitement, string? TypeTraitementAutre, string? ActionMenee, DateOnly? VerificationPrevueLe);

    public record VerifierInput(string? Resultat, string? Commentaire);

    public record AnalyserInput(string? Commentaire, bool? ActionCorrective, string? FicheProgresNumero);

    public record ReaffecterInput(Guid? ResponsableId, string? ServiceCode, string? Delai);
}
