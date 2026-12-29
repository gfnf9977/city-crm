using System.ComponentModel.DataAnnotations;

namespace CityCrm.Api.Entities
{
    public class IssueClusterMember
    {
        public int Id { get; set; }

        public int ClusterId { get; set; }
        public IssueCluster? Cluster { get; set; }

        [Required]
        [MaxLength(32)]
        public string EntityType { get; set; } = string.Empty;

        public int EntityId { get; set; }

        public double SimilarityScore { get; set; }
    }
}