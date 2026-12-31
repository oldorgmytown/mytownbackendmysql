using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using mytown.Models.mytown.DataAccess;
using mytown.Services.Interfaces;
using MyTown.Models;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace mytown.Services.Implementations
{
    public class StripeConnectService : IStripeConnectService
    {
        private readonly AppDbContext _db;
        private readonly IConfiguration _config;

        public StripeConnectService(AppDbContext db, IConfiguration config)
        {
            _db = db;
            _config = config;
            Stripe.StripeConfiguration.ApiKey = config["Stripe:SecretKey"];
        }

        public async Task<string> CreateOnboardingLinkAsync(int busRegId)
        {
            var business = await _db.Set<BusinessRegister>()
                .FirstOrDefaultAsync(b => b.BusRegId == busRegId)
                ?? throw new InvalidOperationException("Business not found");

            var country = business.BusinessCountry?.Trim().ToUpperInvariant();
            if (country is not ("US" or "USA" or "UNITED STATES" or "UNITED STATES OF AMERICA"))
                throw new InvalidOperationException("Stripe payouts are only for US businesses");

            var saved = await _db.BusinessStripeAccounts
                .FirstOrDefaultAsync(a => a.BusRegId == busRegId);

            // Create the Stripe account the first time only
            if (saved == null)
            {
                var account = await new Stripe.AccountService().CreateAsync(
                    new Stripe.AccountCreateOptions
                    {
                        Type = "express",
                        Country = "US",
                        Email = business.BusEmail,
                        Capabilities = new Stripe.AccountCapabilitiesOptions
                        {
                            Transfers = new Stripe.AccountCapabilitiesTransfersOptions
                            {
                                Requested = true
                            }
                        },
                        // Money waits in the owner's Stripe account
                        // until our code releases it after hub certification
                        Settings = new Stripe.AccountSettingsOptions
                        {
                            Payouts = new Stripe.AccountSettingsPayoutsOptions
                            {
                                Schedule = new Stripe.AccountSettingsPayoutsScheduleOptions
                                {
                                    Interval = "manual"
                                }
                            }
                        },
                        Metadata = new Dictionary<string, string>
                        {
                            { "busRegId", busRegId.ToString() }
                        }
                    },
                    new Stripe.RequestOptions
                    {
                        // Stops a double-click creating two accounts
                        IdempotencyKey = $"connect-v2-{busRegId}-{business.BusEmail}"
                    });

                saved = new BusinessStripeAccount
                {
                    BusRegId = busRegId,
                    StripeAccountId = account.Id
                };
                _db.BusinessStripeAccounts.Add(saved);
                await _db.SaveChangesAsync();
            }

            var link = await new Stripe.AccountLinkService().CreateAsync(
                new Stripe.AccountLinkCreateOptions
                {
                    Account = saved.StripeAccountId,
                    RefreshUrl = _config["Stripe:ConnectRefreshUrl"],
                    ReturnUrl = _config["Stripe:ConnectReturnUrl"],
                    Type = "account_onboarding"
                });

            return link.Url;
        }

        public async Task<StripeConnectStatusDto> GetStatusAsync(int busRegId)
        {
            var saved = await _db.BusinessStripeAccounts
                .FirstOrDefaultAsync(a => a.BusRegId == busRegId);

            if (saved == null)
                return new StripeConnectStatusDto();

            // Ask Stripe for the latest details
            var account = await new Stripe.AccountService().GetAsync(saved.StripeAccountId);

            var canBePaid = account.PayoutsEnabled
                && account.Capabilities?.Transfers == "active";

            if (saved.DetailsSubmitted != account.DetailsSubmitted
                || saved.PayoutsEnabled != canBePaid)
            {
                saved.DetailsSubmitted = account.DetailsSubmitted;
                saved.PayoutsEnabled = canBePaid;
                saved.UpdatedDate = DateTime.UtcNow;
                await _db.SaveChangesAsync();
            }

            string status;
            if (canBePaid)
                status = "Active";
            else if (!account.DetailsSubmitted)
                status = "Incomplete";
            else if (account.Requirements?.CurrentlyDue?.Count > 0)
                status = "MoreDetailsNeeded";
            else
                status = "UnderReview";

            return new StripeConnectStatusDto
            {
                Status = status,
                DetailsSubmitted = account.DetailsSubmitted,
                PayoutsEnabled = canBePaid
            };
        }
    }
}