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
    }

}
