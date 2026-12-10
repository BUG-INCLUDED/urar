using Microsoft.EntityFrameworkCore;
using Urar.Domain.Games;
using Urar.Domain.Library;
using Urar.Domain.Sessions;

namespace Urar.Data;

public class UrarDbContext(DbContextOptions<UrarDbContext> options) : DbContext(options)
{
    public DbSet<Game> Games => Set<Game>();
    public DbSet<PlaySession> PlaySessions => Set<PlaySession>();
    public DbSet<ScanLocation> ScanLocations => Set<ScanLocation>();
    public DbSet<MetadataSnapshot> MetadataSnapshots => Set<MetadataSnapshot>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Game>(e =>
        {
            e.HasKey(g => g.Id);
            e.Property(g => g.Name).IsRequired();
            e.Property(g => g.Status).HasConversion<string>();
            e.Property(g => g.SourceStore).HasConversion<string>();
            e.Property(g => g.MetadataSource).HasConversion<string>();
            e.Property(g => g.TotalPlaytime).HasConversion<long>();
            e.HasIndex(g => g.Name);
            e.HasIndex(g => new { g.SourceStore, g.SourceId })
                .IsUnique()
                .HasFilter("\"SourceId\" IS NOT NULL");
        });

        b.Entity<PlaySession>(e =>
        {
            e.HasKey(s => s.Id);
            e.Ignore(s => s.Duration);
            e.HasIndex(s => s.GameId);
            e.HasOne<Game>().WithMany().HasForeignKey(s => s.GameId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<MetadataSnapshot>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.SourceId).IsRequired();
            e.Property(s => s.ExternalId).IsRequired();
            e.Property(s => s.Json).IsRequired();
            e.HasIndex(s => new { s.GameId, s.SourceId }).IsUnique();
            e.HasOne<Game>().WithMany().HasForeignKey(s => s.GameId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ScanLocation>(e =>
        {
            e.HasKey(s => s.Id);
            e.HasIndex(s => s.Path).IsUnique();
        });
    }
}
