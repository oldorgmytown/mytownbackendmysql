using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using mytown.DataAccess.Interfaces;
using mytown.DTOs;
using mytown.Migrations;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Services.Interfaces;
using Razorpay.Api;
using Stripe;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static mytown.Services.Implementations.SenderService;

namespace mytown.Services.Implementations
{
    public class SenderService : ISenderService
    {
        private readonly ISenderRepository _repo;
        private readonly IEmailService _emailService;
        private readonly IConfiguration _configuration;
        private readonly ILogger<SenderService> _logger;
        private readonly IVerficationLinkBuildersender _verificationLinkBuilder;
        private readonly string _razorpayKeyId;
        private readonly string _razorpayKeySecret;
        public SenderService(
            ISenderRepository repo,
            IEmailService emailService,
            IConfiguration configuration,
            ILogger<SenderService> logger,
            IVerficationLinkBuildersender verificationLinkBuilder)
        {
            _repo = repo;
            _emailService = emailService;
            _configuration = configuration;
            _logger = logger;
            _verificationLinkBuilder = verificationLinkBuilder;
            _razorpayKeyId = configuration["Razorpay:KeyId"];
            _razorpayKeySecret = configuration["Razorpay:KeySecret"];
        }

        // ---------------- REGISTER ----------------
        public async Task<(bool success, string message)> RegisterSenderAsync(SenderRegisterDto dto)
        {
            var (isTaken, statusMessage) = await _repo.IsEmailTaken(dto.Email);

            if (statusMessage != null)
                return (false, statusMessage);

            if (isTaken)
                return (false, "This email is already registered.");

            string token = Guid.NewGuid().ToString();
            DateTime expiry = DateTime.UtcNow.AddHours(24);

            string frontendBaseUrl = _configuration["FrontendBaseUrl"];
            string link = _verificationLinkBuilder.BuildLink(frontendBaseUrl, token);

            var pending = new PendingSenderVerification
            {
                Email = dto.Email,
                Token = token,
                ExpiryDate = expiry,
                JsonPayload = JsonSerializer.Serialize(dto)
            };

            await _repo.SavePendingSenderVerification(pending);
            await _emailService.SendVerificationEmail(dto.Email, link);

            return (true, "Verification email sent.");
        }

        // ---------------- VERIFY EMAIL ----------------
        public async Task<(bool success, string message, int? senderRegId)> VerifyEmailAsync(string token)
        {
            var pending = await _repo.FindPendingSenderVerificationByToken(token);

            if (pending == null || pending.ExpiryDate < DateTime.UtcNow)
                return (false, "Invalid or expired verification link.", null);

            var dto = JsonSerializer.Deserialize<SenderRegisterDto>(pending.JsonPayload);

            var sender = new SenderRegister
            {
                SenderName = dto.SenderName,
                Email = dto.Email,
                Password = BCrypt.Net.BCrypt.HashPassword(dto.Password),
                Address = dto.Address,
                Town = dto.Town,
                City = dto.City,
                State = dto.State,
                Country = dto.Country,
                PostalCode = dto.PostalCode,
                PhoneNumber = dto.PhoneNumber,
                IsEmailVerified = true,
                Status = "Active"
            };

            await _repo.RegisterSender(sender);
            await _repo.DeletePendingSenderVerification(token);

            return (true, "Email verified successfully.", sender.SenderRegId);
        }

        // ---------------- RESEND EMAIL ----------------
        public async Task<(bool success, string message)> ResendVerificationEmailAsync(string email)
        {
            var existing = await _repo.FindPendingSenderVerificationByEmail(email);

            if (existing == null)
                return (false, "No pending verification found.");

            await _repo.DeletePendingSenderVerification(existing.Token);

            string token = Guid.NewGuid().ToString();
            DateTime expiry = DateTime.UtcNow.AddHours(24);

            var pending = new PendingSenderVerification
            {
                Email = email,
                Token = token,
                ExpiryDate = expiry,
                JsonPayload = existing.JsonPayload
            };

            await _repo.SavePendingSenderVerification(pending);

            string frontendBaseUrl = _configuration["FrontendBaseUrl"];
            string link = _verificationLinkBuilder.BuildLink(frontendBaseUrl, token);

            await _emailService.SendVerificationEmail(email, link);

            return (true, "Verification email resent.");
        }

        // ---------------- SENDER ORDERS ----------------

