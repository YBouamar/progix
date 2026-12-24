using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Progix.Modules.Messagerie.Domain;
using Progix.Modules.Messagerie.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Messagerie.Endpoints;

/// <param name="Cle">Identifiant d'envoi donné par l'appareil : le même envoi répété rend le même message.</param>
/// <param name="DepotId">Dépôt de fichiers préparé avant l'envoi, facultatif.</param>
public record MessageInput(string? Texte, Guid? Cle, Guid? DepotId);

/// <param name="ParticipantIds">Autres personnes du groupe, sans le créateur.</param>
public record GroupeInput(string? Nom, List<Guid>? ParticipantIds, Guid? Cle);
public record NomGroupeInput(string? Nom);
public record ArriveesInput(List<Guid>? Ids);
public record SourdineInput(bool Active);

/// <param name="Jusqua">Numéro du dernier message affiché : un message arrivé entre-temps reste non lu.</param>
public record LectureConversationInput(long Jusqua);

/// <summary>
/// Messagerie entre utilisateurs (décidée le 2026-12-24), ouverte à toute personne connectée. Toute lecture part de
/// <see cref="MessagerieDbContext.Visibles"/> ou de <see cref="MessagerieDbContext.MessagesVisibles"/> : pour qui n'est pas participant,
/// directeur et administrateur compris, la conversation n'existe pas (404).
/// </summary>
public static class ConversationsEndpoints
{
    private const int PageMax = 100;
    private const string CompteFerme = "Ce compte est désactivé : on ne peut plus lui écrire.";

