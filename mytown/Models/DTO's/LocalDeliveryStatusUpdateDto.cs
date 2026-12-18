using System.ComponentModel.DataAnnotations;

namespace mytown.Models.DTO_s
{
    public class LocalDeliveryStatusDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Request id is required.")]
        public int LocalRequestId { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Transporter id is required.")]
        public int TransporterRegId { get; set; }

        [Required(ErrorMessage = "New status is required.")]
        public string NewStatus { get; set; } = string.Empty;     // PickedUp / InTransit / Delivered
    }

    public class LocalDeliveryUpdateResultDto
    {
        public int StoreOrderId { get; set; }
        public string Status { get; set; } = "";
        public bool IsFinalDelivery { get; set; }
    }

    // one row of "my deliveries"
    public class LocalDeliveryItemDto
    {
        public int LocalRequestId { get; set; }
        public int StoreOrderId { get; set; }
        public string Status { get; set; } = "";              // Assigned / PickedUp / InTransit / Delivered
        public bool HandedOverByHub { get; set; }              // true when PickedUp can be marked
        public string SlotDisplay { get; set; } = "";          // "19 Dec 2026 09:00 AM – 06:00 PM"
        public decimal PackageWeightKg { get; set; }
        public string DeliveryPincode { get; set; } = "";
        public string DeliveryAddress { get; set; } = "";      // the shopper's address
        public string PickupHubName { get; set; } = "";
        public string PickupHubAddress { get; set; } = "";
        public decimal LegCost { get; set; }
        public bool IsPaid { get; set; }
    }

    // raw row from the database (the service turns it into LocalDeliveryItemDto)
    public class LocalDeliveryRow
    {
        public int LocalRequestId { get; set; }
        public int StoreOrderId { get; set; }
        public string LegStatus { get; set; } = "";
        public string HubStatus { get; set; } = "";
        public DateTime SlotDate { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public decimal PackageWeightKg { get; set; }
        public string DeliveryPincode { get; set; } = "";
        public string? DeliveryAddress { get; set; }
        public string? HubName { get; set; }
        public string? HubAddressLine { get; set; }
        public string? HubTown { get; set; }
        public string? HubCity { get; set; }
        public string? HubPin { get; set; }
        public decimal LegCost { get; set; }
        public bool IsPaid { get; set; }
    }

    public class OrderShopperInfo
    {
        public int? ShopperRegId { get; set; }
        public bool IsGuestOrder { get; set; }
    }

}