        public async Task<int> CreateSenderOrderAsync(CreateSenderOrderDto dto)
        {
            return await _repo.CreateSenderOrderAsync(dto);
        }

        /// ---------------- MATCHING TRANSPORTERS ---------------- // need to get from QA
        public async Task<MatchingTransporterDto>
    GetMatchingTransportersAsync(int senderOrderId)
        {
            return await _repo
                .GetMatchingTransportersAsync(senderOrderId);
        }

        // odrer summary

        public async Task<SenderOrderSummaryDto>
    GetOrderSummaryAsync(
        SenderOrderSummaryRequestDto dto)
        {
            return await _repo
                .GetOrderSummaryAsync(dto);
        }





        // sender payment

        public async Task
           <SenderPaymentIntentResponseDto>
           CreatePaymentIntentAsync(
               int senderOrderId)
        {
            var order =
                await _repo
                .GetSenderOrderAsync(
                    senderOrderId);

            if (order == null)
                throw new Exception(
                    "Order not found");

            decimal amount = order.TransporterCharges ??0m;

            decimal gstAmount =
                amount * 0.18m;

            decimal totalAmount =
                amount + gstAmount;

            long stripeAmount =
                (long)(totalAmount * 100);

            var options =
                new PaymentIntentCreateOptions
                {
                    Amount = stripeAmount,

                    Currency = "usd",

                    AutomaticPaymentMethods =
                        new PaymentIntentAutomaticPaymentMethodsOptions
                        {
                            Enabled = true
                        },

                    Metadata =
                        new Dictionary<string, string>
                        {
                            {
                                "senderOrderId",
                                senderOrderId
                                .ToString()
                            }
                        }
                };

            var stripeSecretKey = _configuration["Stripe:SecretKey"];
            var stripeClient = new StripeClient(stripeSecretKey);
            var service = new PaymentIntentService(stripeClient);

            var paymentIntent =
                await service
                .CreateAsync(options);

            return new
                SenderPaymentIntentResponseDto
            {
                ClientSecret =
                    paymentIntent.ClientSecret,

                PaymentIntentId =
                    paymentIntent.Id
            };
        }

        public async Task<bool>
            ConfirmPaymentAsync(
                ConfirmSenderPaymentDto dto)
        {
            var order =
                await _repo
                .GetSenderOrderAsync(
                    dto.SenderOrderId);

            if (order == null)
                throw new Exception(
                    "Order not found");

            decimal amount = order.TransporterCharges ?? 0m;

            decimal gstAmount =
                amount * 0m;

            decimal totalAmount =
                amount + gstAmount;

            var payment =
                new SenderOrderPayment
                {
                    SenderOrderId =
                        dto.SenderOrderId,

                    StripePaymentIntentId =
                        dto.RazorPayPaymentIntentId,

                    Amount =
                        amount,

                    GstAmount =
                        gstAmount,

                    TotalAmount =
                        totalAmount,

                    PaymentMethod =
                        dto.PaymentMethod,

                    PaymentStatus =
                        "Paid",

                    PaidAt =
                        DateTime.UtcNow
                };

            await _repo
                            .AddSenderOrderPaymentAsync(
                                payment);

            order.TransporterRegId = dto.TransporterRegId;
            order.TransporterPlanId = dto.TransporterPlanId;
            order.OrderStatus = "Booked";

            await _repo
                .SaveChangesAsync();

            return true;
        }

        // sender order confirmation

