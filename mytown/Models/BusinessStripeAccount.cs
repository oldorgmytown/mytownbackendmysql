using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MyTown.Models
{
    [Table("business_stripe_accounts")]
    [Index(nameof(BusRegId), IsUnique = true)]
    [Index(nameof(StripeAccountId), IsUnique = true)]
    public class BusinessStripeAccount
    {
        [Key]
        [Column("business_stripe_account_id")]
        public int BusinessStripeAccountId { get; set; }

        [Column("bus_reg_id")]
        public int BusRegId { get; set; }

        [Required]
        [StringLength(100)]
        [Column("stripe_account_id")]
        public string StripeAccountId { get; set; } = string.Empty;

        // Owner has submitted the Stripe form
        [Column("details_submitted")]
        public bool DetailsSubmitted { get; set; } = false;

        // Stripe can send money to the owner's bank
        [Column("payouts_enabled")]
        public bool PayoutsEnabled { get; set; } = false;

        [Column("created_date")]
        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

        [Column("updated_date")]
        public DateTime? UpdatedDate { get; set; }

        [ForeignKey(nameof(BusRegId))]
        public virtual BusinessRegister? BusinessRegister { get; set; }
    }
}