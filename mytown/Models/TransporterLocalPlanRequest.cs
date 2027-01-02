using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace mytown.Models
{
    [Table("transporter_local_plan_requests")]
    public class TransporterLocalPlanRequest
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("request_id")]
        public int RequestId { get; set; }

        [Required]
        [Column("local_plan_id")]
        public int LocalPlanId { get; set; }

        [Required]
        [Column("slot_id")]
        public int SlotId { get; set; }

        [Required]
        [Column("transporter_reg_id")]
        public int TransporterRegId { get; set; }

        // The order this request is for: exactly one of the two is set
        [Column("store_order_id")]
        public int? StoreOrderId { get; set; }

        [Column("sender_order_id")]
        public int? SenderOrderId { get; set; }

        [Column("hub_id")]
        public int? HubId { get; set; }

        [Required]
        [Column("delivery_pincode", TypeName = "varchar(6)")]
        public string DeliveryPincode { get; set; } = string.Empty;

        [Required]
        [Column("package_weight_kg", TypeName = "decimal(10,2)")]
        public decimal PackageWeightKg { get; set; }

        [Column("package_size", TypeName = "varchar(50)")]
        public string? PackageSize { get; set; }

        [Required]
        [Column("status", TypeName = "varchar(30)")]
        public string Status { get; set; } = "Pending"; // Pending / Assigned / Cancelled / Expired

        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; }

        [ForeignKey(nameof(LocalPlanId))]
        public TransporterLocalPlan? LocalPlan { get; set; }

        [ForeignKey(nameof(SlotId))]
        public TransporterLocalPlanSlot? Slot { get; set; }

        [ForeignKey(nameof(TransporterRegId))]
        public TransporterRegister? TransporterRegister { get; set; }
    }
}