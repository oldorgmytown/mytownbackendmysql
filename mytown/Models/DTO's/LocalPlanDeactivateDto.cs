using System.ComponentModel.DataAnnotations;

namespace mytown.Models.DTO_s
{
    public class LocalPlanDeactivateDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Transporter id is required.")]
        public int TransporterRegId { get; set; }

        [Range(1, 12, ErrorMessage = "Month must be between 1 and 12.")]
        public int? Month { get; set; }

        [Range(2020, 2100, ErrorMessage = "Enter a valid year.")]
        public int? Year { get; set; }
    }

    public class BlockedSlotDto
    {
        public int SlotId { get; set; }
        public string SlotDate { get; set; } = "";     // "2026-12-19"
        public string Display { get; set; } = "";      // "19 Dec 2026 09:00 AM – 06:00 PM"
        public int AssignedPackages { get; set; }
    }

    public class LocalPlanDeactivateResultDto
    {
        public int LocalPlanId { get; set; }
        public List<string> DeactivatedDates { get; set; } = new();       // "19 Dec 2026" (these were deleted)
        public List<BlockedSlotDto> BlockedDates { get; set; } = new();   // dates that still have packages
        public bool PlanDeactivated { get; set; }                          // true when nothing upcoming is left
        public string Message { get; set; } = "";
    }
}
