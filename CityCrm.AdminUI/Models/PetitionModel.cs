using System.ComponentModel.DataAnnotations;

namespace CityCrm.AdminUI.Models
{
    public class PetitionModel
    {
        public int Id { get; set; }
        public string TrackingNumber { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public int TargetSignatures { get; set; }
        public int CurrentSignatures { get; set; }
        public DateTime Deadline { get; set; }
        public string Status { get; set; } = "Pending";
        public string? ModerationComment { get; set; }
        public double? Lat { get; set; }
        public double? Lng { get; set; }
        public int? BuildingId { get; set; }
        public string? BuildingAddress { get; set; }
        public bool IsSynthetic { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? ReviewedAt { get; set; }

        public int ProgressPercent => TargetSignatures <= 0
            ? 0
            : Math.Min(100, (int)Math.Round((double)CurrentSignatures * 100 / TargetSignatures));

        public bool HasLocation => Lat.HasValue && Lng.HasValue;
    }

    public class BuildingOptionModel
    {
        public int Id { get; set; }
        public string Address { get; set; } = string.Empty;
        public double? Lat { get; set; }
        public double? Lng { get; set; }
    }

    public class CreatePetitionFormModel
    {
        [Required(ErrorMessage = "Вкажіть назву ініціативи")]
        [StringLength(200, MinimumLength = 5, ErrorMessage = "Назва має містити від 5 до 200 символів")]
        public string Title { get; set; } = string.Empty;

        [Required(ErrorMessage = "Оберіть категорію")]
        public string Category { get; set; } = string.Empty;

        [Required(ErrorMessage = "Опишіть суть ініціативи")]
        [StringLength(4000, MinimumLength = 20, ErrorMessage = "Опис має містити від 20 до 4000 символів")]
        public string Description { get; set; } = string.Empty;

        public int? BuildingId { get; set; }
        public double? Lat { get; set; }
        public double? Lng { get; set; }

        [Required(ErrorMessage = "Вкажіть ідентифікатор автора")]
        [StringLength(128, MinimumLength = 4, ErrorMessage = "Ідентифікатор має містити від 4 до 128 символів")]
        public string Identifier { get; set; } = string.Empty;

        [Required(ErrorMessage = "Введіть код підтвердження")]
        public string VerificationCode { get; set; } = string.Empty;
    }

    public class PetitionCreatedResponse
    {
        public int Id { get; set; }
        public string TrackingNumber { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public int CurrentSignatures { get; set; }
    }

    public class PetitionVoteResponse
    {
        public int PetitionId { get; set; }
        public int CurrentSignatures { get; set; }
        public int TargetSignatures { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }

    public static class PetitionUiHelper
    {
        public static readonly string[] Categories =
        [
            "Благоустрій",
            "Інфраструктура та дороги",
            "Транспорт",
            "ЖКГ та будівлі",
            "Безпека та укриття",
            "Екологія та озеленення",
            "Безбар'єрність",
            "Освіта та культура",
            "Інше"
        ];

        public static string GetStatusText(string status) => status switch
        {
            "Pending" => "На модерації",
            "Active" => "Збір підписів",
            "UnderReview" => "На розгляді",
            "Approved" => "Підтримано",
            "Rejected" => "Відхилено",
            "Expired" => "Прострочено",
            _ => "Невідомо"
        };

        public static string GetStatusBadgeClass(string status) => status switch
        {
            "Pending" => "bg-secondary",
            "Active" => "bg-primary",
            "UnderReview" => "bg-warning text-dark",
            "Approved" => "bg-success",
            "Rejected" => "bg-danger",
            "Expired" => "bg-dark",
            _ => "bg-secondary"
        };

        public static string GetStatusIcon(string status) => status switch
        {
            "Pending" => "bi-hourglass-split",
            "Active" => "bi-pen",
            "UnderReview" => "bi-search",
            "Approved" => "bi-check-circle-fill",
            "Rejected" => "bi-x-circle-fill",
            "Expired" => "bi-calendar-x",
            _ => "bi-question-circle"
        };

        public static string FormatLocalDate(DateTime utcDate, string format = "dd.MM.yyyy")
        {
            return DateTime.SpecifyKind(utcDate, DateTimeKind.Utc).ToLocalTime().ToString(format);
        }
    }
}