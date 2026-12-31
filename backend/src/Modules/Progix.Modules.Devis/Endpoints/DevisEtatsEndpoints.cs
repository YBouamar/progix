using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Devis.Domain;
using Progix.Modules.Devis.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Endpoints;

public record MotifInput(string? Motif);
public record RelectureInput(bool Valide, string? Remarque);

/// <summary>Cycle de vie du devis : envoi, validation, rejet, nouvelle version.</summary>
/// <summary>Corps de la demande de signature. Le mot de passe n'est plus demandé : le champ reste accepté et ignoré.</summary>
public record SignatureDevisInput(string? MotDePasse = null);

public static class DevisEtatsEndpoints
{
    public const int JoursAvantRelance = 7;

    private static readonly string[] RolesValidation = [Roles.Directeur, Roles.ChefProjet, Roles.ResponsableAdministratif];

    /// <summary>Rejet d'un devis, quel que soit son état : responsable administratif, chef de projet, directeur.</summary>
    private static readonly string[] RolesRejet = [Roles.Directeur, Roles.ChefProjet, Roles.ResponsableAdministratif];

    /// <summary>Relecture interne d'un brouillon, avant l'envoi : validation ou refus motivé par le chef de projet ou le directeur.</summary>
    private static readonly string[] RolesRevue = [Roles.Directeur, Roles.ChefProjet];

    public static bool PeutRevoir(ClaimsPrincipal user) => user.AUnRole(RolesRevue);

    public static bool PeutSigner(ClaimsPrincipal user) => user.AUnRole(RolesValidation);

    /// <summary>
    /// Création et modification d'un devis (contenu, envoi, nouvelle version, import Excel) : tous les rôles du devis sauf l'administrateur,
    /// qui consulte seulement les devis et leur PDF.
    /// </summary>
    public static bool PeutEcrire(ClaimsPrincipal user) => !user.IsInRole(Roles.Administrateur);

    private static DateOnly Aujourdhui => HeureMaroc.Aujourdhui;

    public static string Info(DevisEntete d) => d.Etat switch
    {
        EtatsDevis.Brouillon => d.RevueEtat switch
        {
            RevuesDevis.Validee => $"Non envoyé · validé en interne le {d.RevueLe:dd/MM/yyyy} par {d.RevuePar}",
            RevuesDevis.Refusee => $"Non envoyé · refusé à la relecture le {d.RevueLe:dd/MM/yyyy} par {d.RevuePar}",
            _ => "Non envoyé · relecture à faire",
        },
        EtatsDevis.Envoye => $"Échéance le {d.Echeance:dd/MM/yyyy}",
        EtatsDevis.Expire => $"Expiré le {d.Echeance:dd/MM/yyyy}",
        EtatsDevis.Valide => $"Validé le {d.ValideLe:dd/MM/yyyy} par {d.ValidePar}",
        EtatsDevis.Annule => $"Rejeté le {d.AnnuleLe:dd/MM/yyyy}",
        EtatsDevis.Remplace => $"Remplacé le {d.RemplaceLe:dd/MM/yyyy}",
        _ => "",
    };

    /// <summary>Signalement sur un devis envoyé : expiration proche, ou relance à faire à partir de 7 jours.</summary>
    public static string? Alerte(DevisEntete d)
    {
        if (d.Etat != EtatsDevis.Envoye || d.EnvoyeLe is null) return null;
        var reste = d.Echeance.DayNumber - Aujourdhui.DayNumber;
        if (reste == 0) return "expire aujourd'hui";
        if (reste == 1) return "expire demain";
        return Aujourdhui.DayNumber - HeureMaroc.Jour(d.EnvoyeLe.Value).DayNumber >= JoursAvantRelance ? "à relancer" : null;
    }

