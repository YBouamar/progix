using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Progix.Modules.Messagerie.Domain;

namespace Progix.Modules.Messagerie.Infrastructure;

public class MessagerieDbContext(DbContextOptions<MessagerieDbContext> options) : DbContext(options)
{
    public const string Schema = "messagerie";

    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Participant> Participants => Set<Participant>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<DepotFichiers> Depots => Set<DepotFichiers>();

    /// <summary>Conversations de la personne : point de départ obligé de toute lecture.</summary>
    public IQueryable<Conversation> Visibles(Guid moi) => Conversations.Where(Conversation.VisiblePour(moi));

    /// <summary>Messages que la personne peut lire, eux seuls.</summary>
    public IQueryable<Message> MessagesVisibles(Guid moi) => Messages.Where(Message.VisiblePour(moi));

    /// <summary>Messages non lus : ceux des autres, ni supprimés ni lignes d'événement, après la dernière lecture.</summary>
    public IQueryable<Message> NonLus(Guid moi) => MessagesVisibles(moi)
        .Where(m => m.AuteurId != moi && !m.Evenement && m.SupprimeLe == null && m.Conversation!.Participants.Any(p => p.UserId == moi && m.Numero > p.LuNumero));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);
        builder.Entity<Conversation>(b =>
        {
            b.ToTable("conversations");
            b.Property(c => c.Paire).HasMaxLength(65);
            b.Property(c => c.Nom).HasMaxLength(Conversation.NomMax);
            b.HasIndex(c => c.Paire).IsUnique();
            b.HasIndex(c => new { c.CreateurId, c.CleCreation }).IsUnique();
            b.HasMany(c => c.Participants).WithOne().HasForeignKey(p => p.ConversationId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<Participant>(b =>
        {
            b.ToTable("participants");
            b.HasKey(p => new { p.ConversationId, p.UserId });
            b.Property(p => p.UserNom).HasMaxLength(200);
            b.HasIndex(p => p.UserId);
        });
        builder.Entity<Message>(b =>
        {
            b.ToTable("messages");
            b.Property(m => m.AuteurNom).HasMaxLength(200);
            b.Property(m => m.Texte).HasMaxLength(Message.TexteMax);
            b.HasOne(m => m.Conversation).WithMany().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(m => new { m.ConversationId, m.Numero }).IsUnique();
            b.HasIndex(m => new { m.AuteurId, m.Cle }).IsUnique();
        });
        builder.Entity<DepotFichiers>(b =>
        {
            b.ToTable("depots");
            b.Property(d => d.Id).ValueGeneratedNever();
            b.HasIndex(d => d.CreatedAt);
        });
    }

    /// <summary>Verrouille une conversation jusqu'à la fin de la transaction : envois, arrivées et départs passent l'un après l'autre.</summary>
    public Task VerrouillerAsync(Guid id, CancellationToken ct = default) =>
        Database.ExecuteSqlAsync($"""SELECT 1 FROM messagerie.conversations WHERE "Id" = {id} FOR UPDATE""", ct);

    /// <summary>
    /// Conversation de ces deux personnes, créée si elle n'existe pas. L'unicité vient de la base : de deux premiers envois simultanés, le second
    /// attend le premier puis retrouve sa conversation. À appeler dans une transaction.
    /// </summary>
    public async Task<Guid> ConversationADeuxAsync((Guid Id, string Nom) moi, (Guid Id, string Nom) autre, CancellationToken ct = default)
    {
        var paire = Conversation.CleDePaire(moi.Id, autre.Id);
        var cree = await Database.ExecuteSqlAsync($"""
            INSERT INTO messagerie.conversations ("Id", "CreatedAt", "Paire", "CreateurId", "CleCreation", "DernierNumero")
            VALUES ({Guid.NewGuid()}, {DateTime.UtcNow}, {paire}, {moi.Id}, {Guid.NewGuid()}, 0) ON CONFLICT ("Paire") DO NOTHING
            """, ct);
        var id = await Conversations.Where(c => c.Paire == paire).Select(c => c.Id).SingleAsync(ct);
        if (cree == 1)
        {
            foreach (var (userId, nom) in new[] { moi, autre }) Participants.Add(new Participant { ConversationId = id, UserId = userId, UserNom = nom });
            await SaveChangesAsync(ct);
            ChangeTracker.Clear();
        }
        return id;
    }
}

public class MessagerieDbContextFactory : IDesignTimeDbContextFactory<MessagerieDbContext>
{
    public MessagerieDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<MessagerieDbContext>()
            .UseNpgsql("Host=localhost;Database=progix;Username=progix;Password=progix",
                o => o.MigrationsHistoryTable("__ef_migrations", MessagerieDbContext.Schema))
            .Options);
}
