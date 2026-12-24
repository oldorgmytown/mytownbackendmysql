using System.ComponentModel.DataAnnotations;

namespace mytown.DTOs
{
    // =============================================================
    // One date + time range (one row under "Schedule & Timings")
    // =============================================================
    public class TimeSlotDto
    {
        // "2026-12-19"  (value of <input type="date">)
        [Required]
        public DateTime SlotDate { get; set; }

        // Dropdown value + AM/PM joined: "09:00 AM", "06:00 PM"  (24h "18:00" also accepted)
        [Required]
        public string StartTime { get; set; } = string.Empty;

        [Required]
        public string EndTime { get; set; } = string.Empty;
    }

    // =============================================================
    // "Submit Delivery Plan" -> create-plan
    // =============================================================
    public class LocalPlanCreateDto
    {
        [Required]
        public int TransporterRegId { get; set; }

        // All dates + times the user selected / added / edited in the preview
        [Required]
        [MinLength(1, ErrorMessage = "Select at least one date and time.")]
        public List<TimeSlotDto> Slots { get; set; } = new();

        // ["533003", "533001"]
        [Required]
        [MinLength(1, ErrorMessage = "Add at least one valid serviceable pincode.")]
        public List<string> Pincodes { get; set; } = new();

        [Range(5, 50, ErrorMessage = "Delivery radius must be between 5 and 50 km.")]
        public int DeliveryRadiusKm { get; set; } = 15;

        public decimal? BaseLatitude { get; set; }
        public decimal? BaseLongitude { get; set; }

        [Required]
        public string VehicleType { get; set; } = "Car";   // Car / TwoWheeler / Bus / Auto

        [StringLength(50)]
        public string? VehicleRegistration { get; set; }

        [StringLength(100)]
        public string? VehicleName { get; set; }

        [Range(0.1, 200, ErrorMessage = "Maximum weight must be between 0.1 and 200 kg.")]
        public decimal MaxWeightKg { get; set; }

        // "60 × 40 × 30" (L × W × H cm)
        [StringLength(50, ErrorMessage = "Package size can be at most 50 characters.")]
        public string? PackageSize { get; set; }

        [Range(1, 1000, ErrorMessage = "Number of packages must be at least 1.")]
        public int NumberOfPackages { get; set; } = 1;
    }

    // =============================================================
    // Responses
    // =============================================================


    public class LocalPlanUpdateDto
    {
        [Required]
        public int TransporterRegId { get; set; }

        [Required]
        [MinLength(1, ErrorMessage = "Keep at least one date and time.")]
        public List<TimeSlotDto> Slots { get; set; } = new();   // full list after edit

        [Required]
        public string VehicleType { get; set; } = "Car";

        [StringLength(50)]
        public string? VehicleRegistration { get; set; }

        [StringLength(100)]
        public string? VehicleName { get; set; }
    }
    public class TimeSlotResponseDto
    {
        public int SlotId { get; set; }
        public string SlotDate { get; set; } = "";     // "2026-12-19"
        public string DisplayDate { get; set; } = "";  // "19 Dec 2026"
        public string StartTime { get; set; } = "";    // "09:00 AM"
        public string EndTime { get; set; } = "";      // "06:00 PM"
        public string Display { get; set; } = "";      // "19 Dec 2026 09:00 AM – 06:00 PM"
    }

    public class LocalPlanResponseDto
    {
        public int LocalPlanId { get; set; }
        public int TransporterRegId { get; set; }

        public List<string> Pincodes { get; set; } = new();
        public int DeliveryRadiusKm { get; set; }
        public decimal? BaseLatitude { get; set; }
        public decimal? BaseLongitude { get; set; }

        public string VehicleType { get; set; } = "";
        public string? VehicleRegistration { get; set; }
        public string? VehicleName { get; set; }

        public decimal MaxWeightKg { get; set; }
        public string? PackageSize { get; set; }
        public int NumberOfPackages { get; set; }

        public List<TimeSlotResponseDto> Slots { get; set; } = new();

        public string CapacitySummary { get; set; } = "";  // "50 KG (60 × 40 × 30 cm, 1 package)"
        public string VehicleSummary { get; set; } = "";   // "Car • AP 05 3443 • Activa"

        public string PlanStatus { get; set; } = "";
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    // =============================================================
    // GET get-details: options + prefilled values for the page
    // =============================================================
    public class LocalPlanFormDataDto
    {
        public int TransporterRegId { get; set; }
        public string TransporterName { get; set; } = "";
        public string Today { get; set; } = "";            // first selectable calendar date (IST)

        public List<string> VehicleTypes { get; set; } = new();
        public List<int> RadiusOptions { get; set; } = new();
        public int MinRadiusKm { get; set; }
        public int MaxRadiusKm { get; set; }
        public decimal MaxWeightLimitKg { get; set; }
        public List<string> TimeSlots { get; set; } = new(); // "12:00" ... "11:30"

        public string DefaultAvailableFrom { get; set; } = "09:00 AM";
        public string DefaultAvailableUntil { get; set; } = "06:00 PM";
        public int DefaultRadiusKm { get; set; } = 15;
        public List<string> DefaultPincodes { get; set; } = new();
        public string? LastVehicleType { get; set; }
        public string? LastVehicleRegistration { get; set; }
        public string? LastVehicleName { get; set; }
    }

    public class ServiceResult<T>
    {
        public bool Success { get; set; }
        public bool IsNotFound { get; set; }
        public string? Error { get; set; }
        public T? Data { get; set; }

        public static ServiceResult<T> Ok(T data) => new() { Success = true, Data = data };
        public static ServiceResult<T> Fail(string error) => new() { Success = false, Error = error };
        public static ServiceResult<T> NotFound(string error) => new() { Success = false, IsNotFound = true, Error = error };
    }

    // Raw row from the matching query (the service formats it into LocalPlanMatchDto)
    public class LocalPlanMatchRow
    {
        public int LocalPlanId { get; set; }
        public int SlotId { get; set; }
        public int TransporterRegId { get; set; }
        public string TransporterName { get; set; } = "";
        public string TransporterPhone { get; set; } = "";
        public string VehicleType { get; set; } = "";
        public string? VehicleRegistration { get; set; }
        public string? VehicleName { get; set; }
        public decimal MaxWeightKg { get; set; }
        public string? PackageSize { get; set; }
        public int DeliveryRadiusKm { get; set; }
        public DateTime SlotDate { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public int AssignedPackages { get; set; }
    }
}