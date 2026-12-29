using CityCrm.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CityCrm.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ClustersController : ControllerBase
    {
        private readonly AppDbContext _context;

        public ClustersController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<IssueClusterDto>>> GetClusters(
            [FromQuery] bool includeSynthetic = true,
            [FromQuery] string? clusterType = null,
            CancellationToken cancellationToken = default)
        {
            var query = _context.IssueClusters
                .AsNoTracking()
                .Include(c => c.LinkedBuilding)
                .ThenInclude(b => b!.Street)
                .AsQueryable();

            if (!includeSynthetic)
            {
                query = query.Where(c => !c.IsSyntheticRun);
            }

            if (!string.IsNullOrWhiteSpace(clusterType))
            {
                var type = clusterType.Trim();
                query = query.Where(c => c.ClusterType == type);
            }

            var items = await query
                .OrderByDescending(c => c.PriorityScore)
                .ThenByDescending(c => c.UpdatedAt)
                .ToListAsync(cancellationToken);

            var result = items.Select(c => new IssueClusterDto
            {
                Id = c.Id,
                AutoTitle = c.AutoTitle,
                Summary = c.Summary,
                ClusterType = c.ClusterType,
                Lat = c.Centroid?.Y,
                Lng = c.Centroid?.X,
                LinkedBuildingId = c.LinkedBuildingId,
                LinkedBuildingAddress = c.LinkedBuilding?.FullAddress,
                PriorityScore = c.PriorityScore,
                PriorityBreakdownJson = c.PriorityBreakdownJson,
                IncidentsCount = c.IncidentsCount,
                PetitionsCount = c.PetitionsCount,
                TotalVotes = c.TotalVotes,
                IsSyntheticRun = c.IsSyntheticRun,
                UpdatedAt = c.UpdatedAt
            }).ToList();

            return Ok(result);
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<IssueClusterDetailsDto>> GetClusterDetails(
            int id,
            CancellationToken cancellationToken = default)
        {
            var cluster = await _context.IssueClusters
                .AsNoTracking()
                .Include(c => c.LinkedBuilding)
                .ThenInclude(b => b!.Street)
                .Include(c => c.Members)
                .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

            if (cluster == null)
            {
                return NotFound(new { message = "Кластер не знайдено." });
            }

            var incidentIds = cluster.Members
                .Where(m => m.EntityType == "Incident")
                .Select(m => m.EntityId)
                .ToList();

            var petitionIds = cluster.Members
                .Where(m => m.EntityType == "Petition")
                .Select(m => m.EntityId)
                .ToList();

            var incidents = await _context.CityIssues
                .AsNoTracking()
                .Where(i => incidentIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, cancellationToken);

            var petitions = await _context.Petitions
                .AsNoTracking()
                .Where(p => petitionIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, cancellationToken);

            var members = cluster.Members
                .OrderByDescending(m => m.SimilarityScore)
                .Select(m =>
                {
                    if (m.EntityType == "Incident" && incidents.TryGetValue(m.EntityId, out var inc))
                    {
                        return new ClusterMemberDto
                        {
                            EntityType = m.EntityType,
                            EntityId = m.EntityId,
                            SimilarityScore = m.SimilarityScore,
                            Title = inc.Category,
                            Description = inc.Description,
                            Status = inc.Status,
                            Votes = 0,
                            TrackingNumber = inc.TrackingNumber
                        };
                    }

                    if (m.EntityType == "Petition" && petitions.TryGetValue(m.EntityId, out var pet))
                    {
                        return new ClusterMemberDto
                        {
                            EntityType = m.EntityType,
                            EntityId = m.EntityId,
                            SimilarityScore = m.SimilarityScore,
                            Title = pet.Title,
                            Description = pet.Description,
                            Status = pet.Status,
                            Votes = pet.CurrentSignatures,
                            TrackingNumber = pet.TrackingNumber
                        };
                    }

                    return null;
                })
                .Where(m => m != null)
                .Cast<ClusterMemberDto>()
                .ToList();

            return Ok(new IssueClusterDetailsDto
            {
                Id = cluster.Id,
                AutoTitle = cluster.AutoTitle,
                Summary = cluster.Summary,
                ClusterType = cluster.ClusterType,
                Lat = cluster.Centroid?.Y,
                Lng = cluster.Centroid?.X,
                LinkedBuildingId = cluster.LinkedBuildingId,
                LinkedBuildingAddress = cluster.LinkedBuilding?.FullAddress,
                PriorityScore = cluster.PriorityScore,
                PriorityBreakdownJson = cluster.PriorityBreakdownJson,
                IncidentsCount = cluster.IncidentsCount,
                PetitionsCount = cluster.PetitionsCount,
                TotalVotes = cluster.TotalVotes,
                IsSyntheticRun = cluster.IsSyntheticRun,
                UpdatedAt = cluster.UpdatedAt,
                Members = members
            });
        }

        [HttpGet("similar")]
        public async Task<ActionResult<IEnumerable<SimilarItemDto>>> FindSimilar(
            [FromQuery] string text,
            [FromQuery] double? lat = null,
            [FromQuery] double? lng = null,
            [FromQuery] bool includeSynthetic = true,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Trim().Length < 5)
            {
                return Ok(new List<SimilarItemDto>());
            }

            var inputTokens = Tokenize(text);
            if (inputTokens.Count == 0)
            {
                return Ok(new List<SimilarItemDto>());
            }

            var petitionsQuery = _context.Petitions
                .AsNoTracking()
                .Where(p => p.Status == "Active" || p.Status == "UnderReview");

            if (!includeSynthetic)
            {
                petitionsQuery = petitionsQuery.Where(p => !p.IsSynthetic);
            }

            var petitions = await petitionsQuery
                .Select(p => new
                {
                    p.Id,
                    p.TrackingNumber,
                    p.Title,
                    p.Description,
                    p.CurrentSignatures,
                    p.Status,
                    Lat = p.Location != null ? (double?)p.Location.Y : null,
                    Lng = p.Location != null ? (double?)p.Location.X : null
                })
                .ToListAsync(cancellationToken);

            var issuesQuery = _context.CityIssues
                .AsNoTracking()
                .Where(i => i.Status != "Resolved" && i.Status != "Rejected");

            if (!includeSynthetic)
            {
                issuesQuery = issuesQuery.Where(i => !i.IsSynthetic);
            }

            var issues = await issuesQuery
                .Select(i => new
                {
                    i.Id,
                    i.TrackingNumber,
                    i.Category,
                    i.Description,
                    i.Status,
                    i.Lat,
                    i.Lng
                })
                .ToListAsync(cancellationToken);

            var candidates = new List<SimilarItemDto>();

            foreach (var p in petitions)
            {
                double? distance = null;
                if (lat.HasValue && lng.HasValue && p.Lat.HasValue && p.Lng.HasValue)
                {
                    distance = HaversineMeters(lat.Value, lng.Value, p.Lat.Value, p.Lng.Value);
                    if (distance > 1000)
                    {
                        continue;
                    }
                }

                var sim = JaccardSimilarity(inputTokens, Tokenize($"{p.Title} {p.Description}"));
                if (sim >= 0.15)
                {
                    candidates.Add(new SimilarItemDto
                    {
                        EntityType = "Petition",
                        EntityId = p.Id,
                        TrackingNumber = p.TrackingNumber,
                        Title = p.Title,
                        Status = p.Status,
                        Votes = p.CurrentSignatures,
                        DistanceMeters = distance.HasValue ? Math.Round(distance.Value, 0) : null,
                        Similarity = Math.Round(sim, 3)
                    });
                }
            }

            foreach (var i in issues)
            {
                double? distance = null;
                if (lat.HasValue && lng.HasValue)
                {
                    distance = HaversineMeters(lat.Value, lng.Value, i.Lat, i.Lng);
                    if (distance > 500)
                    {
                        continue;
                    }
                }

                var sim = JaccardSimilarity(inputTokens, Tokenize($"{i.Category} {i.Description}"));
                if (sim >= 0.18)
                {
                    candidates.Add(new SimilarItemDto
                    {
                        EntityType = "Incident",
                        EntityId = i.Id,
                        TrackingNumber = i.TrackingNumber,
                        Title = i.Description.Length > 80 ? i.Description[..80] + "..." : i.Description,
                        Status = i.Status,
                        Votes = 0,
                        DistanceMeters = distance.HasValue ? Math.Round(distance.Value, 0) : null,
                        Similarity = Math.Round(sim, 3)
                    });
                }
            }

            var top = candidates
                .OrderByDescending(c => c.EntityType == "Petition")
                .ThenByDescending(c => c.Similarity)
                .Take(3)
                .ToList();

            return Ok(top);
        }

        private static HashSet<string> Tokenize(string text)
        {
            var separators = new[] { ' ', ',', '.', '!', '?', ';', ':', '-', '(', ')', '"', '\'', '\n', '\r', '\t' };
            return text
                .ToLowerInvariant()
                .Split(separators, StringSplitOptions.RemoveEmptyEntries)
                .Where(w => w.Length >= 3)
                .ToHashSet();
        }

        private static double JaccardSimilarity(HashSet<string> a, HashSet<string> b)
        {
            if (a.Count == 0 || b.Count == 0)
            {
                return 0;
            }

            var intersection = a.Count(w => b.Contains(w));
            var union = a.Count + b.Count - intersection;
            return union == 0 ? 0 : (double)intersection / union;
        }

        private static double HaversineMeters(double lat1, double lon1, double lat2, double lon2)
        {
            const double R = 6371000.0;
            var dLat = (lat2 - lat1) * Math.PI / 180.0;
            var dLon = (lon2 - lon1) * Math.PI / 180.0;
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                    Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                    Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return R * c;
        }
    }

    public class IssueClusterDto
    {
        public int Id { get; set; }
        public string AutoTitle { get; set; } = string.Empty;
        public string? Summary { get; set; }
        public string ClusterType { get; set; } = string.Empty;
        public double? Lat { get; set; }
        public double? Lng { get; set; }
        public int? LinkedBuildingId { get; set; }
        public string? LinkedBuildingAddress { get; set; }
        public double PriorityScore { get; set; }
        public string PriorityBreakdownJson { get; set; } = "{}";
        public int IncidentsCount { get; set; }
        public int PetitionsCount { get; set; }
        public int TotalVotes { get; set; }
        public bool IsSyntheticRun { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class IssueClusterDetailsDto : IssueClusterDto
    {
        public List<ClusterMemberDto> Members { get; set; } = new();
    }

    public class ClusterMemberDto
    {
        public string EntityType { get; set; } = string.Empty;
        public int EntityId { get; set; }
        public double SimilarityScore { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public int Votes { get; set; }
        public string TrackingNumber { get; set; } = string.Empty;
    }

    public class SimilarItemDto
    {
        public string EntityType { get; set; } = string.Empty;
        public int EntityId { get; set; }
        public string TrackingNumber { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public int Votes { get; set; }
        public double? DistanceMeters { get; set; }
        public double Similarity { get; set; }
    }
}