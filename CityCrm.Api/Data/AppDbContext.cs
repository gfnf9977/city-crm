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
        public DbSet<AiAnalyticsReport> AiAnalyticsReports { get; set; }
        public DbSet<User> Users => Set<User>();
        public DbSet<BusinessRequest> BusinessRequests => Set<BusinessRequest>();
        public DbSet<CityIssue> CityIssues => Set<CityIssue>();
        public DbSet<TenderRequest> TenderRequests => Set<TenderRequest>();
        public DbSet<Mural> Murals => Set<Mural>();
        public DbSet<Petition> Petitions => Set<Petition>();
        public DbSet<PetitionVote> PetitionVotes => Set<PetitionVote>();
        public DbSet<IssueCluster> IssueClusters => Set<IssueCluster>();
        public DbSet<IssueClusterMember> IssueClusterMembers => Set<IssueClusterMember>();
        public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.HasPostgresExtension("postgis");

            modelBuilder.Entity<Premise>()
                .HasOne(p => p.Building)
                .WithMany(b => b.Premises)
                .HasForeignKey(p => p.BuildingId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<CityIssue>(entity =>
            {
                entity.HasIndex(i => i.IsSynthetic);
                entity.Property(i => i.EmbeddingJson).HasColumnType("jsonb");
            });

            modelBuilder.Entity<Petition>(entity =>
            {
                entity.HasIndex(p => p.TrackingNumber).IsUnique();
                entity.HasIndex(p => p.Status);
                entity.HasIndex(p => p.IsSynthetic);
                entity.HasIndex(p => p.Location).HasMethod("gist");

                entity.Property(p => p.Location)
                    .HasColumnType("geometry (point, 4326)");

                entity.Property(p => p.EmbeddingJson)
                    .HasColumnType("jsonb");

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

            modelBuilder.Entity<IssueCluster>(entity =>
            {
                entity.HasIndex(c => c.ClusterType);
                entity.HasIndex(c => c.PriorityScore);
                entity.HasIndex(c => c.IsSyntheticRun);
                entity.HasIndex(c => c.Centroid).HasMethod("gist");

                entity.Property(c => c.Centroid)
                    .HasColumnType("geometry (point, 4326)");

                entity.Property(c => c.PriorityBreakdownJson)
                    .HasColumnType("jsonb");

                entity.HasOne(c => c.LinkedBuilding)
                    .WithMany()
                    .HasForeignKey(c => c.LinkedBuildingId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<IssueClusterMember>(entity =>
            {
                entity.HasIndex(m => new { m.ClusterId, m.EntityType, m.EntityId }).IsUnique();
                entity.HasIndex(m => new { m.EntityType, m.EntityId });

                entity.HasOne(m => m.Cluster)
                    .WithMany(c => c.Members)
                    .HasForeignKey(m => m.ClusterId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<AuditLog>(entity =>
            {
                entity.HasIndex(a => a.EntityType);
                entity.HasIndex(a => a.CreatedAt);
                entity.Property(a => a.OldValueJson).HasColumnType("jsonb");
                entity.Property(a => a.NewValueJson).HasColumnType("jsonb");
            });
        }
    }
}