    public static object Actions(DevisEntete d, ClaimsPrincipal user, bool derniereVersion, bool ferme = false, bool? parPoutres = null)
    {
        // Projet d'un autre ingénieur : on consulte et on télécharge la trame, on ne fait rien d'autre.
        var ecrit = !ferme && PeutEcrire(user);
        return new
        {
            modifier = d.Etat == EtatsDevis.Brouillon && ecrit,
            // La trame de calcul se télécharge à tout moment ; elle se réimporte seulement dans un brouillon.
            // Projet Poutre : la trame des dalles ne s'applique pas.
            trame = PeutEcrire(user) && !(parPoutres ?? d.ParPoutres),
            envoyer = d.Etat == EtatsDevis.Brouillon && ecrit,
            // Le brouillon peut être marqué envoyé seulement une fois validé en interne.
            envoyerPret = d.Etat == EtatsDevis.Brouillon && d.RevueEtat == RevuesDevis.Validee,
            reviser = !ferme && d.Etat == EtatsDevis.Brouillon && PeutRevoir(user),
            supprimer = SuppressionDevis.Supprimable(d) && ecrit,
            // Dépôt du devis signé et cacheté par le client : après la validation.
            deposerSigne = !ferme && d.Etat == EtatsDevis.Valide && PeutSigner(user),
            valider = !ferme && d.Etat == EtatsDevis.Envoye && user.AUnRole(RolesValidation),
            dupliquer = ecrit,
            rejeter = !ferme && d.Etat is EtatsDevis.Brouillon or EtatsDevis.Envoye or EtatsDevis.Expire or EtatsDevis.Valide && user.AUnRole(RolesRejet),
            nouvelleVersion = derniereVersion && d.Etat is EtatsDevis.Envoye or EtatsDevis.Expire or EtatsDevis.Valide && ecrit,
        };
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/devis/{id:guid}").WithTags("Devis").RequireAuthorization(Policies.Devis);

        // Signature électronique : exigée avant d'imprimer ou d'envoyer le devis. Un brouillon, encore modifiable, ne se signe pas.
        g.MapPost("/signer", async (Guid id, SignatureDevisInput input, DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IFichiersLookup fichiers, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            if (!PeutSigner(user)) return Results.Forbid();
            var d = await db.Devis.Include(x => x.Lignes).Include(x => x.Evenements).FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (d.Etat == EtatsDevis.Brouillon) return DevisEndpoints.Conflit("Un brouillon reste modifiable : marquez le devis comme envoyé avant de le signer.");
            if (d.Jeton is not null) return DevisEndpoints.Conflit("Ce devis est déjà signé.");
            d.SignePar = user.UserName(); d.SigneLe = DateTime.UtcNow;
            d.Jeton = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            Tracer(db, d, user, "Devis signé électroniquement");
            await db.SaveChangesAsync();
            return Results.Ok(await DevisEndpoints.Detail(d, projets, partenaires, user, db, fichiers));
        });

        g.MapPost("/envoyer", async (Guid id, DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IFichiersLookup fichiers, IDemandesPlanning demandes, IIngenieurEtude etude, IEtudesDevis etudes, ILoggerFactory logs, ClaimsPrincipal user) =>
        {
            // Dernier moment où le devis suit l'ingénieur d'étude du projet : envoyé, il garde le sien.
            if (await db.Devis.AsNoTracking().Where(x => x.Id == id && x.Etat == EtatsDevis.Brouillon).Select(x => (Guid?)x.ProjetId).FirstOrDefaultAsync() is Guid pid && PeutEcrire(user))
                await SuivreAsync(pid, etude, etudes, user);
            var typeProjet = await db.Devis.AsNoTracking().Where(x => x.Id == id).Select(x => (Guid?)x.ProjetId).FirstOrDefaultAsync() is Guid idProjet
                ? (await projets.ProjetAsync(idProjet))?.TypeOuvrage : null;
            return await Transition(id, db, projets, partenaires, fichiers, user, d =>
            {
                if (!PeutEcrire(user)) return "Votre rôle permet de consulter les devis, pas de les envoyer.";
                if (d.Etat != EtatsDevis.Brouillon) return "Seul un brouillon peut être envoyé.";
                if (ValidationDevis.RefusEnvoi(d) is { } relecture) return relecture;
                if (typeProjet is not null && d.ParPoutres != (typeProjet == TypesOuvrage.PoutrePostTension))
                    return "Le type d'ouvrage du projet a changé : enregistrez le brouillon avant de l'envoyer.";
                if (d.ParPoutres && SaisiePoutres.RefusComplet(d.Lignes.OrderBy(l => l.Ordre).Select(l => (l.Reference, l.Emplacement, (IReadOnlyList<PoutreLigne>)l.Poutres))) is { } incomplet)
                    return incomplet;
                if (!d.ParPoutres && d.Lignes.FirstOrDefault(l => l.Surface <= 0) is { } sansSurface)
                    return $"La dalle {NomDalle.Citer(sansSurface.Reference, sansSurface.Emplacement)} n'a pas de surface : renseignez-la ou importez ses fichiers ADAPT avant l'envoi.";
                if (d.Echeances.Sum(e => e.Pourcentage) != 100) return "Le total des modalités de paiement doit faire 100 % avant l'envoi.";
                if (d.Echeance < Aujourdhui) return "L'échéance du devis est déjà passée : corrigez la date ou la durée de validité.";
                d.Etat = EtatsDevis.Envoye;
                d.EnvoyeLe = DateTime.UtcNow;
                Tracer(db, d, user, $"Devis envoyé, échéance le {d.Echeance:dd/MM/yyyy}");
                return null;
            }, async d =>
            {
                // Le devis est envoyé quoi qu'il arrive : la demande du planning peut encore se marquer envoyée à la main.
                try { await demandes.DevisEnvoyeAsync(d.ProjetId, user.UserName()); }
                catch (Exception ex) { logs.CreateLogger("Planning").LogWarning(ex, "Demande du projet {Projet} non marquée envoyée", d.ProjetId); }
            });
        });

