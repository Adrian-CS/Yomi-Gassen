using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace YomiGassen.Infrastructure;

public sealed partial class YomiDbContext(DbContextOptions<YomiDbContext> options) : DbContext(options)
{
    public DbSet<WordRow> Words => Set<WordRow>();
    public DbSet<PlayerRow> Players => Set<PlayerRow>();
    public DbSet<MatchRow> Matches => Set<MatchRow>();
    public DbSet<MatchPlayerRow> MatchPlayers => Set<MatchPlayerRow>();
    public DbSet<MatchEventRow> MatchEvents => Set<MatchEventRow>();

    public static YomiDbContext Create(string connectionString) =>
        new(new DbContextOptionsBuilder<YomiDbContext>().UseNpgsql(connectionString).Options);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WordRow>(word =>
        {
            word.ToTable("words");
            word.Property(w => w.Id).ValueGeneratedNever();
            word.Property(w => w.Category).HasDefaultValue("general");
            word.HasIndex(w => new { w.Category, w.Level, w.Frequency });
        });

        modelBuilder.Entity<PlayerRow>(player =>
        {
            player.ToTable("players");
            player.Property(p => p.Id).ValueGeneratedNever();
            player.Property(p => p.IsBot).HasDefaultValue(false);
            player.Property(p => p.CreatedAt).HasDefaultValueSql("now()");
        });

        modelBuilder.Entity<MatchRow>(match =>
        {
            match.ToTable("matches");
            match.Property(m => m.Id).ValueGeneratedNever();
            match.Property(m => m.Settings).HasColumnType("jsonb");
            match.HasMany(m => m.Players).WithOne().HasForeignKey(p => p.MatchId);
            match.HasMany(m => m.Events).WithOne().HasForeignKey(e => e.MatchId);
        });

        modelBuilder.Entity<MatchPlayerRow>(player =>
        {
            player.ToTable("match_players");
            player.HasKey(p => new { p.MatchId, p.PlayerId });
            player.HasIndex(p => new { p.PlayerId, p.MatchId });
            player.HasOne<PlayerRow>().WithMany().HasForeignKey(p => p.PlayerId);
        });

        modelBuilder.Entity<MatchEventRow>(matchEvent =>
        {
            matchEvent.ToTable("match_events");
            matchEvent.HasKey(e => new { e.MatchId, e.Seq });
            matchEvent.Property(e => e.Payload).HasColumnType("jsonb");
        });

        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetProperties()))
        {
            property.SetColumnName(WordStart().Replace(property.Name, "_$0").ToLowerInvariant());
        }
    }

    [GeneratedRegex("(?<!^)[A-Z]")]
    private static partial Regex WordStart();
}

/// <summary>Solo para «dotnet ef»; generar migraciones no abre ninguna conexión.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<YomiDbContext>
{
    public YomiDbContext CreateDbContext(string[] args) => YomiDbContext.Create("Host=localhost;Database=yomi");
}
