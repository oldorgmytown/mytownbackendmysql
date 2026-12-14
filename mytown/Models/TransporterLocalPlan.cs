using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace mytown.Models
{
    [Table("transporter_local_plans")]
    public class TransporterLocalPlan
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("local_plan_id")]
        public int LocalPlanId { get; set; }

        [Required]
        [Column("transporter_reg_id")]
        public int TransporterRegId { get; set; }

        // =========================================================
        // SCHEDULE  (calendar date + Available From / Until)
        // =========================================================

        [Required]
        [Column("plan_date", TypeName = "date")]
        public DateTime PlanDate { get; set; }

        [Required]
        [Column("available_from")]
        public TimeSpan AvailableFrom { get; set; }

        [Required]
        [Column("available_until")]
        public TimeSpan AvailableUntil { get; set; }

        // =========================================================
        // SERVICE AREA  (radius slider + map centre)
        // Pincodes live in transporter_local_plan_pincodes
        // =========================================================

        [Required]
        [Column("delivery_radius_km")]
        public int DeliveryRadiusKm { get; set; } = 15;

        [Column("base_latitude", TypeName = "decimal(9,6)")]
        public decimal? BaseLatitude { get; set; }

        [Column("base_longitude", TypeName = "decimal(9,6)")]
        public decimal? BaseLongitude { get; set; }

        // =========================================================
        // VEHICLE
        // =========================================================

        [Required]
        [Column("vehicle_type", TypeName = "varchar(50)")]
        public string VehicleType { get; set; } = "Car"; // Car / TwoWheeler / Bus / Auto

        [Column("vehicle_registration", TypeName = "varchar(50)")]
        public string? VehicleRegistration { get; set; }

        [Column("vehicle_name", TypeName = "varchar(100)")]
        public string? VehicleName { get; set; }

        // =========================================================
        // CARRYING CAPACITY
        // =========================================================

        [Required]
        [Column("max_weight_kg", TypeName = "decimal(10,2)")]
        public decimal MaxWeightKg { get; set; }

        // L × W × H in cm, stored as entered, e.g. "60 × 40 × 30"
        [Column("package_size", TypeName = "varchar(50)")]
        public string? PackageSize { get; set; }

        [Column("number_of_packages")]
        public int NumberOfPackages { get; set; } = 1;

        // =========================================================
        // STATUS
        // =========================================================

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("plan_status", TypeName = "varchar(50)")]
        public string PlanStatus { get; set; } = "Available"; // Available / OnTrip / Completed / Cancelled

        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; }

        [ForeignKey(nameof(TransporterRegId))]
        public TransporterRegister? TransporterRegister { get; set; }

        public ICollection<TransporterLocalPlanPincode> Pincodes { get; set; } = new List<TransporterLocalPlanPincode>();
    }
}