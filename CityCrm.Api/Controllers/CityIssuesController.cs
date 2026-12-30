using CityCrm.Api.Data;
using CityCrm.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CityCrm.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CityIssuesController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;

        public CityIssuesController(AppDbContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        [HttpPost]
        public async Task<ActionResult> CreateIssue(CityIssue issue)
        {
            issue.Status = "New";
            issue.CreatedAt = DateTime.UtcNow;
            
            var random = new Random();
            issue.TrackingNumber = $"INC-{DateTime.UtcNow:yyMM}-{random.Next(1000, 9999)}";

            _context.CityIssues.Add(issue);
            await _context.SaveChangesAsync();

            return Ok(new { id = issue.Id, trackingNumber = issue.TrackingNumber });
        }

        [HttpPost("upload-photo")]
        public async Task<IActionResult> UploadPhoto(IFormFile file, CancellationToken cancellationToken)
        {
            if (file == null || file.Length == 0)
            {
                return BadRequest(new { message = "Файл не передано." });
            }

            if (file.Length > 10 * 1024 * 1024)
            {
                return BadRequest(new { message = "Максимальний розмір файлу - 10 МБ." });
            }

            var apiKey = _configuration["ImgBB:ApiKey"];
            if (string.IsNullOrWhiteSpace(apiKey) || apiKey == "Set_In_User_Secrets")
            {
                return StatusCode(500, new { message = "Не налаштовано ImgBB:ApiKey." });
            }

            using var memoryStream = new MemoryStream();
            await file.CopyToAsync(memoryStream, cancellationToken);
            var base64String = Convert.ToBase64String(memoryStream.ToArray());

            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                { "image", base64String }
            });

            using var externalClient = new HttpClient();
            var response = await externalClient.PostAsync($"https://api.imgbb.com/1/upload?key={apiKey}", content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return StatusCode((int)response.StatusCode, new { message = "Помилка сервера зображень." });
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("success", out var successProp) && successProp.GetBoolean() &&
                root.TryGetProperty("data", out var dataProp) &&
                dataProp.TryGetProperty("url", out var urlProp))
            {
                return Ok(new { url = urlProp.GetString() });
            }

            return StatusCode(500, new { message = "Не вдалося отримати посилання від ImgBB." });
        }

        [HttpGet("tracking/{trackingNumber}")]
        public async Task<ActionResult> GetByTrackingNumber(string trackingNumber)
        {
            var issue = await _context.CityIssues.FirstOrDefaultAsync(i => i.TrackingNumber == trackingNumber);
            if (issue == null) return NotFound(new { message = "Інцидент не знайдено" });

            return Ok(issue);
        }

        [HttpPut("{id}/rate")]
        public async Task<IActionResult> RateIssue(int id, [FromBody] RateDto dto)
        {
            var issue = await _context.CityIssues.FindAsync(id);
            if (issue == null) return NotFound();

            if (issue.Status != "Resolved")
                return BadRequest("Оцінити можна лише вирішену проблему.");

            issue.UserRating = dto.Rating;
            await _context.SaveChangesAsync();

            return NoContent();
        }

        [HttpGet("map")]
        public async Task<ActionResult> GetIssuesForMap(
            [FromQuery] string? bbox,
            [FromQuery] bool includeSynthetic = false)
        {
            var query = _context.CityIssues.Where(i => i.Status != "Rejected").AsQueryable();

            if (!includeSynthetic)
                query = query.Where(i => !i.IsSynthetic);

            if (!string.IsNullOrWhiteSpace(bbox))
            {
                var coords = bbox.Split(',');
                if (coords.Length == 4 &&
                    double.TryParse(coords[0], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double minLng) &&
                    double.TryParse(coords[1], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double minLat) &&
                    double.TryParse(coords[2], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double maxLng) &&
                    double.TryParse(coords[3], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double maxLat))
                {
                    query = query.Where(i => i.Lat >= minLat && i.Lat <= maxLat && i.Lng >= minLng && i.Lng <= maxLng);
                }
            }

            var issues = await query
                .Select(i => new {
                    i.Id, i.Lat, i.Lng, i.Category, i.Status, i.Description, i.CreatedAt, i.IsSynthetic
                })
                .ToListAsync();

            return Ok(issues);
        }

        [Authorize(Roles = "GrandAdmin, Admin")]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<CityIssue>>> GetAllIssues([FromQuery] bool includeSynthetic = true)
        {
            var query = _context.CityIssues.AsQueryable();

            if (!includeSynthetic)
                query = query.Where(i => !i.IsSynthetic);

            return await query
                .OrderByDescending(i => i.CreatedAt)
                .ToListAsync();
        }

        [Authorize(Roles = "GrandAdmin, Admin")]
        [HttpPut("{id}/status")]
        public async Task<IActionResult> UpdateStatus(int id, [FromBody] UpdateStatusDto dto)
        {
            var issue = await _context.CityIssues.FindAsync(id);
            if (issue == null) return NotFound();

            issue.Status = dto.Status;
            issue.AdminResponse = dto.AdminResponse;

            if (dto.Status == "Resolved")
                issue.ResolvedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            return NoContent();
        }
    }

    public class RateDto { public int Rating { get; set; } }
    public class UpdateStatusDto { public string Status { get; set; } = string.Empty; public string? AdminResponse { get; set; } }
}