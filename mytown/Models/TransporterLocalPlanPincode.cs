using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace mytown.Models
{
    // One row per serviceable pincode of a local plan.
    // Kept in its own table so customers can be matched to plans by pincode with an indexed lookup.
    [Table("transporter_local_plan_pincodes")]
    public class TransporterLocalPlanPincode
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("id")]
        public int Id { get; set; }

        [Required]
        [Column("local_plan_id")]
        public int LocalPlanId { get; set; }

        [Required]
        [Column("pincode", TypeName = "varchar(6)")]
        public string Pincode { get; set; } = string.Empty;

        [ForeignKey(nameof(LocalPlanId))]
        public TransporterLocalPlan? LocalPlan { get; set; }
    }
}