namespace mytown.Models.DTO_s
{
    public class AdminTravelPlanRowDto
    {
        public int PlanId { get; set; }
        public int TransporterRegId { get; set; }
        public string TransporterName { get; set; } = "";

        // start location (raw parts + one display line, e.g. "Jayanagar, Banglore, India - 223344")
        public string StartTown { get; set; } = "";
        public string StartCity { get; set; } = "";
        public string StartState { get; set; } = "";
        public string StartCountry { get; set; } = "";
        public string StartPin { get; set; } = "";
        public string StartLocation { get; set; } = "";

        // destination
        public string DestinationTown { get; set; } = "";
        public string DestinationCity { get; set; } = "";
        public string DestinationState { get; set; } = "";
        public string DestinationCountry { get; set; } = "";
        public string DestinationPin { get; set; } = "";
        public string Destination { get; set; } = "";

        // weight and dimensions
        public decimal MaxWeightKg { get; set; }
        public decimal? PackageSizeL { get; set; }
        public decimal? PackageSizeW { get; set; }
        public decimal? PackageSizeH { get; set; }
        public string? PackageSize { get; set; }        // "50*20*30"  (L*W*H, cm)
        public int NumberOfPackages { get; set; }

        // vehicle
        public string VehicleType { get; set; } = "";
        public string? VehicleName { get; set; }
        public string? VehicleRegistration { get; set; }

        // status and schedule
        public string PlanStatus { get; set; } = "";
        public bool IsActive { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime ArrivalDate { get; set; }
        public decimal? DistanceKm { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class AdminTravelPlanPageDto
    {
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalCount { get; set; }
        public List<AdminTravelPlanRowDto> Items { get; set; } = new();
    }

    // ---------------- travel plans: details ----------------
    public class AdminTravelPlanOrderDto
    {
        public int OrderId { get; set; }
        public int StoreOrderId { get; set; }
        public string OrderNumber { get; set; } = "";       // "ITMT-2026-000123"
        public DateTime OrderDate { get; set; }

        public string ShopperName { get; set; } = "";
        public bool IsGuest { get; set; }
        public string ShopperLocation { get; set; } = "";    // "Jayanagar, Banglore"

        public decimal? PackageWeight { get; set; }          // the "Weight" column
        public string? WeightUnit { get; set; }

        public DateTime? EstimatedDelivery { get; set; }
        public string Route { get; set; } = "";              // "Jayanagar → Koramangala 4th Block"

        public int LegNumber { get; set; }
        public decimal DeliveryFee { get; set; }
        public string PayoutStatus { get; set; } = "";       // "Paid" / "Pending"
        public string Status { get; set; } = "";             // Assigned / PickedUp / InTransit / Delivered ...
    }

    public class AdminTravelPlanDetailsDto
    {
        public AdminTravelPlanRowDto Plan { get; set; } = new();
        public LocalPlanTransporterDto Transporter { get; set; } = new();   // transporter card

        public int TotalAssignedOrders { get; set; }
        public List<AdminTravelPlanOrderDto> Orders { get; set; } = new();
    }
}
