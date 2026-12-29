using CityCrm.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CityCrm.Api.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<Building> Buildings => Set<Building>();
        public DbSet<Premise> Premises => Set<Premise>();
        public DbSet<Street> Streets { get; set; }
        public DbSet<User> Users => Set<User>();
        public DbSet<BusinessRequest> BusinessRequests => Set<BusinessRequest>();
        public DbSet<CityIssue> CityIssues => Set<CityIssue>();
        public DbSet<TenderRequest> TenderRequests => Set<TenderRequest>();
        public DbSet<Mural> Murals => Set<Mural>();
        public DbSet<Petition> Petitions => Set<Petition>();
        public DbSet<PetitionVote> PetitionVotes => Set<PetitionVote>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.HasPostgresExtension("postgis");

            modelBuilder.Entity<Premise>()
                .HasOne(p => p.Building)
                .WithMany(b => b.Premises)
                .HasForeignKey(p => p.BuildingId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Petition>(entity =>
            {
                entity.HasIndex(p => p.TrackingNumber).IsUnique();
                entity.HasIndex(p => p.Status);
                entity.HasIndex(p => p.IsSynthetic);
                entity.HasIndex(p => p.Location).HasMethod("gist");

                entity.Property(p => p.Location)
                    .HasColumnType("geometry (point, 4326)");

                entity.HasOne(p => p.Building)
                    .WithMany()
                    .HasForeignKey(p => p.BuildingId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<PetitionVote>(entity =>
            {
                entity.HasIndex(v => new { v.PetitionId, v.VoterHash }).IsUnique();

                entity.HasOne(v => v.Petition)
                    .WithMany(p => p.Votes)
                    .HasForeignKey(v => v.PetitionId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
        }
    }
}