        public async Task<SenderOrderConfirmationDto> GetOrderConfirmationAsync(
    int senderOrderId)
        {
            var result =
                await _repo
                .GetOrderConfirmationAsync(
                    senderOrderId);

            var order =
                await _repo
                .GetSenderOrderAsync(
                    senderOrderId);

            if (order == null)
                throw new Exception(
                    "Order not found");

            if (!order.TransporterRegId.HasValue)
                throw new Exception(
                    "Transporter not assigned");

            // ✅ NEW: every transporter of the order (1, 2 or 3). Old orders: just the one on the order.
            var legs = await _repo.GetLegsBySenderOrderIdAsync(senderOrderId);

            var transporters = legs.Count > 0
                ? legs.Select(l => new { l.TransporterRegId, l.LegNumber }).ToList()
                : new[] { new { TransporterRegId = order.TransporterRegId.Value, LegNumber = 1 } }.ToList();

            int totalLegs = transporters.Count;

            // Notify Sender

            await _repo.AddSenderNotificationAsync(
                new SenderDBNotifications
                {
                    SenderRegId =
                        order.SenderRegId,

                    Title =
                        "Booking Confirmed",

                    Message =
                        $"Your shipment #{order.SenderOrderId} has been booked successfully.",

                    IsRead = false,

                    CreatedDate =
                        DateTime.UtcNow
                });

            // ✅ CHANGED: Notify EVERY transporter
            foreach (var t in transporters)
            {
                string legText = totalLegs > 1 ? $" (leg {t.LegNumber} of {totalLegs})" : "";

                await _repo.AddTransporterNotificationAsync(
                    new TransporterDBNotifications
                    {
                        TransporterRegId =
                            t.TransporterRegId,

                        Title =
                            "New Shipment Assigned",

                        Message =
                            $"New shipment #{order.SenderOrderId}{legText} has been assigned to you.",

                        IsRead = false,

                        CreatedDate =
                            DateTime.UtcNow
                    });
            }

            await _repo.SaveChangesAsync();


            // EMAIL TRIGGER
            try
            {
                var sender =
                    await _repo.GetSenderByIdAsync(order.SenderRegId);

                // Sender mail
                await _emailService.SendSenderOrderConfirmationAsync(
                    sender.Email,
                    sender.SenderName,
                    result
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to send sender confirmation email for SenderOrderId: {SenderOrderId}",
                    senderOrderId
                );
            }

            // ✅ CHANGED: Transporter mail for EVERY transporter.
            // Each one is in its own try, so one failed email does not stop the others.
            foreach (var t in transporters)
            {
                try
                {
                    var transporter =
                        await _repo.GetTransporterByIdAsync(t.TransporterRegId);

                    await _emailService.SendTransporterAssignmentAsync(
                        transporter.Email,
                        transporter.TransporterName,
                        result
                    );
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Failed to send assignment email to transporter {TransporterRegId} for SenderOrderId: {SenderOrderId}",
                        t.TransporterRegId,
                        senderOrderId
                    );
                }
            }

            return result;
        }

        //     public async Task
        //  <SenderOrderConfirmationDto>
        //  GetOrderConfirmationAsync(
        //      int senderOrderId)
        //     {
        //         var result =
        //             await _repo
        //             .GetOrderConfirmationAsync(
        //                 senderOrderId);

        //         var order =
        //             await _repo
        //             .GetSenderOrderAsync(
        //                 senderOrderId);

        //         if (order == null)
        //             throw new Exception(
        //                 "Order not found");

        //         if (!order.TransporterRegId.HasValue)
        //             throw new Exception(
        //                 "Transporter not assigned");

        //         // Notify Sender

        //         await _repo.AddSenderNotificationAsync(
        //             new SenderDBNotifications
        //             {
        //                 SenderRegId =
        //                     order.SenderRegId,

        //                 Title =
        //                     "Booking Confirmed",

        //                 Message =
        //                     $"Your shipment #{order.SenderOrderId} has been booked successfully.",

        //                 IsRead = false,

        //                 CreatedDate =
        //                     DateTime.UtcNow
        //             });

        //         // Notify Transporter

        //         await _repo.AddTransporterNotificationAsync(
        //             new TransporterDBNotifications
        //             {
        //                 TransporterRegId =
        //                     order.TransporterRegId.Value,

        //                 Title =
        //                     "New Shipment Assigned",

        //                 Message =
        //                     $"New shipment #{order.SenderOrderId} has been assigned to you.",

        //                 IsRead = false,

        //                 CreatedDate =
        //                     DateTime.UtcNow
        //             });

        //         await _repo.SaveChangesAsync();


        //         // EMAIL TRIGGER
        //         try
        //         {
        //             var sender =
        //                 await _repo.GetSenderByIdAsync(order.SenderRegId);

        //             var transporter =
        //                 await _repo.GetTransporterByIdAsync(
        //                     order.TransporterRegId.Value);

        //             // Sender mail
        //             await _emailService.SendSenderOrderConfirmationAsync(
        //                 sender.Email,
        //                 sender.SenderName,
        //                 result
        //             );

        //             // Transporter mail
        //             await _emailService.SendTransporterAssignmentAsync(
        //                 transporter.Email,
        //                 transporter.TransporterName,
        //                 result
        //             );
        //         }
        //         catch (Exception ex)
        //         {
        //             _logger.LogError(
        //    ex,
        //    "Failed to send order confirmation emails for SenderOrderId: {SenderOrderId}",
        //    senderOrderId
        //);
        //         }

        //         return result;
        //     }

