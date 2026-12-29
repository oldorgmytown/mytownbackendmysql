namespace mytown.Models.DTO_s
{
    public class TransporterLocalPlanDto
    {
        public int LocalPlanId { get; set; }
        public int TransporterRegId { get; set; }
        public string TransporterName { get; set; } = "";
        public string PlanStatus { get; set; } = "";
        public bool IsActive { get; set; }
        public List<string> Pincodes { get; set; } = new();
        public string VehicleType { get; set; } = "";
        public string? VehicleRegistration { get; set; }
        public string? VehicleName { get; set; }
        public decimal MaxWeightKg { get; set; }
        public int NumberOfPackages { get; set; }
        public int DeliveryRadiusKm { get; set; }
        public int DateCount { get; set; }              // number of dates in the plan
        public DateTime? FirstDate { get; set; }
        public DateTime? LastDate { get; set; }
        public int AssignedPackages { get; set; }       // Pending + Assigned requests
        public DateTime CreatedAt { get; set; }
        // TransporterLocalPlanDto: add
        public string? Town { get; set; }
        public string? City { get; set; }
    }

    public class TransporterLocalPlanPageDto
    {
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalCount { get; set; }
        public List<TransporterLocalPlanDto> Items { get; set; } = new();
    }
}

