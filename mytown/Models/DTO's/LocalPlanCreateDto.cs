using System.ComponentModel.DataAnnotations;

namespace mytown.DTOs
{
    // =============================================================
    // POST body sent by "Preview & Submit"
    // =============================================================
    public class LocalPlanCreateDto
    {
        [Required]
        public int TransporterRegId { get; set; }

        // "2026-12-14"
        [Required]
        public DateTime PlanDate { get; set; }

        // Send dropdown value + AM/PM joined: "09:00 AM", "06:00 PM"  (24h "18:00" also accepted)
        [Required]
        public string AvailableFrom { get; set; } = string.Empty;

        [Required]
        public string AvailableUntil { get; set; } = string.Empty;

        // ["440001", "440010"]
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
    // Returned after save / on GET
    // =============================================================
    public class LocalPlanResponseDto
    {
        public int LocalPlanId { get; set; }
        public int TransporterRegId { get; set; }
        public string PlanDate { get; set; } = "";        // "2026-12-14"
        public string AvailableFrom { get; set; } = "";   // "09:00 AM"
        public string AvailableUntil { get; set; } = "";  // "06:00 PM"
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
        public string PlanStatus { get; set; } = "";
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    // =============================================================
    // GET form-data: options + prefilled values for the page
    // =============================================================
    public class LocalPlanFormDataDto
    {
        public int TransporterRegId { get; set; }
        public string TransporterName { get; set; } = "";
        public string Today { get; set; } = "";            // first selectable calendar date (IST)

        // Options for the controls
        public List<string> VehicleTypes { get; set; } = new();
        public List<int> RadiusOptions { get; set; } = new();
        public int MinRadiusKm { get; set; }
        public int MaxRadiusKm { get; set; }
        public decimal MaxWeightLimitKg { get; set; }
        public List<string> TimeSlots { get; set; } = new(); // "01:00" ... "12:30"

        // Prefill values
        public string DefaultAvailableFrom { get; set; } = "09:00 AM";
        public string DefaultAvailableUntil { get; set; } = "06:00 PM";
        public int DefaultRadiusKm { get; set; } = 15;
        public List<string> DefaultPincodes { get; set; } = new();   // transporter's registered postal code
        public string? LastVehicleType { get; set; }
        public string? LastVehicleRegistration { get; set; }
        public string? LastVehicleName { get; set; }
    }

    public class ServiceResult<T>
    {
        public bool Success { get; set; }
        public string? Error { get; set; }
        public T? Data { get; set; }

        public static ServiceResult<T> Ok(T data) => new() { Success = true, Data = data };
        public static ServiceResult<T> Fail(string error) => new() { Success = false, Error = error };
    }
}