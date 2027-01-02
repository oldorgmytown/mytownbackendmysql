using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MyTown.Models
{
    [Table("stripe_payouts")]
    [Index(nameof(PayeeType), nameof(ReferenceId), IsUnique = true)]
    public class StripePayout
    {
        [Key]
        [Column("stripe_payout_record_id")]
        public int StripePayoutRecordId { get; set; }

        // "Business" now, "Transporter" or "Courier" later
        [Required]
        [StringLength(30)]
        [Column("payee_type")]
        public string PayeeType { get; set; } = "Business";

        // BusRegId for a business
        [Column("payee_id")]
        public int PayeeId { get; set; }

        // StoreOrderId for a business
        [Column("reference_id")]
        public int ReferenceId { get; set; }

        [Column("gross_amount", TypeName = "decimal(18,2)")]
        public decimal GrossAmount { get; set; }

        [Column("commission_amount", TypeName = "decimal(18,2)")]
        public decimal CommissionAmount { get; set; }

        [Column("card_fee_amount", TypeName = "decimal(18,2)")]
        public decimal CardFeeAmount { get; set; }

        // What the owner receives
        [Column("payout_amount", TypeName = "decimal(18,2)")]
        public decimal PayoutAmount { get; set; }

        // MyTown to the owner's Stripe account (tr_...)
        [StringLength(100)]
        [Column("stripe_transfer_id")]
        public string? StripeTransferId { get; set; }

        // Owner's Stripe account to their bank (po_...)
        [StringLength(100)]
        [Column("stripe_bank_payout_id")]
        public string? StripeBankPayoutId { get; set; }

        // Pending, Transferred, Released, Paid or Failed
        [Required]
        [StringLength(30)]
        [Column("status")]
        public string Status { get; set; } = "Pending";

        [StringLength(500)]
        [Column("status_description")]
        public string? StatusDescription { get; set; }

        [Column("created_date")]
        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

        [Column("updated_date")]
        public DateTime? UpdatedDate { get; set; }
    }
}