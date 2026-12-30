using System.Security.Cryptography;
using CityCrm.Api.Data;
using CityCrm.Api.Entities;
using CityCrm.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite;
using NetTopologySuite.Geometries;
using Npgsql;

namespace CityCrm.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PetitionsController : ControllerBase
    {
        private static readonly HashSet<string> PublicStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            "Active", "UnderReview", "Approved", "Expired"
        };

        private static readonly HashSet<string> AllowedStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            "Pending", "Active", "UnderReview", "Approved", "Rejected", "Expired"
        };

        private readonly AppDbContext _context;
        private readonly IIdentityVerifier _identityVerifier;
        private readonly IConfiguration _configuration;
        private readonly AuditLogService _audit;
        private readonly GeometryFactory _geometryFactory;

        public PetitionsController(
            AppDbContext context,
            IIdentityVerifier identityVerifier,
            IConfiguration configuration,
            AuditLogService audit)
        {
            _context = context;
            _identityVerifier = identityVerifier;
            _configuration = configuration;
            _audit = audit;
            _geometryFactory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<PetitionDto>>> GetPublicPetitions(
            [FromQuery] string? status = null,
            [FromQuery] string? category = null,
            [FromQuery] string? search = null,
            [FromQuery] bool includeSynthetic = false,
            CancellationToken cancellationToken = default)
        {
            var query = _context.Petitions
                .AsNoTracking()
                .Include(p => p.Building)
                .ThenInclude(b => b!.Street)
                .Where(p => PublicStatuses.Contains(p.Status));

            if (!includeSynthetic)
            {
                query = query.Where(p => !p.IsSynthetic);
            }

            if (!string.IsNullOrWhiteSpace(category))
            {
                var cat = category.Trim();
                query = query.Where(p => p.Category == cat);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(p =>
                    p.Title.ToLower().Contains(term) ||
                    p.Description.ToLower().Contains(term) ||
                    p.TrackingNumber.ToLower().Contains(term) ||
                    p.Category.ToLower().Contains(term));
            }

            var items = await query
                .OrderByDescending(p => p.CurrentSignatures)
                .ThenByDescending(p => p.CreatedAt)
                .ToListAsync(cancellationToken);

            var now = DateTime.UtcNow;
            var dtos = items.Select(p => MapToDto(p, now));

            if (!string.IsNullOrWhiteSpace(status))
            {
                var normalized = status.Trim();
                dtos = dtos.Where(d => string.Equals(d.Status, normalized, StringComparison.OrdinalIgnoreCase));
            }

            return Ok(dtos.ToList());
        }

        [HttpGet("buildings")]
        public async Task<ActionResult<IEnumerable<BuildingOptionDto>>> GetBuildingOptions(CancellationToken cancellationToken = default)
        {
            var buildings = await _context.Buildings
                .AsNoTracking()
                .Include(b => b.Street)
                .ToListAsync(cancellationToken);

            var result = buildings
                .Select(b =>
                {
                    var centroid = b.Location?.Centroid;
                    return new BuildingOptionDto
                    {
                        Id = b.Id,
                        Address = b.FullAddress,
                        Lat = centroid?.Y,
                        Lng = centroid?.X
                    };
                })
                .OrderBy(o => o.Address)
                .ToList();

            return Ok(result);
        }

        [HttpGet("tracking/{trackingNumber}")]
        public async Task<ActionResult<PetitionDto>> GetByTrackingNumber(string trackingNumber, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(trackingNumber))
            {
                return BadRequest(new { message = "Вкажіть номер петиції." });
            }

            var code = trackingNumber.Trim().ToUpperInvariant();
            var petition = await _context.Petitions
                .AsNoTracking()
                .Include(p => p.Building)
                .ThenInclude(b => b!.Street)
                .FirstOrDefaultAsync(p => p.TrackingNumber.ToUpper() == code, cancellationToken);

            if (petition == null)
            {
                return NotFound(new { message = "Петицію з таким кодом не знайдено." });
            }

            return Ok(MapToDto(petition, DateTime.UtcNow));
        }

        [HttpPost]
        public async Task<ActionResult> CreatePetition([FromBody] CreatePetitionDto dto, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(dto.Title) || dto.Title.Trim().Length < 5 || dto.Title.Trim().Length > 200)
            {
                return BadRequest(new { message = "Назва має містити від 5 до 200 символів." });
            }

            if (string.IsNullOrWhiteSpace(dto.Description) || dto.Description.Trim().Length < 20 || dto.Description.Trim().Length > 4000)
            {
                return BadRequest(new { message = "Опис має містити від 20 до 4000 символів." });
            }

            if (string.IsNullOrWhiteSpace(dto.Category) || dto.Category.Trim().Length > 100)
            {
                return BadRequest(new { message = "Оберіть коректну категорію." });
            }

            if (string.IsNullOrWhiteSpace(dto.Identifier) || string.IsNullOrWhiteSpace(dto.VerificationCode))
            {
                return BadRequest(new { message = "Для подачі петиції потрібна верифікація автора (ідентифікатор та код підтвердження)." });
            }

            if (dto.Lat.HasValue != dto.Lng.HasValue)
            {
                return BadRequest(new { message = "Вкажіть одночасно широту та довготу або залиште обидва поля порожніми." });
            }

            Point? location = null;
            if (dto.Lat.HasValue && dto.Lng.HasValue)
            {
                if (dto.Lat.Value < -90 || dto.Lat.Value > 90 || dto.Lng.Value < -180 || dto.Lng.Value > 180)
                {
                    return BadRequest(new { message = "Некоректні географічні координати." });
                }

                location = _geometryFactory.CreatePoint(new Coordinate(dto.Lng.Value, dto.Lat.Value));
            }

            if (dto.BuildingId.HasValue)
            {
                var building = await _context.Buildings
                    .AsNoTracking()
                    .FirstOrDefaultAsync(b => b.Id == dto.BuildingId.Value, cancellationToken);

                if (building == null)
                {
                    return BadRequest(new { message = "Обрану будівлю не знайдено в реєстрі." });
                }

                if (location == null && building.Location != null)
                {
                    var centroid = building.Location.Centroid;
                    location = _geometryFactory.CreatePoint(new Coordinate(centroid.X, centroid.Y));
                }
            }

            var defaultTarget = _configuration.GetValue<int?>("Petitions:DefaultTargetSignatures") ?? 100;
            var defaultDays = _configuration.GetValue<int?>("Petitions:DefaultDurationDays") ?? 90;
            var now = DateTime.UtcNow;

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

            var petition = new Petition
            {
                TrackingNumber = await GenerateUniqueTrackingNumberAsync(cancellationToken),
                Title = dto.Title.Trim(),
                Description = dto.Description.Trim(),
                Category = dto.Category.Trim(),
                TargetSignatures = defaultTarget,
                CurrentSignatures = 0,
                Deadline = now.AddDays(defaultDays),
                Status = "Pending",
                Location = location,
                BuildingId = dto.BuildingId,
                IsSynthetic = false,
                CreatedAt = now
            };

            _context.Petitions.Add(petition);
            await _context.SaveChangesAsync(cancellationToken);

            var verification = await _identityVerifier.VerifyAsync(
                new VerificationRequest(petition.Id, dto.Identifier, dto.VerificationCode),
                cancellationToken);

            if (!verification.IsVerified || string.IsNullOrWhiteSpace(verification.VoterHash))
            {
                await transaction.RollbackAsync(cancellationToken);
                return BadRequest(new { message = verification.ErrorMessage ?? "Помилка верифікації автора." });
            }

            petition.AuthorHash = verification.VoterHash;
            petition.CurrentSignatures = 1;

            _context.PetitionVotes.Add(new PetitionVote
            {
                PetitionId = petition.Id,
                VoterHash = verification.VoterHash,
                VerificationProvider = _identityVerifier.ProviderName,
                CreatedAt = now
            });

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Ok(new
            {
                id = petition.Id,
                trackingNumber = petition.TrackingNumber,
                status = petition.Status,
                currentSignatures = petition.CurrentSignatures
            });
        }

        [HttpPost("{id}/vote")]
        public async Task<ActionResult> VoteOnPetition(int id, [FromBody] VotePetitionDto dto, CancellationToken cancellationToken = default)
        {
            var petition = await _context.Petitions
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

            if (petition == null)
            {
                return NotFound(new { message = "Петицію не знайдено." });
            }

            if (petition.Status != "Active")
            {
                return BadRequest(new { message = "Голосування доступне лише для активних петицій." });
            }

            if (petition.Deadline < DateTime.UtcNow)
            {
                return BadRequest(new { message = "Термін збору підписів завершився." });
            }

            var verification = await _identityVerifier.VerifyAsync(
                new VerificationRequest(id, dto.Identifier ?? string.Empty, dto.VerificationCode),
                cancellationToken);

            if (!verification.IsVerified || string.IsNullOrWhiteSpace(verification.VoterHash))
            {
                return BadRequest(new { message = verification.ErrorMessage ?? "Помилка верифікації." });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

            var alreadyVoted = await _context.PetitionVotes
                .AsNoTracking()
                .AnyAsync(v => v.PetitionId == id && v.VoterHash == verification.VoterHash, cancellationToken);

            if (alreadyVoted)
            {
                return Conflict(new { message = "Ви вже підтримали цю петицію." });
            }

            var vote = new PetitionVote
            {
                PetitionId = id,
                VoterHash = verification.VoterHash,
                VerificationProvider = _identityVerifier.ProviderName,
                CreatedAt = DateTime.UtcNow
            };

            try
            {
                _context.PetitionVotes.Add(vote);
                await _context.SaveChangesAsync(cancellationToken);

                var affected = await _context.Petitions
                    .Where(p => p.Id == id && p.Status == "Active" && p.Deadline >= DateTime.UtcNow)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(p => p.CurrentSignatures, p => p.CurrentSignatures + 1), cancellationToken);

                if (affected == 0)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return BadRequest(new { message = "Збір підписів для цієї петиції вже завершено." });
                }

                var updated = await _context.Petitions
                    .AsNoTracking()
                    .Where(p => p.Id == id)
                    .Select(p => new { p.CurrentSignatures, p.TargetSignatures, p.Status })
                    .FirstAsync(cancellationToken);

                var finalStatus = updated.Status;
                if (updated.Status == "Active" && updated.CurrentSignatures >= updated.TargetSignatures)
                {
                    await _context.Petitions
                        .Where(p => p.Id == id && p.Status == "Active")
                        .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, "UnderReview"), cancellationToken);
                    finalStatus = "UnderReview";
                }

                await transaction.CommitAsync(cancellationToken);

                return Ok(new
                {
                    petitionId = id,
                    currentSignatures = updated.CurrentSignatures,
                    targetSignatures = updated.TargetSignatures,
                    status = finalStatus,
                    message = finalStatus == "UnderReview"
                        ? "Ваш голос враховано! Петиція набрала потрібну кількість підписів і перейшла на розгляд."
                        : "Ваш голос успішно враховано!"
                });
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException pgEx && pgEx.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Conflict(new { message = "Ви вже підтримали цю петицію." });
            }
        }

        [Authorize(Roles = "GrandAdmin, Admin")]
        [HttpGet("admin")]
        public async Task<ActionResult<IEnumerable<PetitionDto>>> GetAllPetitionsForAdmin(
            [FromQuery] bool includeSynthetic = true,
            CancellationToken cancellationToken = default)
        {
            var query = _context.Petitions
                .AsNoTracking()
                .Include(p => p.Building)
                .ThenInclude(b => b!.Street)
                .AsQueryable();

            if (!includeSynthetic)
            {
                query = query.Where(p => !p.IsSynthetic);
            }

            var items = await query
                .OrderByDescending(p => p.CreatedAt)
                .ToListAsync(cancellationToken);

            var now = DateTime.UtcNow;
            return Ok(items.Select(p => MapToDto(p, now)).ToList());
        }

        [Authorize(Roles = "GrandAdmin, Admin")]
        [HttpPut("{id}/status")]
        public async Task<ActionResult<PetitionDto>> UpdateStatus(
            int id,
            [FromBody] UpdatePetitionStatusDto dto,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(dto.Status) || !AllowedStatuses.Contains(dto.Status.Trim()))
            {
                return BadRequest(new { message = "Некоректний статус петиції." });
            }

            var targetStatus = AllowedStatuses.First(s => string.Equals(s, dto.Status.Trim(), StringComparison.OrdinalIgnoreCase));
            var comment = string.IsNullOrWhiteSpace(dto.ModerationComment) ? null : dto.ModerationComment.Trim();

            if (targetStatus == "Rejected" && string.IsNullOrWhiteSpace(comment))
            {
                return BadRequest(new { message = "При відхиленні петиції обов'язково вкажіть причину." });
            }

            var petition = await _context.Petitions
                .Include(p => p.Building)
                .ThenInclude(b => b!.Street)
                .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

            if (petition == null)
            {
                return NotFound(new { message = "Петицію не знайдено." });
            }

            var oldState = new { petition.Status, petition.ModerationComment };

            var wasPending = petition.Status == "Pending";
            var now = DateTime.UtcNow;

            if (wasPending && targetStatus == "Active")
            {
                var defaultDays = _configuration.GetValue<int?>("Petitions:DefaultDurationDays") ?? 90;
                petition.Deadline = now.AddDays(defaultDays);
            }

            petition.Status = targetStatus;
            petition.ModerationComment = comment;
            petition.ReviewedAt = now;

            await _context.SaveChangesAsync(cancellationToken);

            await _audit.LogAsync(
                User,
                "Petition",
                id,
                "StatusChange",
                oldState,
                new { petition.Status, petition.ModerationComment });

            return Ok(MapToDto(petition, now));
        }

        [Authorize(Roles = "GrandAdmin")]
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeletePetition(int id, CancellationToken cancellationToken = default)
        {
            var petition = await _context.Petitions.FindAsync(new object[] { id }, cancellationToken);
            if (petition == null)
            {
                return NotFound(new { message = "Петицію не знайдено." });
            }

            if (!petition.IsSynthetic)
            {
                return BadRequest(new { message = "Жорстке видалення реальних петицій заборонено. Використовуйте статус Rejected із вказанням причини." });
            }

            _context.Petitions.Remove(petition);
            await _context.SaveChangesAsync(cancellationToken);
            return NoContent();
        }

        private async Task<string> GenerateUniqueTrackingNumberAsync(CancellationToken cancellationToken)
        {
            var prefix = $"PET-{DateTime.UtcNow:yyMM}";
            for (var attempt = 0; attempt < 10; attempt++)
            {
                var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(2));
                var candidate = $"{prefix}-{suffix}";
                var exists = await _context.Petitions.AnyAsync(p => p.TrackingNumber == candidate, cancellationToken);
                if (!exists)
                {
                    return candidate;
                }
            }

            return $"{prefix}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4))}";
        }

        private static PetitionDto MapToDto(Petition p, DateTime now)
        {
            var effectiveStatus = p.Status == "Active" && p.Deadline < now && p.CurrentSignatures < p.TargetSignatures
                ? "Expired"
                : p.Status;

            return new PetitionDto
            {
                Id = p.Id,
                TrackingNumber = p.TrackingNumber,
                Title = p.Title,
                Description = p.Description,
                Category = p.Category,
                TargetSignatures = p.TargetSignatures,
                CurrentSignatures = p.CurrentSignatures,
                Deadline = p.Deadline,
                Status = effectiveStatus,
                ModerationComment = p.ModerationComment,
                Lat = p.Location?.Y,
                Lng = p.Location?.X,
                BuildingId = p.BuildingId,
                BuildingAddress = p.Building?.FullAddress,
                IsSynthetic = p.IsSynthetic,
                CreatedAt = p.CreatedAt,
                ReviewedAt = p.ReviewedAt
            };
        }
    }

    public class PetitionDto
    {
        public int Id { get; set; }
        public string TrackingNumber { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public int TargetSignatures { get; set; }
        public int CurrentSignatures { get; set; }
        public DateTime Deadline { get; set; }
        public string Status { get; set; } = string.Empty;
        public string? ModerationComment { get; set; }
        public double? Lat { get; set; }
        public double? Lng { get; set; }
        public int? BuildingId { get; set; }
        public string? BuildingAddress { get; set; }
        public bool IsSynthetic { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? ReviewedAt { get; set; }
    }

    public class BuildingOptionDto
    {
        public int Id { get; set; }
        public string Address { get; set; } = string.Empty;
        public double? Lat { get; set; }
        public double? Lng { get; set; }
    }

    public class CreatePetitionDto
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public double? Lat { get; set; }
        public double? Lng { get; set; }
        public int? BuildingId { get; set; }
        public string? Identifier { get; set; }
        public string? VerificationCode { get; set; }
    }

    public class VotePetitionDto
    {
        public string? Identifier { get; set; }
        public string? VerificationCode { get; set; }
    }

    public class UpdatePetitionStatusDto
    {
        public string Status { get; set; } = string.Empty;
        public string? ModerationComment { get; set; }
    }
}