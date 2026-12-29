using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using NetTopologySuite.Geometries;

namespace CityCrm.Api.Entities
{
    public class Petition
    {
        public int Id { get; set; }

        [Required]
        [MaxLength(32)]
        public string TrackingNumber { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [Required]
        [MaxLength(4000)]
        public string Description { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string Category { get; set; } = string.Empty;

        public int TargetSignatures { get; set; } = 100;
        public int CurrentSignatures { get; set; } = 0;

        public DateTime Deadline { get; set; }

        [Required]
        [MaxLength(32)]
        public string Status { get; set; } = "Pending";

        [MaxLength(1000)]
        public string? ModerationComment { get; set; }

        [JsonIgnore]
        public Point? Location { get; set; }

        public int? BuildingId { get; set; }
        public Building? Building { get; set; }

        public bool IsSynthetic { get; set; } = false;

        [MaxLength(64)]
        public string? AuthorHash { get; set; }

        [JsonIgnore]
        public string? EmbeddingJson { get; set; }
        
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ReviewedAt { get; set; }

        public List<PetitionVote> Votes { get; set; } = new();
    }
}