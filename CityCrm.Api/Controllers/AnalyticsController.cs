using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CityCrm.Api.Data;
using CityCrm.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CityCrm.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "GrandAdmin, Admin")]
    public class AnalyticsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;

        public AnalyticsController(AppDbContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        [HttpGet("summary")]
        public async Task<ActionResult<AnalyticsSummaryDto>> GetSummary(
            [FromQuery] bool includeSynthetic = true,
            CancellationToken cancellationToken = default)
        {
            var buildings = await _context.Buildings.AsNoTracking().ToListAsync(cancellationToken);
            var premises = await _context.Premises.AsNoTracking().ToListAsync(cancellationToken);

            var issuesQuery = _context.CityIssues.AsNoTracking();
            var petitionsQuery = _context.Petitions.AsNoTracking();
            var clustersQuery = _context.IssueClusters.AsNoTracking()
                .Include(c => c.LinkedBuilding)
                .ThenInclude(b => b!.Street)
                .AsQueryable();

            if (!includeSynthetic)
            {
                issuesQuery = issuesQuery.Where(i => !i.IsSynthetic);
                petitionsQuery = petitionsQuery.Where(p => !p.IsSynthetic);
                clustersQuery = clustersQuery.Where(c => !c.IsSyntheticRun);
            }

            var issues = await issuesQuery.ToListAsync(cancellationToken);
            var petitions = await petitionsQuery.ToListAsync(cancellationToken);
            var topClusters = await clustersQuery
                .OrderByDescending(c => c.PriorityScore)
                .Take(10)
                .ToListAsync(cancellationToken);

            var resolvedWithRating = issues.Where(i => i.Status == "Resolved" && i.UserRating.HasValue).ToList();
            var resolvedWithDates = issues.Where(i => i.Status == "Resolved" && i.ResolvedAt.HasValue).ToList();

            var summary = new AnalyticsSummaryDto
            {
                TotalBuildings = buildings.Count,
                BuildingsWithShelter = buildings.Count(b => b.HasShelter),
                EmergencyOrAbandonedBuildings = buildings.Count(b =>
                    b.Condition.Contains("Аварійн", StringComparison.OrdinalIgnoreCase) ||
                    b.Condition.Contains("Занедбан", StringComparison.OrdinalIgnoreCase)),
                TotalPremises = premises.Count,
                MunicipalVacantPremises = premises.Count(p => p.Ownership == "Комунальна" && p.Status == "Вільне"),
                InclusivePremises = premises.Count(p => p.IsInclusive),
                PublicCommercePremises = premises.Count(p => p.IsPublicVisible && p.Type == "Комерційна"),
                TotalIssues = issues.Count,
                NewIssues = issues.Count(i => i.Status == "New"),
                InProgressIssues = issues.Count(i => i.Status == "InProgress"),
                ResolvedIssues = issues.Count(i => i.Status == "Resolved"),
                AvgIssueRating = resolvedWithRating.Any()
                    ? Math.Round(resolvedWithRating.Average(i => i.UserRating!.Value), 2)
                    : 0,
                AvgResolutionDays = resolvedWithDates.Any()
                    ? Math.Round(resolvedWithDates.Average(i => Math.Max(0, (i.ResolvedAt!.Value - i.CreatedAt).TotalDays)), 1)
                    : 0,
                TotalPetitions = petitions.Count,
                ActivePetitions = petitions.Count(p => p.Status == "Active"),
                UnderReviewPetitions = petitions.Count(p => p.Status == "UnderReview"),
                ApprovedPetitions = petitions.Count(p => p.Status == "Approved"),
                TotalClusters = await clustersQuery.CountAsync(cancellationToken),
                IssuesByCategory = issues
                    .GroupBy(i => string.IsNullOrWhiteSpace(i.Category) ? "Інше" : i.Category)
                    .Select(g => new ChartMetricItemDto
                    {
                        Label = g.Key,
                        Count = g.Count()
                    })
                    .OrderByDescending(x => x.Count)
                    .ToList(),
                TopClusters = topClusters.Select(c => new ClusterSummaryItemDto
                {
                    Id = c.Id,
                    AutoTitle = c.AutoTitle,
                    ClusterType = c.ClusterType,
                    PriorityScore = c.PriorityScore,
                    PriorityBreakdownJson = c.PriorityBreakdownJson,
                    IncidentsCount = c.IncidentsCount,
                    PetitionsCount = c.PetitionsCount,
                    TotalVotes = c.TotalVotes,
                    LinkedBuildingAddress = c.LinkedBuilding?.FullAddress,
                    Lat = c.Centroid?.Y,
                    Lng = c.Centroid?.X
                }).ToList()
            };

            return Ok(summary);
        }

        [HttpGet("export/csv")]
        public async Task<IActionResult> ExportClustersCsv(
            [FromQuery] bool includeSynthetic = true,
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

            var clusters = await query
                .OrderByDescending(c => c.PriorityScore)
                .ToListAsync(cancellationToken);

            var sb = new StringBuilder();
            sb.AppendLine("Id,ClusterType,AutoTitle,PriorityScore,IncidentsCount,PetitionsCount,TotalVotes,LinkedBuildingAddress,Lat,Lng");

            foreach (var c in clusters)
            {
                var title = (c.AutoTitle ?? "").Replace("\"", "\"\"");
                var addr = (c.LinkedBuilding?.FullAddress ?? "").Replace("\"", "\"\"");
                var lat = c.Centroid?.Y.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
                var lng = c.Centroid?.X.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
                sb.AppendLine($"{c.Id},{c.ClusterType},\"{title}\",{c.PriorityScore.ToString(System.Globalization.CultureInfo.InvariantCulture)},{c.IncidentsCount},{c.PetitionsCount},{c.TotalVotes},\"{addr}\",{lat},{lng}");
            }

            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return File(bytes, "text/csv; charset=utf-8", "citycrm_clusters_export.csv");
        }

        [HttpGet("export/json")]
        public async Task<IActionResult> ExportAnalyticsJson(
            [FromQuery] bool includeSynthetic = true,
            CancellationToken cancellationToken = default)
        {
            var summaryAction = await GetSummary(includeSynthetic, cancellationToken);
            if (summaryAction.Result is not OkObjectResult ok || ok.Value is not AnalyticsSummaryDto summary)
            {
                return StatusCode(500, new { message = "Не вдалося зібрати агреговані метрики." });
            }

            var premises = await _context.Premises
                .AsNoTracking()
                .Include(p => p.Building)
                .ThenInclude(b => b!.Street)
                .Where(p => p.Ownership == "Комунальна" && p.Status == "Вільне" && p.Type == "Комерційна")
                .Select(p => new
                {
                    p.Id,
                    Address = p.Building != null ? p.Building.FullAddress : "Невідома адреса",
                    p.PremiseNumber,
                    p.Area,
                    p.IsInclusive,
                    HasShelter = p.Building != null && p.Building.HasShelter
                })
                .ToListAsync(cancellationToken);

            var payload = new
            {
                ExportedAt = DateTime.UtcNow,
                IncludedSyntheticData = includeSynthetic,
                Summary = summary,
                VacantMunicipalPremises = premises
            };

            var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });

            var bytes = Encoding.UTF8.GetBytes(json);
            return File(bytes, "application/json; charset=utf-8", "citycrm_analytics_export.json");
        }

        [HttpGet("ai-report/latest")]
        public async Task<ActionResult<AiReportResponseDto>> GetLatestAiReport(
            [FromQuery] bool includeSynthetic = true,
            CancellationToken cancellationToken = default)
        {
            var latest = await _context.AiAnalyticsReports
                .AsNoTracking()
                .Where(r => r.IncludedSyntheticData == includeSynthetic)
                .OrderByDescending(r => r.GeneratedAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (latest == null)
            {
                return NoContent();
            }

            return Ok(new AiReportResponseDto
            {
                GeneratedAt = latest.GeneratedAt,
                Provider = latest.Provider,
                ReportText = latest.ReportText,
                IncludedSyntheticData = latest.IncludedSyntheticData
            });
        }

        [HttpPost("ai-report")]
        public async Task<ActionResult<AiReportResponseDto>> GenerateAiReport(
            [FromQuery] bool includeSynthetic = true,
            CancellationToken cancellationToken = default)
        {
            var summaryAction = await GetSummary(includeSynthetic, cancellationToken);
            if (summaryAction.Result is not OkObjectResult ok || ok.Value is not AnalyticsSummaryDto summary)
            {
                return StatusCode(500, new { message = "Не вдалося зібрати агреговані метрики." });
            }

            var apiKey = _configuration["Groq:ApiKey"];
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return BadRequest(new { message = "Не налаштовано Groq:ApiKey у секретах або змінних оточення." });
            }

            var top5Text = string.Join("\n", summary.TopClusters.Take(5).Select((c, idx) =>
                $"{idx + 1}. [{c.ClusterType}] {c.AutoTitle} | PriorityScore: {c.PriorityScore}/100 | Інцидентів: {c.IncidentsCount}, Петицій: {c.PetitionsCount}, Голосів: {c.TotalVotes}"));

            var prompt =
                "Ти муніципальний аналітик. Напиши короткий структурований аналітичний звіт українською мовою (до 200 слів) для керівництва міста виключно на основі цих агрегованих даних (жодних персональних даних не передано):\n" +
                $"Будівель у реєстрі: {summary.TotalBuildings} (з укриттям: {summary.BuildingsWithShelter}, аварійних/занедбаних: {summary.EmergencyOrAbandonedBuildings}).\n" +
                $"Приміщень: {summary.TotalPremises} (вільних комунальних: {summary.MunicipalVacantPremises}, безбар'єрних: {summary.InclusivePremises}).\n" +
                $"Інцидентів: {summary.TotalIssues} (нових: {summary.NewIssues}, в роботі: {summary.InProgressIssues}, вирішено: {summary.ResolvedIssues}, сер. оцінка: {summary.AvgIssueRating}/5, сер. час закриття: {summary.AvgResolutionDays} дн.).\n" +
                $"Петицій: {summary.TotalPetitions} (активних: {summary.ActivePetitions}, на розгляді: {summary.UnderReviewPetitions}, підтримано: {summary.ApprovedPetitions}).\n" +
                $"Знайдено системних кластерів: {summary.TotalClusters}.\n" +
                $"Топ-5 кластерів:\n{top5Text}\n\n" +
                "Виділи: (1) Ключові ризики, (2) Топ-2 пріоритетні напрямки для виїзної інспекції, (3) Коротку рекомендацію щодо управління комунальними ресурсами.";

            var payload = new
            {
                model = "openai/gpt-oss-20b",
                messages = new[]
                {
                    new { role = "system", content = "Ти стислий муніципальний аналітик. Відповідай українською, без води та вигаданих цифр. Пиши звичайним текстом із короткими абзацами та нумерованими пунктами. Не використовуй markdown-таблиці, символи решітки (#) або подвійні зірочки (**)." },
                    new { role = "user", content = prompt }
                },
                temperature = 0.2
            };

            using var client = new HttpClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            var response = await client.PostAsync("https://api.groq.com/openai/v1/chat/completions", content, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var errBody = await response.Content.ReadAsStringAsync(cancellationToken);
                return StatusCode((int)response.StatusCode, new { message = $"Помилка Groq API: {errBody}" });
            }

            var rawJson = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(rawJson);
            var reportText = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString() ?? "";

            reportText = reportText
                .Replace("**", "")
                .Replace("##", "")
                .Replace("#", "")
                .Trim();

            var saved = new AiAnalyticsReport
            {
                GeneratedAt = DateTime.UtcNow,
                Provider = "Groq (openai/gpt-oss-20b)",
                ReportText = reportText,
                IncludedSyntheticData = includeSynthetic
            };
            _context.AiAnalyticsReports.Add(saved);
            await _context.SaveChangesAsync(cancellationToken);

            return Ok(new AiReportResponseDto
            {
                GeneratedAt = saved.GeneratedAt,
                Provider = saved.Provider,
                ReportText = saved.ReportText,
                IncludedSyntheticData = saved.IncludedSyntheticData
            });
        }
    }

    public class AnalyticsSummaryDto
    {
        public int TotalBuildings { get; set; }
        public int BuildingsWithShelter { get; set; }
        public int EmergencyOrAbandonedBuildings { get; set; }
        public int TotalPremises { get; set; }
        public int MunicipalVacantPremises { get; set; }
        public int InclusivePremises { get; set; }
        public int PublicCommercePremises { get; set; }
        public int TotalIssues { get; set; }
        public int NewIssues { get; set; }
        public int InProgressIssues { get; set; }
        public int ResolvedIssues { get; set; }
        public double AvgIssueRating { get; set; }
        public double AvgResolutionDays { get; set; }
        public int TotalPetitions { get; set; }
        public int ActivePetitions { get; set; }
        public int UnderReviewPetitions { get; set; }
        public int ApprovedPetitions { get; set; }
        public int TotalClusters { get; set; }
        public List<ChartMetricItemDto> IssuesByCategory { get; set; } = new();
        public List<ClusterSummaryItemDto> TopClusters { get; set; } = new();
    }

    public class ChartMetricItemDto
    {
        public string Label { get; set; } = string.Empty;
        public int Count { get; set; }
    }

    public class ClusterSummaryItemDto
    {
        public int Id { get; set; }
        public string AutoTitle { get; set; } = string.Empty;
        public string ClusterType { get; set; } = string.Empty;
        public double PriorityScore { get; set; }
        public string PriorityBreakdownJson { get; set; } = "{}";
        public int IncidentsCount { get; set; }
        public int PetitionsCount { get; set; }
        public int TotalVotes { get; set; }
        public string? LinkedBuildingAddress { get; set; }
        public double? Lat { get; set; }
        public double? Lng { get; set; }
    }

    public class AiReportResponseDto
    {
        public DateTime GeneratedAt { get; set; }
        public string Provider { get; set; } = string.Empty;
        public string ReportText { get; set; } = string.Empty;
        public bool IncludedSyntheticData { get; set; }
    }
}