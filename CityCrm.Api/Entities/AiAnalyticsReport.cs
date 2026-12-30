namespace CityCrm.Api.Entities
{
    public class AiAnalyticsReport
    {
        public int Id { get; set; }
        public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
        public string Provider { get; set; } = string.Empty;
        public string ReportText { get; set; } = string.Empty;
        public bool IncludedSyntheticData { get; set; }
    }
}