using CityCrm.Api.Data;
using CityCrm.Api.Entities;
using CityCrm.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CityCrm.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class TendersController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly AuditLogService _audit;

        public TendersController(AppDbContext context, AuditLogService audit)
        {
            _context = context;
            _audit = audit;
        }

        [HttpPost]
        public async Task<ActionResult> CreateTenderRequest(TenderRequest request)
        {
            var premise = await _context.Premises.FindAsync(request.PremiseId);
            if (premise == null) return NotFound("Приміщення не знайдено.");
            if (premise.Ownership != "Комунальна" || premise.Status != "Вільне" || premise.Type != "Комерційна")
            {
                return BadRequest("Це приміщення недоступне для комерційної оренди.");
            }

            request.Status = "New";
            request.CreatedAt = DateTime.UtcNow;
            request.TrackingNumber = $"TND-{DateTime.UtcNow:yyMM}-{new Random().Next(1000, 9999)}";

            _context.TenderRequests.Add(request);
            await _context.SaveChangesAsync();

            return Ok(new { id = request.Id, trackingNumber = request.TrackingNumber });
        }

        [HttpGet("tracking/{trackingNumber}")]
        public async Task<ActionResult> GetByTrackingNumber(string trackingNumber)
        {
            var req = await _context.TenderRequests
                .Where(t => t.TrackingNumber == trackingNumber)
                .Select(t => new {
                    id = t.Id,
                    premiseId = t.PremiseId,
                    applicantName = t.ApplicantName,
                    edrpou = t.Edrpou,
                    contactInfo = t.ContactInfo,
                    message = t.Message,
                    status = t.Status,
                    adminResponse = t.AdminResponse,
                    trackingNumber = t.TrackingNumber,
                    createdAt = t.CreatedAt,
                    premise = t.Premise == null ? null : new {
                        id = t.Premise.Id,
                        premiseNumber = t.Premise.PremiseNumber,
                        area = t.Premise.Area,
                        type = t.Premise.Type,
                        building = t.Premise.Building == null ? null : new {
                            id = t.Premise.Building.Id,
                            buildingNumber = t.Premise.Building.BuildingNumber,
                            buildingLetter = t.Premise.Building.BuildingLetter,
                            buildingBlock = t.Premise.Building.BuildingBlock,
                            buildingType = t.Premise.Building.BuildingType,
                            street = t.Premise.Building.Street == null ? null : new {
                                id = t.Premise.Building.Street.Id,
                                name = t.Premise.Building.Street.Name,
                                streetType = t.Premise.Building.Street.StreetType
                            }
                        }
                    }
                })
                .FirstOrDefaultAsync();

            if (req == null) return NotFound(new { message = "Заявку не знайдено" });
            return Ok(req);
        }

        [Authorize(Roles = "GrandAdmin, Admin")]
        [HttpGet]
        public async Task<ActionResult> GetAllRequests()
        {
            var reqs = await _context.TenderRequests
                .OrderByDescending(t => t.CreatedAt)
                .Select(t => new {
                    id = t.Id,
                    premiseId = t.PremiseId,
                    applicantName = t.ApplicantName,
                    edrpou = t.Edrpou,
                    contactInfo = t.ContactInfo,
                    message = t.Message,
                    status = t.Status,
                    adminResponse = t.AdminResponse,
                    trackingNumber = t.TrackingNumber,
                    createdAt = t.CreatedAt,
                    premise = t.Premise == null ? null : new {
                        id = t.Premise.Id,
                        premiseNumber = t.Premise.PremiseNumber,
                        area = t.Premise.Area,
                        type = t.Premise.Type,
                        building = t.Premise.Building == null ? null : new {
                            id = t.Premise.Building.Id,
                            buildingNumber = t.Premise.Building.BuildingNumber,
                            buildingLetter = t.Premise.Building.BuildingLetter,
                            buildingBlock = t.Premise.Building.BuildingBlock,
                            buildingType = t.Premise.Building.BuildingType,
                            street = t.Premise.Building.Street == null ? null : new {
                                id = t.Premise.Building.Street.Id,
                                name = t.Premise.Building.Street.Name,
                                streetType = t.Premise.Building.Street.StreetType
                            }
                        }
                    }
                })
                .ToListAsync();

            return Ok(reqs);
        }

        [Authorize(Roles = "GrandAdmin, Admin")]
        [HttpPut("{id}/status")]
        public async Task<IActionResult> UpdateStatus(int id, [FromBody] UpdateTenderStatusDto dto)
        {
            var req = await _context.TenderRequests
                .Include(t => t.Premise)
                .FirstOrDefaultAsync(t => t.Id == id);
                
            if (req == null) return NotFound();

            var oldState = new { req.Status, req.AdminResponse, ProzorroLink = req.Premise?.ProzorroLink };

            req.Status = dto.Status;
            req.AdminResponse = dto.AdminResponse;

            if (req.Premise != null)
            {
                if (dto.Status == "Approved" && !string.IsNullOrWhiteSpace(dto.ProzorroLink))
                {
                    req.Premise.ProzorroLink = dto.ProzorroLink;
                }
                else if (dto.Status == "Completed")
                {
                    req.Premise.ProzorroLink = null;
                }
            }

            await _context.SaveChangesAsync();

            await _audit.LogAsync(
                User,
                "TenderRequest",
                id,
                "StatusChange",
                oldState,
                new { req.Status, req.AdminResponse, ProzorroLink = req.Premise?.ProzorroLink });

            return NoContent();
        }

        [HttpGet("investment-scores")]
        public async Task<ActionResult<IEnumerable<InvestmentScoreDto>>> GetInvestmentScores(
            [FromQuery] bool includeSynthetic = true,
            CancellationToken cancellationToken = default)
        {
            var premises = await _context.Premises
                .AsNoTracking()
                .Include(p => p.Building)
                .ThenInclude(b => b!.Street)
                .Where(p => p.Ownership == "Комунальна" && p.Status == "Вільне" && p.Type == "Комерційна")
                .ToListAsync(cancellationToken);

            var activeCommerce = await _context.Premises
                .AsNoTracking()
                .Include(p => p.Building)
                .Where(p => p.IsPublicVisible && p.Status != "Вільне" && p.Building != null && p.Building.Location != null)
                .Select(p => new
                {
                    p.Id,
                    p.BusinessCategory,
                    Lat = p.Building!.Location!.Centroid.Y,
                    Lng = p.Building.Location.Centroid.X
                })
                .ToListAsync(cancellationToken);

            var clustersQuery = _context.IssueClusters.AsNoTracking().Where(c => c.Centroid != null);
            if (!includeSynthetic)
            {
                clustersQuery = clustersQuery.Where(c => !c.IsSyntheticRun);
            }

            var clusters = await clustersQuery
                .Select(c => new
                {
                    Lat = c.Centroid!.Y,
                    Lng = c.Centroid.X,
                    c.PriorityScore
                })
                .ToListAsync(cancellationToken);

            var result = new List<InvestmentScoreDto>();

            foreach (var p in premises)
            {
                var centroid = p.Building?.Location?.Centroid;
                double? lat = centroid?.Y;
                double? lng = centroid?.X;

                double shelterScore = p.Building?.HasShelter == true ? 25.0 : 0.0;
                double accessibilityScore = p.IsInclusive ? 20.0 : 0.0;

                double competitionScore = 30.0;
                double? nearestCompetitorMeters = null;
                if (lat.HasValue && lng.HasValue)
                {
                    var competitors = activeCommerce
                        .Where(c => c.Id != p.Id && (string.IsNullOrWhiteSpace(p.BusinessCategory) || c.BusinessCategory == p.BusinessCategory))
                        .Select(c => HaversineMeters(lat.Value, lng.Value, c.Lat, c.Lng))
                        .OrderBy(d => d)
                        .ToList();

                    if (competitors.Any())
                    {
                        nearestCompetitorMeters = Math.Round(competitors.First(), 0);
                        competitionScore = nearestCompetitorMeters >= 500 ? 30.0
                            : nearestCompetitorMeters >= 250 ? 20.0
                            : 10.0;
                    }
                }

                double riskPenalty = 0.0;
                int nearbyClusters = 0;
                if (lat.HasValue && lng.HasValue)
                {
                    nearbyClusters = clusters.Count(c => HaversineMeters(lat.Value, lng.Value, c.Lat, c.Lng) <= 300);
                    riskPenalty = Math.Min(25.0, nearbyClusters * 8.0);
                }

                double baseScore = 25.0;
                double total = Math.Clamp(Math.Round(baseScore + shelterScore + accessibilityScore + competitionScore - riskPenalty, 1), 0, 100);

                result.Add(new InvestmentScoreDto
                {
                    PremiseId = p.Id,
                    BuildingId = p.BuildingId,
                    Address = p.Building?.FullAddress ?? "Невідома адреса",
                    PremiseNumber = p.PremiseNumber,
                    Area = p.Area,
                    TotalScore = total,
                    HasShelter = p.Building?.HasShelter == true,
                    IsAccessible = p.IsInclusive,
                    NearestCompetitorMeters = nearestCompetitorMeters,
                    NearbyIssueClusters = nearbyClusters,
                    Breakdown = new InvestmentScoreBreakdownDto
                    {
                        BaseScore = baseScore,
                        ShelterBonus = shelterScore,
                        AccessibilityBonus = accessibilityScore,
                        CompetitionScore = competitionScore,
                        IssueClusterPenalty = riskPenalty
                    }
                });
            }

            return Ok(result.OrderByDescending(r => r.TotalScore).ToList());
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

    public class UpdateTenderStatusDto 
    { 
        public string Status { get; set; } = string.Empty; 
        public string? AdminResponse { get; set; } 
        public string? ProzorroLink { get; set; }
        public string? FinalPremiseStatus { get; set; }
    }

    public class InvestmentScoreDto
    {
        public int PremiseId { get; set; }
        public int BuildingId { get; set; }
        public string Address { get; set; } = string.Empty;
        public string PremiseNumber { get; set; } = string.Empty;
        public double? Area { get; set; }
        public double TotalScore { get; set; }
        public bool HasShelter { get; set; }
        public bool IsAccessible { get; set; }
        public double? NearestCompetitorMeters { get; set; }
        public int NearbyIssueClusters { get; set; }
        public InvestmentScoreBreakdownDto Breakdown { get; set; } = new();
    }

    public class InvestmentScoreBreakdownDto
    {
        public double BaseScore { get; set; }
        public double ShelterBonus { get; set; }
        public double AccessibilityBonus { get; set; }
        public double CompetitionScore { get; set; }
        public double IssueClusterPenalty { get; set; }
    }
}