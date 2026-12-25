using Microsoft.EntityFrameworkCore;
using Npgsql;
using Progix.Modules.Devis.Domain;
using Progix.Modules.Devis.Infrastructure;
using Progix.Modules.Projets;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Tests.Projets;

/// <summary>Test sur une vraie base PostgreSQL : ignoré sans la variable PROGIX_TEST_PG (chaîne de connexion d'un serveur de test).</summary>
public sealed class FactBaseAttribute : FactAttribute
{
    public FactBaseAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PROGIX_TEST_PG"))) Skip = "PROGIX_TEST_PG absente : test sur base ignoré.";
    }
}

/// <summary>
/// Retours de l'équipe du 2026-12-17, sur une base neuve : migrations ForcageEtapesEtAncrages et EcartsExecution, reprise de la case
/// « Doubler les ancrages », lecture des commandes par le module Devis, relevé des écarts et motif tracé, démarrage forcé.
/// </summary>
public class RetoursExecutionBaseTests : IAsyncLifetime
{
    private readonly string _base = $"progix_test_{Guid.NewGuid():N}";
    private string _cs = "";

    public async Task InitializeAsync()
    {
        var serveur = Environment.GetEnvironmentVariable("PROGIX_TEST_PG");
        if (string.IsNullOrWhiteSpace(serveur)) return;
        await using (var c = new NpgsqlConnection(serveur))
        {
            await c.OpenAsync();
            await new NpgsqlCommand($"CREATE DATABASE {_base}", c).ExecuteNonQueryAsync();
        }
        _cs = new NpgsqlConnectionStringBuilder(serveur) { Database = _base }.ToString();
        await using var p = Projets(); await p.Database.MigrateAsync();
        await using var d = Devis(); await d.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        var serveur = Environment.GetEnvironmentVariable("PROGIX_TEST_PG");
        if (string.IsNullOrWhiteSpace(serveur) || _cs == "") return;
        NpgsqlConnection.ClearAllPools();
        await using var c = new NpgsqlConnection(serveur);
        await c.OpenAsync();
        await new NpgsqlCommand($"DROP DATABASE IF EXISTS {_base} WITH (FORCE)", c).ExecuteNonQueryAsync();
    }

    private ProjetsDbContext Projets() => new(new DbContextOptionsBuilder<ProjetsDbContext>()
        .UseNpgsql(_cs, o => o.MigrationsHistoryTable("__ef_migrations", ProjetsDbContext.Schema)).Options);

    private DevisDbContext Devis() => new(new DbContextOptionsBuilder<DevisDbContext>()
        .UseNpgsql(_cs, o => o.MigrationsHistoryTable("__ef_migrations", DevisDbContext.Schema)).Options);

    /// <summary>Projet en étude, deux dalles : D1 avec un export ADAPT (10 câbles S4) et une commande usine, D2 sans rien.</summary>
    private async Task<(Projet Projet, Dalle D1, Dalle D2)> PreparerAsync()
    {
        await using var db = Projets();
        var projet = new Projet { Code = "APT-2026-00042", Libelle = "Résidence test", ClientId = Guid.NewGuid(), Statut = StatutsProjet.EnEtude, CreePar = "test" };
        var d1 = new Dalle
        {
            ProjetId = projet.Id, Numero = 1, Niveau = 0, Surface = 100,
            Adapt = new AdaptDalle { RatioActif = 4, Systemes = [new SystemeAdapt { Torons = 4, Cables = 10, LongueurGaines = 200 }] },
        };
        var d2 = new Dalle { ProjetId = projet.Id, Numero = 2, Niveau = 1, Surface = 50 };
        db.Projets.Add(projet);
        db.Dalles.AddRange(d1, d2);
        // Commande usine de D1 : 11 tendons S4 de 20 m, 104 m² (plus que le devis).
        db.CommandesUsine.Add(new CommandeUsine
        {
            DalleId = d1.Id, Surface = 104, NbCables = 11,
            Lignes = Enumerable.Range(1, 11).Select(i => new LigneCommande { Numero = i.ToString("00"), Torons = 4, Sens = "X", Prefixe = "X", Longueur = 20, AncragesSaisis = 1 }).ToList(),
        });
        await db.SaveChangesAsync();
        return (projet, d1, d2);
    }

