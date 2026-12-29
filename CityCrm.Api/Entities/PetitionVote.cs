using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace CityCrm.Api.Entities
{
    public class PetitionVote
    {
        public int Id { get; set; }

        public int PetitionId { get; set; }

        [JsonIgnore]
        public Petition? Petition { get; set; }

        [Required]
        [MaxLength(64)]
        public string VoterHash { get; set; } = string.Empty;

        [Required]
        [MaxLength(64)]
        public string VerificationProvider { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}