        // sender package delivery status

        public async Task<bool>
    UpdateSenderPackageDeliveryStatusAsync(
        UpdateSenderPackageDeliveryStatusDto dto)
        {
            return await _repo
                .UpdateSenderPackageDeliveryStatusAsync(dto);
        }



        public async Task<List<SenderOrdersTabDto>>
        GetSenderOrdersAsync(
            int senderId,
            string orderStatus)
        {
            return await _repo
                .GetSenderOrdersAsync(
                    senderId,
                    orderStatus);
        }

        public async Task<SenderRegisterDto?> GetSenderProfileAsync(int senderRegId)
        {
            return await _repo.GetSenderProfileAsync(senderRegId);
        }

        public async Task<bool> UpdateSenderProfileAsync(
    int senderRegId,
    UpdateSenderProfileDto dto)
        {
            return await _repo.UpdateSenderProfileAsync(
                senderRegId,
                dto);
        }

        public async Task<List<SenderDBNotifications>>
GetUnreadNotificationsAsync(int senderId)
    => await _repo.GetUnreadNotificationsAsync(senderId);

        public async Task MarkAsReadAsync(int senderId)
            => await _repo.MarkAllAsReadAsync(senderId);

        public async Task MarkEachNotificationReadAsync(int notificationId)
            => await _repo.MarkEachNotificationReadAsync(notificationId);

        // ---------------- ALTERNATE ADDRESS ----------------

        public Task<IEnumerable<SenderAlternateAddressDto>>
        GetAddressesAsync(int senderRegId)
            => _repo.GetAddressesBySenderIdAsync(senderRegId);

        public async Task<SenderAlternateAddressDto>
        AddAddressAsync(SenderAlternateAddressDto dto)
        {
            var entity = new SenderAlternateAddress
            {
                AltAddressId = dto.AltAddressId,
                SenderRegId = dto.SenderRegId,
                AltName = dto.AltName,
                AltPhoneNumber = dto.AltPhoneNumber,
                AltAddress = dto.AltAddress,
                AltTown = dto.AltTown,
                AltCity = dto.AltCity,
                AltState = dto.AltState,
                AltCountry = dto.AltCountry,
                AltPostalCode = dto.AltPostalCode,
                DeliveryNotes = dto.DeliveryNotes
            };

            return await _repo.AddAddressAsync(entity);
        }

        public Task<bool>
        DeleteAddressAsync(int id)
            => _repo.DeleteAddressAsync(id);



        // sender payment (Razorpay)

        private static (decimal amount, decimal gstAmount, decimal totalAmount) CalculateSenderAmount(decimal transportCost)
        {
            decimal amount = transportCost;
            decimal gstAmount = amount * 0m;      // GST rate unchanged (0%)
            return (amount, gstAmount, amount + gstAmount);
        }

        public async Task<SenderRazorpayOrderResponseDto> CreateRazorpayOrderAsync(int senderOrderId)
        {
            var order = await _repo.GetSenderOrderAsync(senderOrderId);
            if (order == null)
                throw new Exception("Order not found");

            if (order.OrderStatus == "Booked")
                throw new Exception("Order already paid");

            // amount comes from the order's legs (50 per transporter, or the single-transporter price)
            var transportCost = await _repo.GetSenderOrderTransportCostAsync(senderOrderId);

            // old orders without legs: use the charge saved on the order itself
            if (transportCost <= 0)
                transportCost = order.TransporterCharges ?? 50m;     

            if (transportCost <= 0)
                throw new Exception("Order amount not found");

            var (amount, gstAmount, totalAmount) = CalculateSenderAmount(transportCost);

            long amountInPaise = (long)Math.Round(totalAmount * 100, MidpointRounding.AwayFromZero);


            var client = new RazorpayClient(_razorpayKeyId, _razorpayKeySecret);

            var options = new Dictionary<string, object>
    {
        { "amount", amountInPaise },
        { "currency", "INR" },
        { "receipt", $"sender_rcpt_{senderOrderId}" },
        { "payment_capture", 1 },
        { "notes", new Dictionary<string, string>
            {
                { "senderOrderId", senderOrderId.ToString() }   // same idea as Stripe metadata
            }
        }
    };

            Razorpay.Api.Order razorpayOrder = client.Order.Create(options);

            return new SenderRazorpayOrderResponseDto
            {
                RazorpayOrderId = razorpayOrder["id"].ToString(),
                Amount = amountInPaise,
                Currency = "INR",
                KeyId = _razorpayKeyId
            };
        }


