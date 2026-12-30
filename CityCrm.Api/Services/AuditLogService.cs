using System.Security.Claims;
using System.Text.Json;
using CityCrm.Api.Data;
using CityCrm.Api.Entities;

namespace CityCrm.Api.Services
{
    public class AuditLogService
    {
        private readonly AppDbContext _context;

        public AuditLogService(AppDbContext context)
        {
            _context = context;
        }

        public async Task LogAsync(
            ClaimsPrincipal user,
            string entityType,
            int entityId,
            string action,
            object? oldValue = null,
            object? newValue = null)
        {
            int? userId = null;
            var idClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (int.TryParse(idClaim, out var parsedId))
            {
                userId = parsedId;
            }

            var log = new AuditLog
            {
                UserId = userId,
                EntityType = entityType,
                EntityId = entityId,
                Action = action,
                OldValueJson = oldValue == null ? null : JsonSerializer.Serialize(oldValue),
                NewValueJson = newValue == null ? null : JsonSerializer.Serialize(newValue),
                CreatedAt = DateTime.UtcNow
            };

            _context.AuditLogs.Add(log);
            await _context.SaveChangesAsync();
        }
    }
}