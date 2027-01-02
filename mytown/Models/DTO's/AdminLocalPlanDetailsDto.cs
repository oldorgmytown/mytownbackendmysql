using mytown.DTOs;

namespace mytown.Models.DTO_s
{
    public class LocalPlanTransporterDto
    {
        public int TransporterRegId { get; set; }
        public string TransporterName { get; set; } = "";
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? Town { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        public string? PostalCode { get; set; }
        public string? Status { get; set; }
    }

    public class AdminLocalPlanDetailsDto
    {
        // your existing plan response: pincodes, radius, lat/long, vehicle, weight, size, slots ...
        public LocalPlanResponseDto Plan { get; set; } = new();

        // transporter card
        public LocalPlanTransporterDto Transporter { get; set; } = new();

        // slotId -> number of Pending + Assigned requests on that slot
        public Dictionary<int, int> SlotUsage { get; set; } = new();

        // total Pending + Assigned requests on the plan
        public int AssignedPackages { get; set; }
        // the "Assigned Orders" table and its "Total: N Assigned Orders" label
        public int TotalAssignedOrders { get; set; }
        public List<AdminLocalPlanOrderDto> Orders { get; set; } = new();
    }


    public class AdminLocalPlanOrderDto
    {
        public int RequestId { get; set; }
        public int StoreOrderId { get; set; }
        public int OrderId { get; set; }
        public string OrderNumber { get; set; } = "";        // "ITMT-2026-000123"
        public DateTime OrderDate { get; set; }

        public string Location { get; set; } = "";           // "Jayanagar, Banglore"
        public string DeliveryPincode { get; set; } = "";

        public decimal? PackageWeight { get; set; }          // the "Weight" column
        public string? WeightUnit { get; set; }

        public DateTime? EstimatedDelivery { get; set; }     // the slot date

        public decimal DeliveryFee { get; set; }             // 25 for a local delivery
        public string PayoutStatus { get; set; } = "";       // "Paid" / "Pending"
        public string Status { get; set; } = "";             // Assigned / PickedUp / InTransit / Delivered
    }

  

}