        // Relecture interne du brouillon : validation, ou refus avec une remarque qui dit pourquoi. Le brouillon refusé reste modifiable.
        g.MapPost("/relecture", (Guid id, RelectureInput input, DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IFichiersLookup fichiers, ClaimsPrincipal user) =>
            Transition(id, db, projets, partenaires, fichiers, user, d =>
            {
                if (!PeutRevoir(user)) return "Seul le chef de projet ou le directeur valide ou refuse un brouillon.";
                if (ValidationDevis.Reviser(d, input.Valide, input.Remarque, user.UserName(), DateTime.UtcNow) is { } refus) return refus;
                Tracer(db, d, user, input.Valide ? "Brouillon validé en interne" : $"Brouillon refusé à la relecture. Remarque : {d.RevueRemarque}");
                return null;
            }));

        g.MapPost("/valider", async (Guid id, DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IFichiersLookup fichiers, IProjetsStatut statut, ControleEcarts ecarts, ClaimsPrincipal user) =>
        {
            // Projet lancé : une variante se valide même si un devis l'est déjà, il est alors remplacé.
            var projetId = await db.Devis.AsNoTracking().Where(x => x.Id == id).Select(x => (Guid?)x.ProjetId).FirstOrDefaultAsync();
            var lance = projetId is Guid pid && (await projets.ProjetAsync(pid))?.Lance == true;
            return await Transition(id, db, projets, partenaires, fichiers, user, d =>
            {
                if (!user.AUnRole(RolesValidation)) return "Vous n'avez pas le droit de valider un devis.";
                if (d.Etat == EtatsDevis.Expire) return "Ce devis est expiré : créez une nouvelle version.";
                if (d.Etat != EtatsDevis.Envoye) return "Seul un devis envoyé peut être validé.";
                // Un seul devis validé par projet ; les autres devis ouverts du projet sont annulés avec lui.
                var autres = db.Devis.Include(x => x.Evenements).Where(x => x.ProjetId == d.ProjetId && x.Id != d.Id).ToList();
                if (ValidationDevis.Refus(d, autres, lance) is { } refus) return refus;
                d.Etat = EtatsDevis.Valide;
                d.ValideLe = DateTime.UtcNow;
                d.ValidePar = user.UserName();
                foreach (var r in ValidationDevis.ARemplacer(d, autres, lance))
                {
                    r.Etat = EtatsDevis.Remplace; r.RemplaceLe = DateTime.UtcNow; r.UpdatedAt = DateTime.UtcNow;
                    Tracer(db, r, user, $"Remplacé par la variante {d.Numero} (version {d.Version}), validée par le client alors que le projet est lancé");
                }
                var annules = ValidationDevis.AAnnuler(d, autres);
                foreach (var a in annules)
                {
                    a.Etat = EtatsDevis.Annule; a.AnnuleLe = DateTime.UtcNow; a.AnnuleMotif = ValidationDevis.MotifAnnulation(d); a.UpdatedAt = DateTime.UtcNow;
                    Tracer(db, a, user, $"Devis annulé. Motif : {a.AnnuleMotif}");
                }
                Tracer(db, d, user, annules.Count == 0 ? "Devis validé" : $"Devis validé ; {annules.Count} autre(s) devis du projet annulé(s)");
                return null;
            }, async d => { await statut.PasserEnEtudeAsync(d.ProjetId); await ReleverEcartsAsync(ecarts, d.ProjetId); });
        });

