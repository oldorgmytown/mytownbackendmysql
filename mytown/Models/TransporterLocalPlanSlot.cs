using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace mytown.Models
{
    // One row per "Schedule & Timings" entry, e.g. 19 Dec 2026, 09:00 AM – 06:00 PM
    [Table("transporter_local_plan_slots")]
    public class TransporterLocalPlanSlot
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("slot_id")]
        public int SlotId { get; set; }

        [Required]
        [Column("local_plan_id")]
        public int LocalPlanId { get; set; }

        [Required]
        [Column("slot_date", TypeName = "date")]
        public DateTime SlotDate { get; set; }

        [Required]
        [Column("start_time")]
        public TimeSpan StartTime { get; set; }

        [Required]
        [Column("end_time")]
        public TimeSpan EndTime { get; set; }

        [ForeignKey(nameof(LocalPlanId))]
        public TransporterLocalPlan? LocalPlan { get; set; }
    }
}