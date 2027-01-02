using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MyTown.Models;
using mytown.Models.mytown.DataAccess;
using mytown.Services.Interfaces;

namespace mytown.Services.Implementations
{
    public class StripePayoutService : IStripePayoutService
    {
        private const string BusinessPayee = "Business";

        private readonly AppDbContext _db;
        private readonly IConfiguration _config;
        private readonly IStripeConnectService _stripeConnect;

        public StripePayoutService(
            AppDbContext db,
            IConfiguration config,
            IStripeConnectService stripeConnect)
        {
            _db = db;
            _config = config;
            _stripeConnect = stripeConnect;
            Stripe.StripeConfiguration.ApiKey = config["Stripe:SecretKey"];
        }

        public async Task SendOwnerSharesAsync(int orderId, string stripePaymentIntentId)
        {
            var commissionPercent = _config.GetValue<decimal?>("Payouts:CommissionPercent")
                ?? throw new InvalidOperationException("Payouts:CommissionPercent is not set");
            var ownerPaysCardFee = _config.GetValue<bool?>("Payouts:OwnerPaysCardFee")
                ?? throw new InvalidOperationException("Payouts:OwnerPaysCardFee is not set");

            var storeOrders = await _db.StoreOrders
                .Where(s => s.OrderId == orderId)
                .ToListAsync();

            if (storeOrders.Count == 0)
                throw new InvalidOperationException($"No store orders found for order {orderId}");

            var charge = await GetChargeAsync(stripePaymentIntentId);
            var totalPaid = charge.Amount / 100m;
            var cardFee = charge.BalanceTransaction.Fee / 100m;

            if (storeOrders.Sum(s => s.StoreTotalAmount) > totalPaid)
                throw new InvalidOperationException("Store totals are more than the shopper paid");

            foreach (var storeOrder in storeOrders)
            {
                var country = await _db.BusinessRegisters
                    .Where(b => b.BusRegId == storeOrder.StoreId)
                    .Select(b => b.BusinessCountry)
                    .FirstOrDefaultAsync();

                // Indian owners are paid by Cashfree after hub verification
                if (!IsUsa(country))
                    continue;

                var payout = await _db.StripePayouts.FirstOrDefaultAsync(p =>
                    p.PayeeType == BusinessPayee && p.ReferenceId == storeOrder.StoreOrderId);

                var isRetry = payout != null;

                if (payout == null)
                {
                    decimal gross = storeOrder.StoreTotalAmount;
                    var commission = Round(gross * commissionPercent / 100m);
                    var feeShare = ownerPaysCardFee ? Round(cardFee * gross / totalPaid) : 0m;

                    payout = new StripePayout
                    {
                        PayeeType = BusinessPayee,
                        PayeeId = storeOrder.StoreId,
                        ReferenceId = storeOrder.StoreOrderId,
                        GrossAmount = gross,
                        CommissionAmount = commission,
                        CardFeeAmount = feeShare,
                        PayoutAmount = gross - commission - feeShare,
                        Status = "Pending",
                        CreatedDate = DateTime.UtcNow
                    };

                    _db.StripePayouts.Add(payout);
                    await _db.SaveChangesAsync();
                }

                // Already sent, so never send it again
                if (payout.StripeTransferId != null)
                    continue;

                await SendOneAsync(payout, charge.Id, isRetry);
            }
        }

        private async Task SendOneAsync(StripePayout payout, string chargeId, bool isRetry)
        {
            try
            {
                if (payout.PayoutAmount <= 0)
                {
                    await SaveStatusAsync(payout, "Failed", "Payout amount is zero or less");
                    return;
                }

                var status = await _stripeConnect.GetStatusAsync(payout.PayeeId);
                if (!status.PayoutsEnabled)
                {
                    await SaveStatusAsync(payout, "Pending", "Owner has not finished Stripe setup");
                    return;
                }

                var accountId = await _db.BusinessStripeAccounts
                    .Where(a => a.BusRegId == payout.PayeeId)
                    .Select(a => a.StripeAccountId)
                    .FirstAsync();

                var transfers = new Stripe.TransferService();

                // On a retry, first check that the earlier try did not go through
                if (isRetry)
                {
                    var options = new Stripe.TransferListOptions
                    {
                        Destination = accountId,
                        Limit = 100
                    };

                    await foreach (var old in transfers.ListAutoPagingAsync(options))
                    {
                        if (old.SourceTransactionId == chargeId
                            && old.Metadata != null
                            && old.Metadata.TryGetValue("storeOrderId", out var id)
                            && id == payout.ReferenceId.ToString())
                        {
                            payout.StripeTransferId = old.Id;
                            await SaveStatusAsync(payout, "Transferred", null);
                            return;
                        }
                    }
                }

                var attempt = (payout.UpdatedDate ?? payout.CreatedDate).Ticks;

                var transfer = await transfers.CreateAsync(
                    new Stripe.TransferCreateOptions
                    {
                        Amount = (long)Math.Round(payout.PayoutAmount * 100m, MidpointRounding.AwayFromZero),
                        Currency = "usd",
                        Destination = accountId,
                        // Links the share to this shopper's payment
                        SourceTransaction = chargeId,
                        Metadata = new Dictionary<string, string>
                        {
                            { "storeOrderId", payout.ReferenceId.ToString() },
                            { "busRegId", payout.PayeeId.ToString() }
                        }
                    },
                    new Stripe.RequestOptions
                    {
                        IdempotencyKey = $"owner-share-{chargeId}-{payout.ReferenceId}-{attempt}"
                    });

                payout.StripeTransferId = transfer.Id;
                await SaveStatusAsync(payout, "Transferred", null);
            }
            catch (Exception ex)
            {
                // If the money was sent, keep that; otherwise it can be retried
                var newStatus = payout.StripeTransferId != null ? "Transferred" : "Failed";
                await SaveStatusAsync(payout, newStatus, ex.Message);
            }
        }

        private static async Task<Stripe.Charge> GetChargeAsync(string paymentIntentId)
        {
            var service = new Stripe.PaymentIntentService();
            var options = new Stripe.PaymentIntentGetOptions
            {
                Expand = new List<string> { "latest_charge.balance_transaction" }
            };

            // Stripe can take a few seconds to work out the card fee
            for (var i = 0; i < 5; i++)
            {
                var intent = await service.GetAsync(paymentIntentId, options);

                if (intent.Status != "succeeded")
                    throw new InvalidOperationException("Payment not completed");

                if (intent.LatestCharge?.BalanceTransaction != null)
                {
                    if (intent.LatestCharge.BalanceTransaction.Currency != "usd")
                        throw new InvalidOperationException("Payment was not settled in US dollars");

                    return intent.LatestCharge;
                }

                await Task.Delay(1000);
            }

            throw new InvalidOperationException("Stripe card fee is not ready yet");
        }

        private async Task SaveStatusAsync(StripePayout payout, string status, string? description)
        {
            payout.Status = status;
            payout.StatusDescription = description?.Length > 500 ? description[..500] : description;
            payout.UpdatedDate = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }

        private static decimal Round(decimal value) =>
            Math.Round(value, 2, MidpointRounding.AwayFromZero);

        private static bool IsUsa(string? country) =>
            country?.Trim().ToUpperInvariant()
                is "US" or "USA" or "UNITED STATES" or "UNITED STATES OF AMERICA";
    }
}