        g.MapPost("/annuler", (Guid id, MotifInput input, DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IFichiersLookup fichiers, IProjetsStatut statut, ControleEcarts ecarts, ClaimsPrincipal user) =>
            Transition(id, db, projets, partenaires, fichiers, user, d =>
            {
                if (!user.AUnRole(RolesRejet)) return "Un devis ne peut être rejeté que par le responsable administratif, le chef de projet ou le directeur.";
                if (d.Etat is not (EtatsDevis.Brouillon or EtatsDevis.Envoye or EtatsDevis.Expire or EtatsDevis.Valide)) return "Ce devis ne peut plus être rejeté.";
                if (string.IsNullOrWhiteSpace(input.Motif)) return "Le motif est obligatoire.";
                d.Etat = EtatsDevis.Annule;
                d.AnnuleLe = DateTime.UtcNow;
                d.AnnuleMotif = input.Motif.Trim();
                Tracer(db, d, user, $"Devis rejeté. Motif : {d.AnnuleMotif}");
                return null;
            }, async d =>
            {
                // Sans aucun devis validé, le projet n'est plus en étude.
                if (!await db.Devis.AnyAsync(x => x.ProjetId == d.ProjetId && x.Etat == EtatsDevis.Valide)) await statut.RevenirCreeAsync(d.ProjetId);
                await ReleverEcartsAsync(ecarts, d.ProjetId);
            }));

        // Duplication : copie d'un devis, quel que soit son état, en brouillon sous un nouveau numéro (variante du même projet).
        g.MapPost("/dupliquer", async (Guid id, DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IFichiersLookup fichiers, IIngenieurEtude etude, ClaimsPrincipal user) =>
        {
            if (!PeutEcrire(user)) return Results.Forbid();
            var d = await db.Devis.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            var projet = await projets.ProjetAsync(d.ProjetId, avecDalles: true);
            if (projet is null) return Results.NotFound();
            if (projet.Supprime) return DevisEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (projet.Dalles.Count == 0) return DevisEndpoints.Conflit("Le projet n'a plus de dalle : rien à chiffrer.");

            await using var tx = await db.Database.BeginTransactionAsync();
            var jour = Aujourdhui;
            var prm = await db.ParametresAsync();
            var ingenieur = await etude.ActuelAsync(projet.Id, premierDevis: false, user.UserId(), user.UserName());
            var n = new DevisEntete
            {
                Entite = d.Entite, Numero = $"DEV-{await db.NumeroSuivantAsync($"devis:{d.Entite}:{jour.Year}"):00000}-{jour.Year}", Version = 1, ProjetId = d.ProjetId, DateDevis = jour,
                DureeValidite = d.DureeValidite, CommercialId = projet.CommercialId, CommercialNom = projet.CommercialNom, IngenieurId = ingenieur?.Id, IngenieurNom = ingenieur?.Nom,
                RemiseMotif = d.RemiseMotif, RatioPassifSaisi = d.RatioPassifSaisi, ModalitesContrat = d.ModalitesContrat, CreePar = user.UserName(),
                ParPoutres = DevisEndpoints.EstPoutre(projet),
                Variante = d.Variante is { Length: > 0 } v ? $"{v} (copie)" : $"Copie de {d.Numero}",
                Echeances = d.Echeances.Select(e => new Echeance { Label = e.Label, Pourcentage = e.Pourcentage, Retenue = e.Retenue }).ToList(),
                Evenements = [new EvenementDevis { Quoi = $"Dupliqué à partir du devis {d.Numero}, version {d.Version}", Qui = user.UserName() }],
                // Dalles et surfaces à jour du projet ; ratios et systèmes repris du devis copié.
                Lignes = projet.Dalles.Select((dalle, i) =>
                {
                    var ancienne = d.Lignes.FirstOrDefault(l => l.DalleId == dalle.Id);
                    return new LigneDevis
                    {
                        DalleId = dalle.Id, Ordre = i, Reference = dalle.Reference, Emplacement = dalle.Emplacement, Surface = dalle.Surface,
                        RatioActif = ancienne?.RatioActif ?? 0, RatioPassif = ancienne?.RatioPassif ?? 0, RatioPassifMoyen = ancienne?.RatioPassifMoyen, EtageCommun = ancienne?.EtageCommun ?? true,
                        RemiseM2 = ancienne?.RemiseM2 ?? 0,
                        Systemes = (ancienne?.Systemes ?? []).Select(s => new SystemeLigne { Torons = s.Torons, Ancrages = s.Ancrages, Gaine = s.Gaine }).ToList(),
                        Poutres = Poutres.Copier(ancienne?.Poutres ?? []),
                    };
                }).ToList(),
            };
            Calcul.Recalculer(n, prm.Forfaits, await DevisEndpoints.Exonere(projet, partenaires), projet.ForfaitImpose, prm.CoefficientPoutre);
            ReprendreRemises(n, user);
            db.Devis.Add(n);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Ok(await DevisEndpoints.Detail(n, projets, partenaires, user, db, fichiers));
        });

