using System.ComponentModel.DataAnnotations;

namespace mytown.Models.DTO_s
{
    public class LocalPlanRequestCreateDto
    {
        [Required]
        public int LocalPlanId { get; set; }

        [Required]
        public int SlotId { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Store order id is required.")]
        public int StoreOrderId { get; set; }

        public int? HubId { get; set; }

        [Required]
        [RegularExpression(@"^[1-9][0-9]{5}$", ErrorMessage = "Enter a valid 6-digit delivery pincode.")]
        public string DeliveryPincode { get; set; } = string.Empty;

        [Range(0.01, 200, ErrorMessage = "Package weight must be between 0.01 and 200 kg.")]
        public decimal PackageWeightKg { get; set; }

        [StringLength(50)]
        public string? PackageSize { get; set; }
    }

    public class LocalPlanRequestResponseDto
    {
        public int RequestId { get; set; }
        public int LocalPlanId { get; set; }
        public int SlotId { get; set; }
        public int TransporterRegId { get; set; }
        public string TransporterName { get; set; } = "";
        public int StoreOrderId { get; set; }
        public int? HubId { get; set; }
        public string DeliveryPincode { get; set; } = "";
        public decimal PackageWeightKg { get; set; }
        public string? PackageSize { get; set; }
        public string SlotDisplay { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }
}
