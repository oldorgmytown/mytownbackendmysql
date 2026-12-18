using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace mytown.Models
{
    // One row per transporter hop of a sender order
    [Table("sender_order_legs")]
    public class SenderOrderLeg
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("sender_order_leg_id")]
        public int SenderOrderLegId { get; set; }

        [Required]
        [Column("sender_order_id")]
        public int SenderOrderId { get; set; }

        [Required]
        [Column("leg_number")]
        public int LegNumber { get; set; }

        [Column("is_final_leg")]
        public bool IsFinalLeg { get; set; }

        [Required]
        [Column("transporter_plan_id")]
        public int TransporterPlanId { get; set; }

        [Required]
        [Column("transporter_reg_id")]
        public int TransporterRegId { get; set; }

        [Column("from_pin", TypeName = "varchar(20)")]
        public string FromPin { get; set; } = string.Empty;

        [Column("to_pin", TypeName = "varchar(20)")]
        public string ToPin { get; set; } = string.Empty;

        [Column("planned_start")]
        public DateTime PlannedStart { get; set; }

        [Column("planned_arrival")]
        public DateTime PlannedArrival { get; set; }

        // Assigned, ReachedPickup, PickedUp, InTransit, Delivered
        [Column("leg_status", TypeName = "varchar(50)")]
        public string LegStatus { get; set; } = "Assigned";

        // Hub where this leg picks up: New order, Reached hub, Handed over
        [Column("hub_status", TypeName = "varchar(50)")]
        public string HubStatus { get; set; } = "New order";

        [Column("delivered_at")]
        public DateTime? DeliveredAt { get; set; }

        [Column("leg_cost", TypeName = "decimal(10,2)")]
        public decimal LegCost { get; set; }

        [Column("is_paid")]
        public bool IsPaid { get; set; }

        [Column("paid_at")]
        public DateTime? PaidAt { get; set; }
    }
}