namespace mytown.Models.DTO_s
{
    public class SenderSummaryHopDto
    {
        public int LegNumber { get; set; }
        public bool IsFinalLeg { get; set; }
        public int TransporterRegId { get; set; }
        public string TransporterName { get; set; } = string.Empty;
        public string? TransporterPhone { get; set; }
        public string VehicleType { get; set; } = string.Empty;
        public string StartLocation { get; set; } = string.Empty;
        public string Destination { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime ArrivalDate { get; set; }
    }
}