        // Nouvelle version : copie en brouillon avec les dalles et surfaces à jour du projet ; l'ancienne version est remplacée.
        g.MapPost("/nouvelle-version", async (Guid id, DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IFichiersLookup fichiers, ControleEcarts ecarts, IIngenieurEtude etude, ClaimsPrincipal user) =>
        {
            if (!PeutEcrire(user)) return Results.Forbid();
            var d = await db.Devis.Include(x => x.Lignes).Include(x => x.Evenements).FirstOrDefaultAsync(x => x.Id == id);
            if (d is null) return Results.NotFound();
            if (d.Etat is not (EtatsDevis.Envoye or EtatsDevis.Expire or EtatsDevis.Valide))
                return DevisEndpoints.Conflit("Une nouvelle version se crée à partir d'un devis envoyé, expiré ou validé.");
            if (await db.Devis.AnyAsync(x => x.Entite == d.Entite && x.Numero == d.Numero && x.Version > d.Version))
                return DevisEndpoints.Conflit("Une version plus récente de ce devis existe déjà.");
            var projet = await projets.ProjetAsync(d.ProjetId, avecDalles: true);
            if (projet is null) return Results.NotFound();
            if (projet.Supprime) return DevisEndpoints.Conflit("Un projet supprimé est en lecture seule.");

            var ingenieur = await etude.ActuelAsync(projet.Id, premierDevis: false, user.UserId(), user.UserName());
            var n = new DevisEntete
            {
                Numero = d.Numero, Entite = d.Entite, Version = d.Version + 1, ProjetId = d.ProjetId, DateDevis = Aujourdhui, DureeValidite = d.DureeValidite,
                CommercialId = projet.CommercialId, CommercialNom = projet.CommercialNom, IngenieurId = ingenieur?.Id, IngenieurNom = ingenieur?.Nom, RemiseMotif = d.RemiseMotif, RatioPassifSaisi = d.RatioPassifSaisi,
                Echeances = d.Echeances.Select(e => new Echeance { Label = e.Label, Pourcentage = e.Pourcentage, Retenue = e.Retenue }).ToList(),
                ModalitesContrat = d.ModalitesContrat, CreePar = user.UserName(), ParPoutres = DevisEndpoints.EstPoutre(projet),
                Evenements = [new EvenementDevis { Quoi = $"Version {d.Version + 1} créée à partir de la version {d.Version}", Qui = user.UserName() }],
                Lignes = projet.Dalles.Select((dalle, i) =>
                {
                    var ancienne = d.Lignes.FirstOrDefault(l => l.DalleId == dalle.Id);
                    return new LigneDevis
                    {
                        DalleId = dalle.Id, Ordre = i, Reference = dalle.Reference, Emplacement = dalle.Emplacement, Surface = dalle.Surface,
                        RatioActif = ancienne?.RatioActif ?? 0, RatioPassif = ancienne?.RatioPassif ?? 0, RatioPassifMoyen = ancienne?.RatioPassifMoyen, EtageCommun = ancienne?.EtageCommun ?? true,
                        RemiseM2 = ancienne?.RemiseM2 ?? 0,
                        Systemes = (ancienne?.Systemes ?? []).Select(s => new SystemeLigne { Torons = s.Torons, Ancrages = s.Ancrages, Gaine = s.Gaine }).ToList(),
                        Poutres = Poutres.Copier(ancienne?.Poutres ?? []),
                    };
                }).ToList(),
            };
            var prm = await db.ParametresAsync();
            Calcul.Recalculer(n, prm.Forfaits, await DevisEndpoints.Exonere(projet, partenaires), projet.ForfaitImpose, prm.CoefficientPoutre);
            ReprendreRemises(n, user);
            d.Etat = EtatsDevis.Remplace;
            d.RemplaceLe = DateTime.UtcNow;
            Tracer(db, d, user, $"Remplacé par la version {n.Version}");
            db.Devis.Add(n);
            await db.SaveChangesAsync();
            // La version validée est remplacée : la comparaison suit le devis validé qui reste, ou s'arrête.
            await ReleverEcartsAsync(ecarts, n.ProjetId);
            return Results.Ok(await DevisEndpoints.Detail(n, projets, partenaires, user, db, fichiers));
        });
    }

