namespace mytown.Models.DTO_s
{
    public class SenderPlanLeg
    {
        public int PlanId { get; set; }
        public int TransporterRegId { get; set; }
        public string TransporterName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public string VehicleType { get; set; } = string.Empty;
        public string? VehicleName { get; set; }
        public decimal MaxWeightKg { get; set; }
        public string StartLocationPin { get; set; } = string.Empty;
        public string DestinationPin { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime ArrivalDate { get; set; }
        public string? PreferredContact { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
