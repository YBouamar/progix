using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Progix.Modules.Taches.Domain;

namespace Progix.Modules.Taches.Infrastructure;

public class TachesDbContext(DbContextOptions<TachesDbContext> options) : DbContext(options)
{
    public const string Schema = "taches";

    public DbSet<Tache> Taches => Set<Tache>();
    public DbSet<ActeurTache> Acteurs => Set<ActeurTache>();
    public DbSet<CommentaireTache> Commentaires => Set<CommentaireTache>();
    public DbSet<LectureTache> Lectures => Set<LectureTache>();

    /// <summary>Tâches de la personne : point de départ obligé de toute lecture.</summary>
    public IQueryable<Tache> Visibles(Guid moi) => Taches.Where(Tache.VisiblePour(moi));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);
        builder.Entity<Tache>(b =>
        {
            b.ToTable("taches");
            b.Property(t => t.Titre).HasMaxLength(Tache.TitreMax);
            b.Property(t => t.Description).HasMaxLength(Tache.TexteMax);
            b.Property(t => t.Priorite).HasMaxLength(10);
            b.Property(t => t.Etat).HasMaxLength(20);
            b.Property(t => t.EtatAvant).HasMaxLength(20);
            b.Property(t => t.CreateurNom).HasMaxLength(200);
            b.Property(t => t.ResponsableNom).HasMaxLength(200);
            b.Property(t => t.DesignePar).HasMaxLength(200);
            b.Property(t => t.TermineePar).HasMaxLength(200);
            b.Property(t => t.AnnulationMotif).HasMaxLength(Tache.MotifMax);
            b.Property(t => t.Version).IsConcurrencyToken();
            b.HasIndex(t => new { t.CreateurId, t.CleCreation }).IsUnique();
            b.HasIndex(t => t.ResponsableId);
            b.HasIndex(t => t.Echeance);
            b.HasMany(t => t.Acteurs).WithOne().HasForeignKey(a => a.TacheId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(t => t.Commentaires).WithOne().HasForeignKey(c => c.TacheId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<ActeurTache>(b =>
        {
            b.ToTable("taches_acteurs");
            b.HasKey(a => new { a.TacheId, a.UserId });
            b.Property(a => a.UserNom).HasMaxLength(200);
            b.Property(a => a.AjoutePar).HasMaxLength(200);
            b.HasIndex(a => a.UserId);
        });
        builder.Entity<CommentaireTache>(b =>
        {
            b.ToTable("taches_commentaires");
            b.Property(c => c.AuteurNom).HasMaxLength(200);
            b.Property(c => c.Texte).HasMaxLength(Tache.TexteMax);
            b.HasIndex(c => new { c.TacheId, c.CreatedAt });
        });
        builder.Entity<LectureTache>(b =>
        {
            b.ToTable("taches_lectures");
            b.HasKey(l => new { l.UserId, l.TacheId });
            b.HasOne<Tache>().WithMany().HasForeignKey(l => l.TacheId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    /// <summary>Verrouille une tâche jusqu'à la fin de la transaction : deux modifications simultanées passent l'une après l'autre.</summary>
    public Task VerrouillerAsync(Guid id, CancellationToken ct = default) =>
        Database.ExecuteSqlAsync($"""SELECT 1 FROM taches.taches WHERE "Id" = {id} FOR UPDATE""", ct);

    public Task MarquerLueAsync(Guid tacheId, Guid moi, CancellationToken ct = default) =>
        Database.ExecuteSqlAsync($"""
            INSERT INTO taches.taches_lectures ("TacheId", "UserId", "LuLe") VALUES ({tacheId}, {moi}, {DateTime.UtcNow})
            ON CONFLICT ("UserId", "TacheId") DO UPDATE SET "LuLe" = EXCLUDED."LuLe"
            """, ct);
}

public class TachesDbContextFactory : IDesignTimeDbContextFactory<TachesDbContext>
{
    public TachesDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<TachesDbContext>()
            .UseNpgsql("Host=localhost;Database=progix;Username=progix;Password=progix",
                o => o.MigrationsHistoryTable("__ef_migrations", TachesDbContext.Schema))
            .Options);
}