    [FactBase]
    public async Task Reprise_coche_la_case_des_dalles_aux_anciennes_lignes_groupees_seulement()
    {
        var (_, d1, d2) = await PreparerAsync();
        await using var db = Projets();
        // D2 reçoit une commande restée groupée (d'avant les tendons un par un) : 3 câbles, sans numéro ni ancrages saisis.
        db.CommandesUsine.Add(new CommandeUsine { DalleId = d2.Id, NbCables = 3, Lignes = [new LigneCommande { Torons = 2, Sens = "X", Prefixe = "X", Nombre = 3, Longueur = 5 }] });
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync(RepriseDoublementAncrages.Sql);

        var dalles = await db.Dalles.AsNoTracking().ToDictionaryAsync(d => d.Id);
        Assert.False(dalles[d1.Id].DoublerAncrages);
        Assert.True(dalles[d2.Id].DoublerAncrages);
        // La ligne groupée garde ses 2 ancrages par câble : rien d'émis ne change.
        var groupee = await db.CommandesUsine.AsNoTracking().SingleAsync(c => c.DalleId == d2.Id);
        Assert.Equal(6, groupee.Lignes.Single().Ancrages);
    }

    [FactBase]
    public async Task Le_lookup_double_les_ancrages_ADAPT_et_donne_la_surface_commandee()
    {
        var (projet, d1, _) = await PreparerAsync();
        await using var db = Projets();
        var lookup = new ProjetsLookup(db, null!, null!);
        var r = (await lookup.ProjetAsync(projet.Id, avecDalles: true))!;
        var l1 = r.Dalles.Single(d => d.Id == d1.Id);
        Assert.Equal(10, l1.Adapt!.Systemes.Single().Ancrages);
        Assert.Equal(104m, l1.SurfaceCommande);

        await db.Dalles.Where(d => d.Id == d1.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.DoublerAncrages, true));
        l1 = (await lookup.ProjetAsync(projet.Id, avecDalles: true))!.Dalles.Single(d => d.Id == d1.Id);
        Assert.True(l1.DoublerAncrages);
        Assert.Equal(20, l1.Adapt!.Systemes.Single().Ancrages);
    }

    [FactBase]
    public async Task Une_hausse_de_la_pre_execution_attend_un_accord_meme_motivee_sans_que_la_commande_usine_compte()
    {
        var (projet, d1, _) = await PreparerAsync();
        await using (var dv = Devis())
        {
            var devis = new DevisEntete
            {
                Numero = "DEV-APT-00042-2026", Entite = "APT", ProjetId = projet.Id, Etat = EtatsDevis.Valide, ValideLe = DateTime.UtcNow, Forfait = 100,
                Lignes = [new LigneDevis { DalleId = d1.Id, Reference = "D1", Surface = 100, RatioActif = 4, Systemes = [new SystemeLigne { Torons = 4, Ancrages = 10, Gaine = 200 }] }],
            };
            foreach (var l in devis.Lignes) { l.PrixM2 = Calcul.PrixM2(l, devis.Forfait); l.MontantHT = l.PrixM2 * l.Surface; }
            dv.Devis.Add(devis);
            await dv.SaveChangesAsync();
        }

        await using var pdb = Projets();
        await using var db = Devis();
        var controle = new ControleEcarts(db, new ProjetsLookup(pdb, null!, null!));
        // La commande usine de D1 (11 tendons, 104 m²) dépasse le devis : elle n'entre plus dans la comparaison.
        var r = (await controle.ComparerAsync(projet.Id))!;
        Assert.Null(r.Comparaison.TotalDevis);
        Assert.False(await db.EcartsExecution.AnyAsync(e => e.ProjetId == projet.Id));

        await using (var dv = Devis())
        {
            var pre = new PreExecution { ProjetId = projet.Id, DevisId = r.Devis.Id, DevisNumero = r.Devis.Numero, DevisVersion = 1, Forfait = 100, CreePar = "ing",
                Lignes = [new LignePreExecution { DalleId = d1.Id, SurfaceSaisie = 104, Surface = 104, RatioActif = 4, Systemes = [new SystemeLigne { Torons = 4, Ancrages = 11, Gaine = 220 }] }] };
            dv.PreExecutions.Add(pre);
            await dv.SaveChangesAsync();
        }
        r = (await controle.ComparerAsync(projet.Id))!;
        var d = r.Comparaison.Dalles.Single(x => x.DalleId == d1.Id);
        Assert.Equal((40, 44, -4), (d.Devis!.Torons, d.PreExecution!.Torons, d.Ecart!.Torons));
        Assert.True(d.Hausse);
        var prix = await db.EcartsExecution.SingleAsync(e => e.DalleId == d1.Id && e.Nature == NaturesEcart.Prix);
        Assert.True(prix.Hausse);
        Assert.Equal([d1.Id], await controle.AValiderAsync(projet.Id));
        Assert.Equal(6, await db.EcartsExecution.CountAsync(e => e.ProjetId == projet.Id && e.Actif));

        // Motif enregistré (colonne JSON) : relu, il explique la hausse sans valoir accord ; une deuxième lecture ne relève rien de nouveau.
        prix.Motifs.Add(new MotifEcart { Le = DateTime.UtcNow, Par = "cp", Texte = "Plans BET modifiés", ValeurDevis = prix.ValeurDevis, ValeurExecution = prix.ValeurExecution });
        await db.SaveChangesAsync();
        await controle.SynchroniserAsync(projet.Id);
        await using (var relu = Devis())
        {
            var e = await relu.EcartsExecution.AsNoTracking().SingleAsync(x => x.Id == prix.Id);
            Assert.True(e.Justifie);
            Assert.Equal([d1.Id], await controle.AValiderAsync(projet.Id));
            Assert.Equal(6, await relu.EcartsExecution.CountAsync(x => x.ProjetId == projet.Id));
        }

        // La pré-exécution grossit : le même écart est relevé de nouveau et le motif ne le couvre plus.
        await db.PreExecutions.Where(p => p.ProjetId == projet.Id).SelectMany(p => p.Lignes).ExecuteUpdateAsync(s => s.SetProperty(l => l.RatioActif, 6m));
        await controle.SynchroniserAsync(projet.Id);
        await using (var relu = Devis())
        {
            var e = await relu.EcartsExecution.AsNoTracking().SingleAsync(x => x.Id == prix.Id);
            Assert.False(e.Justifie);
            Assert.Single(e.Motifs);
        }
    }

    [FactBase]
    public async Task Un_demarrage_force_ne_revient_pas_a_cree()
    {
        var (projet, _, _) = await PreparerAsync();
        await using var db = Projets();
        var lookup = new ProjetsLookup(db, null!, null!);
        await lookup.RevenirCreeAsync(projet.Id);
        Assert.Equal(StatutsProjet.Cree, (await db.Projets.AsNoTracking().SingleAsync(p => p.Id == projet.Id)).Statut);

        await db.Projets.Where(p => p.Id == projet.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Statut, StatutsProjet.EnEtude)
            .SetProperty(p => p.DemarrageForceLe, DateTime.UtcNow).SetProperty(p => p.DemarrageForceMotif, "Bon de commande reçu"));
        await lookup.RevenirCreeAsync(projet.Id);
        Assert.Equal(StatutsProjet.EnEtude, (await db.Projets.AsNoTracking().SingleAsync(p => p.Id == projet.Id)).Statut);
    }

    [FactBase]
    public async Task Forcage_et_trace_s_enregistrent_avec_leur_nature()
    {
        var (_, d1, _) = await PreparerAsync();
        await using var db = Projets();
        var e = new EtapeDalle { DalleId = d1.Id, Numero = 1 };
        ForcageEtape.Forcer(e, "cp", "Plans reçus par courriel", DateTime.UtcNow);
        db.Etapes.Add(e);
        db.EtapeTraces.Add(new EtapeTrace { DalleId = d1.Id, Numero = 1, Motif = "Plans reçus par courriel", Par = "cp", Nature = EtapeTrace.Forcage });
        db.EtapeTraces.Add(new EtapeTrace { DalleId = d1.Id, Numero = 1, Motif = "Erreur", Par = "dir" });
        await db.SaveChangesAsync();

        await using var relu = Projets();
        var lue = await relu.Etapes.AsNoTracking().SingleAsync(x => x.DalleId == d1.Id);
        Assert.True(lue.Forcee);
        Assert.True(lue.Terminee);
        Assert.Equal("Plans reçus par courriel", lue.MotifForcage);
        var natures = await relu.EtapeTraces.AsNoTracking().Where(t => t.DalleId == d1.Id).Select(t => t.Nature).OrderBy(n => n).ToListAsync();
        Assert.Equal([EtapeTrace.Deverrouillage, EtapeTrace.Forcage], natures);
    }
}