        public async Task<bool> ConfirmRazorpayPaymentAsync(ConfirmSenderPaymentDto dto)
        {
            var order = await _repo.GetSenderOrderAsync(dto.SenderOrderId);
            if (order == null)
                throw new Exception("Order not found");

            if (order.OrderStatus == "Booked")
                throw new Exception("Order already paid");

            // Replay protection (add this repo method, see note below)
            var existing = await _repo.GetSenderPaymentByGatewayPaymentIdAsync(dto.RazorPayPaymentIntentId);
            if (existing != null)
                throw new Exception("Payment has already been processed.");

            // 1. Verify signature: HMAC-SHA256 of "razorpay_order_id|razorpay_payment_id"
            string payload = $"{dto.RazorpayOrderId}|{dto.RazorPayPaymentIntentId}";
            string generatedSignature;
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_razorpayKeySecret)))
            {
                var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
                generatedSignature = BitConverter.ToString(hash).Replace("-", "").ToLower();
            }

            if (generatedSignature != dto.RazorpaySignature)
                throw new Exception("Payment signature verification failed.");

            //if (!CryptographicOperations.FixedTimeEquals(
            //        Encoding.UTF8.GetBytes(generatedSignature),
            //        Encoding.UTF8.GetBytes(dto.RazorpaySignature ?? "")))
            //    throw new Exception("Payment signature verification failed.");

            var client = new RazorpayClient(_razorpayKeyId, _razorpayKeySecret);

            // 2. Make sure this Razorpay order really belongs to this sender order
            Razorpay.Api.Order rzpOrder = client.Order.Fetch(dto.RazorpayOrderId);
            if (rzpOrder["receipt"]?.ToString() != $"sender_rcpt_{dto.SenderOrderId}")
                throw new Exception("Razorpay order does not belong to this sender order.");

            // 3. Fetch payment (works for card, UPI, etc.)
            Razorpay.Api.Payment rzpPayment = client.Payment.Fetch(dto.RazorPayPaymentIntentId);

            if (rzpPayment["order_id"]?.ToString() != dto.RazorpayOrderId)
                throw new Exception("Payment does not belong to this Razorpay order.");

            string status = rzpPayment["status"]?.ToString();
            long paidAmount = Convert.ToInt64(rzpPayment["amount"]);

            // Cards can still be "authorized"; capture explicitly
            if (status == "authorized")
            {
                var captureOptions = new Dictionary<string, object>
{
    { "amount", paidAmount },
    { "currency", "INR" }
};
                rzpPayment = rzpPayment.Capture(captureOptions);
                status = rzpPayment["status"]?.ToString();
            }

            if (status != "captured")
                throw new Exception($"Payment not captured. Status: {status}");

            // 4. Verify the amount

           // var order = await _repo.GetSenderOrderAsync(dto.SenderOrderId);
            if (order == null)
                throw new Exception("Order not found");

            if (order.OrderStatus == "Booked")
                throw new Exception("Order already paid");

            var charge = order.TransporterCharges ?? 0m;
            if (charge <= 0)
                throw new Exception("Order amount not found");

            var (amount, gstAmount, totalAmount) = CalculateSenderAmount(charge);


            long expectedPaise = (long)Math.Round(totalAmount * 100, MidpointRounding.AwayFromZero);
            if (paidAmount != expectedPaise)
                throw new Exception("Paid amount does not match order amount.");

            // 5. Real payment method from Razorpay (not from the client)
            string method = rzpPayment["method"]?.ToString() switch
            {
                "card" => "Card",
                "upi" => "UPI",
                "netbanking" => "NetBanking",
                "wallet" => "Wallet",
                _ => "Other"
            };

            var payment = new SenderOrderPayment
            {
                SenderOrderId = dto.SenderOrderId,
                StripePaymentIntentId = dto.RazorPayPaymentIntentId,   // razorpay_payment_id
                Amount = amount,
                GstAmount = gstAmount,
                TotalAmount = totalAmount,
                PaymentMethod = method,
                PaymentStatus = "Paid",
                PaidAt = DateTime.UtcNow
            };

            await _repo.AddSenderOrderPaymentAsync(payment);

            order.TransporterRegId = dto.TransporterRegId;
            order.TransporterPlanId = dto.TransporterPlanId;
            order.OrderStatus = "Booked";

            await _repo.SaveChangesAsync();

            return true;
        }

    }
}