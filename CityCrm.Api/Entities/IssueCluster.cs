using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using NetTopologySuite.Geometries;

namespace CityCrm.Api.Entities
{
    public class IssueCluster
    {
        public int Id { get; set; }

        [Required]
        [MaxLength(250)]
        public string AutoTitle { get; set; } = string.Empty;

        [MaxLength(2000)]
        public string? Summary { get; set; }

        [Required]
        [MaxLength(32)]
        public string ClusterType { get; set; } = "Local";

        [JsonIgnore]
        public Point? Centroid { get; set; }

        public int? LinkedBuildingId { get; set; }
        public Building? LinkedBuilding { get; set; }

        public double PriorityScore { get; set; }
        public string PriorityBreakdownJson { get; set; } = "{}";

        public int IncidentsCount { get; set; }
        public int PetitionsCount { get; set; }
        public int TotalVotes { get; set; }

        public bool IsSyntheticRun { get; set; } = false;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public List<IssueClusterMember> Members { get; set; } = new();
    }
}