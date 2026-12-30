using CityCrm.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CityCrm.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "GrandAdmin")]
    public class AuditLogsController : ControllerBase
    {
        private readonly AppDbContext _context;

        public AuditLogsController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GetLogs(
            [FromQuery] string? entityType = null,
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null,
            [FromQuery] int limit = 200)
        {
            var query = _context.AuditLogs.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(entityType))
            {
                query = query.Where(a => a.EntityType == entityType);
            }

            if (from.HasValue)
            {
                query = query.Where(a => a.CreatedAt >= DateTime.SpecifyKind(from.Value, DateTimeKind.Utc));
            }

            if (to.HasValue)
            {
                var endOfDay = DateTime.SpecifyKind(to.Value.Date.AddDays(1), DateTimeKind.Utc);
                query = query.Where(a => a.CreatedAt < endOfDay);
            }

            var logs = await query
                .OrderByDescending(a => a.CreatedAt)
                .Take(Math.Clamp(limit, 1, 500))
                .ToListAsync();

            var userIds = logs.Where(l => l.UserId.HasValue).Select(l => l.UserId!.Value).Distinct().ToList();
            var usersMap = await _context.Users
                .AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.Username);

            var result = logs.Select(l => new
            {
                l.Id,
                l.UserId,
                Username = l.UserId.HasValue && usersMap.TryGetValue(l.UserId.Value, out var name) ? name : "system",
                l.EntityType,
                l.EntityId,
                l.Action,
                l.OldValueJson,
                l.NewValueJson,
                l.CreatedAt
            });

            return Ok(result);
        }
    }
}