    private static IResult Conflit(string message) => Results.Conflict(new { message });
    private static IResult Interdit(string message) => Results.Json(new { message }, statusCode: StatusCodes.Status403Forbidden);
    private static IResult Erreur(string champ, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [champ] = [message] }, detail: message);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/conversations").WithTags("Messagerie").RequireAuthorization();

        g.MapGet("/", async (Contexte c) => Results.Ok(await VuesMessagerie.ListeAsync(c.Db, await c.ActifsAsync(), c.Moi)));

        g.MapGet("/personnes", async (Contexte c) =>
            Results.Ok((await c.ActifsAsync()).Values.Where(u => u.Id != c.Moi).OrderBy(u => u.Nom).Select(u => new { id = u.Id, nom = u.Nom, fonction = u.Fonction })));

        // Pastille du menu : sans les groupes en sourdine, comme la cloche.
        g.MapGet("/non-lus", async (Contexte c) =>
            Results.Ok(new { messages = await c.Db.NonLus(c.Moi).CountAsync(m => !m.Conversation!.Participants.Any(p => p.UserId == c.Moi && p.Sourdine)) }));

        // Fichiers d'un message en préparation : ils se déposent ici avant l'envoi. Les préparations abandonnées s'effacent au passage.
        g.MapPost("/depots", async (Contexte c, IFichiersContenu contenu) =>
        {
            var limite = DateTime.UtcNow - DepotFichiers.Conservation;
            foreach (var ancien in await c.Db.Depots.Where(x => x.CreatedAt < limite).OrderBy(x => x.CreatedAt).Take(5).ToListAsync())
            {
                // Le dépôt d'abord : une fois retiré, aucun message ne peut plus prendre ses fichiers.
                if (await c.Db.Depots.Where(x => x.Id == ancien.Id).ExecuteDeleteAsync() == 1) await contenu.EffacerAsync(ContextesReserves.Messagerie, ancien.Id);
            }
            c.Db.ChangeTracker.Clear();
            var d = new DepotFichiers { AuteurId = c.Moi };
            c.Db.Depots.Add(d);
            await c.Db.SaveChangesAsync();
            return Results.Ok(new { id = d.Id });
        });

        // Conversation à deux, désignée par l'autre personne : elle n'existe en base qu'au premier message.
        g.MapGet("/directes/{userId:guid}", async (Guid userId, Contexte c) =>
        {
            var paire = Conversation.CleDePaire(c.Moi, userId);
            var id = await c.Db.Visibles(c.Moi).Where(x => x.Paire == paire).Select(x => (Guid?)x.Id).FirstOrDefaultAsync();
            var personne = userId == c.Moi ? null : (await c.ActifsAsync()).GetValueOrDefault(userId);
            return id is null && personne is null ? Results.NotFound()
                : Results.Ok(new { conversationId = id, personne = personne is null ? null : new { id = personne.Id, nom = personne.Nom, fonction = personne.Fonction } });
        });

        g.MapPost("/directes/{userId:guid}/messages", async (Guid userId, MessageInput input, Contexte c) =>
        {
            if (userId == c.Moi) return Conflit("On ne s'écrit pas à soi-même.");
            var actifs = await c.ActifsAsync();
            var paire = Conversation.CleDePaire(c.Moi, userId);
            if (!actifs.TryGetValue(userId, out var autre))
                return await c.Db.Visibles(c.Moi).AnyAsync(x => x.Paire == paire) ? Conflit(CompteFerme) : Results.NotFound();
            return await c.EnvoyerAsync(input, () => c.Db.ConversationADeuxAsync((c.Moi, c.Nom), (autre.Id, autre.Nom)));
        });

        g.MapPost("/", async (GroupeInput input, Contexte c) =>
        {
            var nom = c.Texte(input.Nom);
            if (RefusNom(nom) is { } refus) return refus;
            var cle = input.Cle ?? Guid.NewGuid();
            Task<Guid> Existant() => c.Db.Visibles(c.Moi).Where(x => x.CreateurId == c.Moi && x.CleCreation == cle).Select(x => x.Id).FirstOrDefaultAsync();
            if (await Existant() is var deja && deja != Guid.Empty) return Results.Ok(await c.DetailAsync(deja));
            var actifs = await c.ActifsAsync();
            var autres = (input.ParticipantIds ?? []).Where(p => p != c.Moi).Distinct().ToList();
            if (autres.Any(a => !actifs.ContainsKey(a))) return Erreur("participantIds", "Personne introuvable ou inactive.");
            if (autres.Count + 1 < Conversation.GroupeMin) return Erreur("participantIds", "Un groupe réunit au moins trois personnes, vous compris.");
            var conversation = new Conversation { Nom = nom, CreateurId = c.Moi, GerantId = c.Moi, CleCreation = cle };
            conversation.Participants.Add(new Participant { UserId = c.Moi, UserNom = c.Nom });
            foreach (var a in autres) conversation.Participants.Add(new Participant { UserId = a, UserNom = actifs[a].Nom });
            c.Db.Conversations.Add(conversation);
            c.Inscrire(conversation, $"{c.Nom} a créé le groupe «\u00a0{nom}\u00a0».");
            try { await c.Db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Le même envoi, arrivé en double au même instant.
                c.Db.ChangeTracker.Clear();
                return await c.DetailAsync(await Existant()) is { } vue ? Results.Ok(vue) : Conflit("Ce groupe a déjà été créé.");
            }
            await c.AnnoncerAsync(conversation.Id, conversation.Participants.Select(p => p.UserId));
            return Results.Created($"/api/conversations/{conversation.Id}", await c.DetailAsync(conversation.Id));
        });

        g.MapGet("/{id:guid}", async (Guid id, Contexte c) => await c.DetailAsync(id) is { } vue ? Results.Ok(vue) : Results.NotFound());

        // Une page du fil : la plus récente, celle d'avant un message (« avant »), ou les nouveautés (« apres »). Avec « apres », « depuis » donne
        // le plus ancien message affiché : les messages supprimés depuis sont rendus par leur numéro.
        g.MapGet("/{id:guid}/messages", async (Guid id, Contexte c, IFichiersLookup fichiers, long? avant, long? apres, long? depuis, int taille = 50) =>
        {
            var lectures = await c.Db.Visibles(c.Moi).AsNoTracking().Where(x => x.Id == id)
                .Select(x => new { x.Paire, Participants = x.Participants.Select(p => new { p.UserId, p.LuNumero }).ToList() }).FirstOrDefaultAsync();
            if (lectures is null) return Results.NotFound();
            taille = Math.Clamp(taille, 1, PageMax);
            var fil = c.Db.MessagesVisibles(c.Moi).AsNoTracking().Where(m => m.ConversationId == id);
            var page = apres is { } a ? await fil.Where(m => m.Numero > a).OrderBy(m => m.Numero).Take(taille + 1).ToListAsync()
                : await fil.Where(m => avant == null || m.Numero < avant).OrderByDescending(m => m.Numero).Take(taille + 1).ToListAsync();
            var suite = page.Count > taille;
            if (suite) page.RemoveAt(taille);
            return Results.Ok(new
            {
                items = await VuesMessagerie.MessagesAsync(page, fichiers, c.Moi), suite,
                supprimes = apres is { } n && depuis is { } du ? await fil.Where(m => m.Numero >= du && m.Numero <= n && m.SupprimeLe != null).Select(m => m.Numero).ToListAsync() : [],
                luNumero = lectures.Participants.First(p => p.UserId == c.Moi).LuNumero,
                // À deux seulement : jusqu'où l'autre a lu, pour « Vu ».
                vuNumero = lectures.Paire is null ? null : lectures.Participants.Where(p => p.UserId != c.Moi).Select(p => (long?)p.LuNumero).FirstOrDefault(),
            });
        });

        g.MapPost("/{id:guid}/messages", async (Guid id, MessageInput input, Contexte c) =>
            await c.Db.Visibles(c.Moi).AnyAsync(x => x.Id == id) ? await c.EnvoyerAsync(input, () => Task.FromResult(id)) : Results.NotFound());

        g.MapDelete("/{id:guid}/messages/{mid:guid}", async (Guid id, Guid mid, Contexte c, IFichiersLookup fichiers, IFichiersContenu contenu) =>
        {
            await using var tx = await c.Db.Database.BeginTransactionAsync();
            await c.Db.VerrouillerAsync(id);
            var m = await c.Db.MessagesVisibles(c.Moi).FirstOrDefaultAsync(x => x.Id == mid && x.ConversationId == id);
            if (m is null) return Results.NotFound();
            if (m.Evenement || m.AuteurId != c.Moi) return Interdit("Vous ne supprimez que vos propres messages.");
            if (m.SupprimeLe is null)
            {
                m.Effacer();
                await c.Db.SaveChangesAsync();
            }
            var personnes = await c.Db.Participants.Where(p => p.ConversationId == id).Select(p => p.UserId).ToListAsync();
            await tx.CommitAsync();
            await c.AnnoncerAsync(id, personnes);
            // Rejouable : une suppression interrompue ici se termine en la redemandant. Les fichiers sont déjà inaccessibles.
            await contenu.EffacerAsync(ContextesReserves.Messagerie, mid);
            return Results.Ok((await VuesMessagerie.MessagesAsync([m], fichiers, c.Moi))[0]);
        });

        g.MapPost("/{id:guid}/lue", async (Guid id, LectureConversationInput input, Contexte c) =>
        {
            var c1 = await c.Db.Visibles(c.Moi).AsNoTracking().Include(x => x.Participants).FirstOrDefaultAsync(x => x.Id == id);
            if (c1 is null) return Results.NotFound();
            var jusqua = Math.Min(input.Jusqua, c1.DernierNumero);
            // Une lecture ne recule jamais, même si deux fenêtres répondent dans le désordre.
            var avance = await c.Db.Participants.Where(p => p.ConversationId == id && p.UserId == c.Moi && p.LuNumero < jusqua)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.LuNumero, jusqua));
            // À deux, l'autre voit « Vu » ; dans un groupe, seules les autres fenêtres de la personne suivent.
            if (avance > 0) await c.AnnoncerAsync(id, c1.EstGroupe ? [c.Moi] : c1.Participants.Select(p => p.UserId), "type:LectureConversation");
            return Results.NoContent();
        });

        g.MapPut("/{id:guid}/sourdine", async (Guid id, SourdineInput input, Contexte c) =>
        {
            var groupe = await c.Db.Visibles(c.Moi).Where(x => x.Id == id).Select(x => (bool?)(x.Paire == null)).FirstOrDefaultAsync();
            if (groupe is null) return Results.NotFound();
            if (groupe == false) return Conflit("Seul un groupe se met en sourdine.");
            await c.Db.Participants.Where(p => p.ConversationId == id && p.UserId == c.Moi).ExecuteUpdateAsync(s => s.SetProperty(p => p.Sourdine, input.Active));
            await c.AnnoncerAsync(id, [c.Moi], "type:LectureConversation");
            return Results.Ok(await c.DetailAsync(id));
        });

        g.MapPut("/{id:guid}/nom", (Guid id, NomGroupeInput input, Contexte c) => c.GererAsync(id, (x, _) =>
        {
            var nom = c.Texte(input.Nom);
            if (RefusNom(nom) is { } refus) return refus;
            if (nom == x.Nom) return null;
            x.Nom = nom;
            c.Inscrire(x, $"{c.Nom} a nommé le groupe «\u00a0{nom}\u00a0».");
            return null;
        }));

        g.MapPost("/{id:guid}/participants", (Guid id, ArriveesInput input, Contexte c) => c.GererAsync(id, (x, actifs) =>
        {
            var nouveaux = (input.Ids ?? []).Distinct().Where(i => x.Participants.All(p => p.UserId != i)).ToList();
            if (nouveaux.Any(i => !actifs.ContainsKey(i))) return Erreur("ids", "Personne introuvable ou inactive.");
            if (nouveaux.Count == 0) return null;
            // La personne lit à partir de la ligne qui annonce son arrivée.
            foreach (var i in nouveaux)
                c.Db.Participants.Add(new Participant { ConversationId = id, UserId = i, UserNom = actifs[i].Nom, DepuisNumero = x.DernierNumero, LuNumero = x.DernierNumero });
            c.Inscrire(x, $"{c.Nom} a ajouté {string.Join(", ", nouveaux.Select(i => actifs[i].Nom))}.");
            return null;
        }));

        g.MapDelete("/{id:guid}/participants/{userId:guid}", (Guid id, Guid userId, Contexte c) => c.GererAsync(id, (x, _) =>
        {
            if (userId == c.Moi) return Conflit("Pour partir vous-même, quittez le groupe.");
            if (x.Participants.FirstOrDefault(p => p.UserId == userId) is not { } p) return null;
            x.Participants.Remove(p);
            x.RemplacerGerant(new HashSet<Guid> { c.Moi });
            c.Inscrire(x, $"{c.Nom} a retiré {p.UserNom}.");
            return null;
        }));

        g.MapPost("/{id:guid}/quitter", (Guid id, Contexte c) => c.AgirAsync(id, (x, actifs) =>
        {
            if (!x.EstGroupe) return Conflit("Une conversation à deux ne se quitte pas.");
            var gerait = x.GerantId;
            x.Participants.RemoveAll(p => p.UserId == c.Moi);
            x.RemplacerGerant(actifs.Keys.ToHashSet());
            var suivant = x.GerantId == gerait ? null : x.Participants.FirstOrDefault(p => p.UserId == x.GerantId);
            c.Inscrire(x, $"{c.Nom} a quitté le groupe.{(suivant is null ? "" : $" {suivant.UserNom} le gère désormais.")}");
            return null;
        }));
    }

    private static IResult? RefusNom(string nom) =>
        nom.Length == 0 ? Erreur("nom", "Donnez un nom au groupe.") : nom.Length > Conversation.NomMax ? Erreur("nom", $"Au plus {Conversation.NomMax} caractères.") : null;

    /// <summary>Ce qu'il faut pour agir dans une conversation : verrou, relecture si la personne en est, annonce aux seuls participants.</summary>
    internal sealed record Contexte(MessagerieDbContext Db, IUtilisateursLookup Users, IFichiersLookup Fichiers, BusChangements Bus, ClaimsPrincipal User, string? Fenetre)
    {
        private IReadOnlyDictionary<Guid, UtilisateurActif>? _actifs;

        public Guid Moi { get; } = User.UserId();
        public string Nom => User.UserName();

        /// <summary>Liaison des paramètres des routes : tout vient des services et de la requête.</summary>
        public static ValueTask<Contexte?> BindAsync(HttpContext http)
        {
            T S<T>() where T : notnull => (T)http.RequestServices.GetService(typeof(T))!;
            return ValueTask.FromResult<Contexte?>(new(S<MessagerieDbContext>(), S<IUtilisateursLookup>(), S<IFichiersLookup>(), S<BusChangements>(), http.User, http.Request.Headers["X-Progix-Fenetre"].FirstOrDefault()));
        }

        /// <summary>Comptes actifs, lus une fois par requête.</summary>
        public async Task<IReadOnlyDictionary<Guid, UtilisateurActif>> ActifsAsync() => _actifs ??= (await Users.ActifsAsync()).ToDictionary(u => u.Id);

        /// <summary>Texte saisi, sans le caractère nul que la base refuse.</summary>
        public string Texte(string? s) => s?.Replace("\0", "").Trim() ?? "";

        public async Task<object?> DetailAsync(Guid id) => await VuesMessagerie.DetailAsync(id, Db, await ActifsAsync(), Moi);

        /// <summary>Prévient en direct ces seules personnes, comptes désactivés exclus. L'identifiant suffit : ni nom, ni texte.</summary>
        public async Task AnnoncerAsync(Guid id, IEnumerable<Guid> personnes, string type = "type:Conversation")
        {
            var actifs = await ActifsAsync();
            Bus.Publier(new Changement([type, $"Conversation:{id}"], Moi.ToString(), Fenetre) { Destinataires = personnes.Where(actifs.ContainsKey).ToHashSet() });
        }

        /// <summary>Ajoute une ligne d'événement au fil (création, arrivée, départ, nouveau nom).</summary>
        public void Inscrire(Conversation c, string texte) => Db.Messages.Add(new Message
        {
            ConversationId = c.Id, Numero = ++c.DernierNumero, Evenement = true, AuteurId = Moi, AuteurNom = Nom,
            Texte = texte.Length > Message.TexteMax ? texte[..Message.TexteMax] : texte,
        });

        /// <summary>Envoi d'un message, dans la conversation donnée ou créée par <paramref name="conversation"/> au sein de la transaction.</summary>
        public async Task<IResult> EnvoyerAsync(MessageInput input, Func<Task<Guid>> conversation)
        {
            var texte = Texte(input.Texte);
            if (texte.Length > Message.TexteMax) return Erreur("texte", $"Un message ne dépasse pas {Message.TexteMax} caractères.");
            var cle = input.Cle ?? Guid.NewGuid();
            var actifs = await ActifsAsync();

            await using var tx = await Db.Database.BeginTransactionAsync();
            var id = await conversation();
            await Db.VerrouillerAsync(id);
            var c = await Db.Visibles(Moi).Include(x => x.Participants).FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            // Le même envoi, répété après une coupure ou un double clic : le verrou l'a fait attendre le premier.
            if (await Db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.AuteurId == Moi && m.Cle == cle) is { } deja)
            {
                if (deja.ConversationId != id || !await Db.MessagesVisibles(Moi).AnyAsync(m => m.Id == deja.Id)) return Conflit("Cet envoi a déjà servi : écrivez de nouveau votre message.");
                return Results.Ok(await ReponseAsync(deja));
            }
            if (!c.EstGroupe && c.Participants.Any(p => !actifs.ContainsKey(p.UserId))) return Conflit(CompteFerme);

            var m = new Message { ConversationId = id, AuteurId = Moi, AuteurNom = Nom, Texte = texte, Cle = cle };
            if (input.DepotId is Guid depot)
            {
                // Le dépôt devient le message : ses fichiers sont figés dès cet instant.
                if (await Db.Depots.Where(d => d.Id == depot && d.AuteurId == Moi).ExecuteDeleteAsync() == 0) return Conflit("Les fichiers joints ne sont plus disponibles : joignez-les de nouveau.");
                m.Id = depot;
                m.Fichiers = await Fichiers.NombreAsync(ContextesReserves.Messagerie, depot);
                if (m.Fichiers > Message.FichiersMax) return Conflit($"Un message porte au plus {Message.FichiersMax} fichiers.");
            }
            if (texte.Length == 0 && m.Fichiers == 0) return Erreur("texte", "Écrivez un message ou joignez un fichier.");
            m.Numero = ++c.DernierNumero;
            Db.Messages.Add(m);
            try { await Db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Même clé envoyée au même instant dans deux conversations : la seconde n'a rien écrit.
                return Conflit("Cet envoi a déjà servi : écrivez de nouveau votre message.");
            }
            await tx.CommitAsync();
            await AnnoncerAsync(id, c.Participants.Select(p => p.UserId));
            return Results.Ok(await ReponseAsync(m));
        }

        private async Task<object> ReponseAsync(Message m) => new { conversationId = m.ConversationId, message = (await VuesMessagerie.MessagesAsync([m], Fichiers, Moi))[0] };

        /// <summary>Geste réservé à la personne qui gère le groupe.</summary>
        public Task<IResult> GererAsync(Guid id, Func<Conversation, IReadOnlyDictionary<Guid, UtilisateurActif>, IResult?> appliquer) => AgirAsync(id, (c, actifs) =>
            !c.EstGroupe ? Conflit("Une conversation à deux ne se modifie pas.")
            : c.GerantActuel(actifs.Keys.ToHashSet()) != Moi ? Interdit("Seule la personne qui gère le groupe peut le modifier.")
            : appliquer(c, actifs));

        /// <param name="appliquer">Modifie la conversation, ou renvoie la réponse du refus.</param>
        public async Task<IResult> AgirAsync(Guid id, Func<Conversation, IReadOnlyDictionary<Guid, UtilisateurActif>, IResult?> appliquer)
        {
            var actifs = await ActifsAsync();
            await using var tx = await Db.Database.BeginTransactionAsync();
            await Db.VerrouillerAsync(id);
            var c = await Db.Visibles(Moi).Include(x => x.Participants).FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            var personnes = c.Participants.Select(p => p.UserId).ToHashSet();
            if (appliquer(c, actifs) is { } refus) return refus;
            await Db.SaveChangesAsync();
            await tx.CommitAsync();
            // Une personne partie ou retirée est prévenue une dernière fois : son écran referme la conversation.
            personnes.UnionWith(c.Participants.Select(p => p.UserId));
            await AnnoncerAsync(id, personnes);
            return await DetailAsync(id) is { } vue ? Results.Ok(vue) : Results.NoContent();
        }
    }
}
