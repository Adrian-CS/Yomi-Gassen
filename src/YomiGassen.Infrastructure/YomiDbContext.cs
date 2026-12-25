using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace YomiGassen.Infrastructure;

public sealed class YomiDbContext(DbContextOptions<YomiDbContext> options) : DbContext(options)
{
    public DbSet<WordRow> Words => Set<WordRow>();

    public static YomiDbContext Create(string connectionString) =>
        new(new DbContextOptionsBuilder<YomiDbContext>().UseNpgsql(connectionString).Options);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WordRow>(word =>
        {
            word.ToTable("words");
            word.HasKey(w => w.Id);
            word.Property(w => w.Id).HasColumnName("id").ValueGeneratedNever();
            word.Property(w => w.Surface).HasColumnName("surface");
            word.Property(w => w.Readings).HasColumnName("readings");
            word.Property(w => w.MeaningEn).HasColumnName("meaning_en");
            word.Property(w => w.ExampleJa).HasColumnName("example_ja");
            word.Property(w => w.ExampleAuthor).HasColumnName("example_author");
            word.Property(w => w.Category).HasColumnName("category").HasDefaultValue("general");
            word.Property(w => w.Level).HasColumnName("level");
            word.Property(w => w.Frequency).HasColumnName("frequency");
            word.HasIndex(w => new { w.Category, w.Level, w.Frequency });
        });
    }
}

/// <summary>Solo para «dotnet ef»; generar migraciones no abre ninguna conexión.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<YomiDbContext>
{
    public YomiDbContext CreateDbContext(string[] args) => YomiDbContext.Create("Host=localhost;Database=yomi");
}