    /// <summary>
    /// Remises d'une copie ou d'une nouvelle version : reprises dalle par dalle (celles d'un devis à l'ancien calcul aussi, qui passe ainsi au nouveau),
    /// ramenées au prix de la dalle s'il a baissé ; une dalle ajoutée depuis n'en a pas. Sans aucune remise, le motif tombe.
    /// </summary>
    private static void ReprendreRemises(DevisEntete n, ClaimsPrincipal user)
    {
        if (Remises.Journal(Remises.Ramener(n)) is { } journal) n.Evenements.Add(new EvenementDevis { Quoi = journal, Qui = user.UserName() });
        if (n.Lignes.All(l => l.RemiseM2 <= 0)) n.RemiseMotif = null;
    }

    /// <summary>Reprend l'ingénieur d'étude du projet sur ses devis en brouillon.</summary>
    private static async Task SuivreAsync(Guid projetId, IIngenieurEtude etude, IEtudesDevis etudes, ClaimsPrincipal user)
    {
        var ingenieur = await etude.ActuelAsync(projetId, premierDevis: false, user.UserId(), user.UserName());
        await etudes.SuivreIngenieurAsync(projetId, ingenieur?.Id, ingenieur?.Nom, user.UserName());
    }

    // Ajout explicite au contexte : la clé étant déjà renseignée, un simple ajout à la collection serait pris pour une modification.
    private static void Tracer(DevisDbContext db, DevisEntete d, ClaimsPrincipal user, string quoi) =>
        db.Evenements.Add(new EvenementDevis { DevisId = d.Id, Quoi = quoi, Qui = user.UserName() });

    /// <summary>Relève les écarts devis / exécution après un changement de devis validé. Un échec du relevé ne bloque jamais le devis : il se refait à la prochaine lecture.</summary>
    private static async Task ReleverEcartsAsync(ControleEcarts ecarts, Guid projetId)
    {
        try { await ecarts.SynchroniserAsync(projetId); }
        catch { /* relevé repris à la prochaine lecture de la comparaison */ }
    }

    private static async Task<IResult> Transition(Guid id, DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IFichiersLookup fichiers,
        ClaimsPrincipal user, Func<DevisEntete, string?> appliquer, Func<DevisEntete, Task>? apres = null)
    {
        await db.ExpirerAsync();
        var d = await db.Devis.Include(x => x.Lignes).Include(x => x.Evenements).FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return Results.NotFound();
        var refus = appliquer(d);
        if (refus is not null) return DevisEndpoints.Conflit(refus);
        d.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        if (apres is not null) await apres(d);
        return Results.Ok(await DevisEndpoints.Detail(d, projets, partenaires, user, db, fichiers));
    }
}
