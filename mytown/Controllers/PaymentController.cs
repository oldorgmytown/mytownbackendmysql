using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Models.DTOs;
using mytown.Services.Interfaces;
using Stripe;

namespace mytown.Controllers
{
   // [Authorize]
    [Route("api/shoppingcart/payment")]
    [ApiController]
    public class PaymentController : ControllerBase
    {
        private readonly IPaymentService _paymentService;
        private readonly IEmailService _emailService;
        private readonly ILogger<OrderController> _logger;
        private readonly IConfiguration _configuration;

        public PaymentController(
            IPaymentService paymentService,
            ILogger<OrderController> logger,
            IEmailService emailService,
            IConfiguration configuration)
        {
            _paymentService = paymentService;
            _logger = logger;
            _emailService = emailService;
            _configuration = configuration;
        }

        //[HttpPost("AddPayment")]
        //public async Task<IActionResult> AddPayment([FromBody] PaymentRequestModel model)
        //{
        //    if (model == null || model.OrderId <= 0 || model.AmountPaid <= 0 || string.IsNullOrEmpty(model.PaymentMethod))
        //    {
        //        return BadRequest("Invalid payment details.");
        //    }

        //    var payment = _paymentService.AddPayment(model.OrderId, model.AmountPaid, model.PaymentMethod);

        //    //// STORE DETAILS
        //    //var storeDetails = _paymentService.GetStoreDetailsByOrderId(model.OrderId);

        //    //foreach (var store in storeDetails)
        //    //{
        //    //    if (!string.IsNullOrEmpty(store.BusEmail))
        //    //    {
        //    //        await _emailService.SendBusinessnotification(store.BusEmail, store.Businessname, model.OrderId);
        //    //    }
        //    //}

        //    // SHIPPING DETAILS
        //    var shippingDetails = _paymentService.GetShippingDetailsByOrderId(model.OrderId);

        //    foreach (var shipping in shippingDetails)
        //    {
        //        await _paymentService.SendCourierEmailAsync(shipping.BranchId, shipping.ShippingDetailId);
        //    }

        //    //// SHOPPER DETAILS
        //    //var shopper = _paymentService.GetShopperDetailsByOrderId(model.OrderId);

        //    //if (shopper != null && !string.IsNullOrEmpty(shopper.Email))
        //    //{
        //    //    await _emailService.SendShopperNotification(
        //    //        shopper.Email,
        //    //        shopper.Username,
        //    //        model.OrderId,
        //    //        model.AmountPaid
        //    //    );
        //    //}

        //    return Ok(new { message = "Payment successful!", paymentId = payment.PaymentId });
        //}



        // ------------------ Payment Intent ------------------------

        private string GetCurrencyFromCountry(string countryName)
        {
            var countryCurrencyMapping = new Dictionary<string, string>
            {
                { "United States", "usd" },
                { "India", "inr" },
                { "United Kingdom", "gbp" },
                { "European Union", "eur" },
                { "Japan", "jpy" }
            };

            return countryCurrencyMapping.ContainsKey(countryName)
                ? countryCurrencyMapping[countryName]
                : null;
        }

        [HttpPost("create-payment-intent")]
        public async Task<IActionResult> CreatePaymentIntent(CreatePaymentIntentRequestDto request)
        {
            try
            {
                var result = await _paymentService.CreatePaymentIntentAsync(request.OrderId);
                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        //[HttpPost("add-payment")]
        //public async Task<IActionResult> AddPayment([FromBody] PaymentRequestModel model)
        //{
        //    if (model == null || model.OrderId <= 0 || string.IsNullOrEmpty(model.PaymentMethod) || string.IsNullOrEmpty(model.StripePaymentIntentId))
        //        return BadRequest("Invalid payment details.");

        //    var payment = await _paymentService.AddPaymentAsync(model.OrderId, model.StripePaymentIntentId, model.PaymentMethod);


        //    // 2️⃣ One loop = one store
        //    await _paymentService.ProcessPostPaymentAsync(model.OrderId);
           

        //    return Ok(new { message = "Payment successful!", paymentId = payment.PaymentId });
        //}


        [HttpPost("create-razorpay-order")]
        public async Task<IActionResult> CreateRazorpayOrder([FromBody] int orderId)
        {
            var result = await _paymentService.CreateRazorpayOrderAsync(orderId);
            return Ok(result);
        }

        [HttpPost("verify-razorpay-payment")]
        public async Task<IActionResult> VerifyRazorpayPayment([FromBody] RazorpayVerifyDto dto)
        {
            var result = await _paymentService.AddRazorpayPaymentAsync(
                dto.OrderId, dto.RazorpayOrderId, dto.RazorpayPaymentId, dto.RazorpaySignature);

            try
            {
                await _paymentService.ProcessPostPaymentAsync(dto.OrderId);
            }
            catch (Exception ex)
            {
                // temporary: shows the real cause in the Response tab
                return StatusCode(500, new { message = ex.Message, detail = ex.ToString() });
            }

            return Ok(result);
        }
        [HttpGet("stripe-test")]
        public async Task<IActionResult> TestStripe()
        {
            var service = new PaymentIntentService();
            var intent = await service.CreateAsync(new PaymentIntentCreateOptions
            {
                Amount = 100, // ₹1.00
                Currency = "inr"
            });

            return Ok(new
            {
                intent.Id,
                intent.Status
            });
        }

        [HttpPost("add-payment")]
        public async Task<IActionResult> AddPayment(
    [FromBody] PaymentRequestModel model,
    [FromServices] mytown.Services.Interfaces.IStripePayoutService stripePayouts,
    [FromServices] Microsoft.Extensions.Logging.ILoggerFactory loggerFactory)
        {
            if (model == null || model.OrderId <= 0 || string.IsNullOrEmpty(model.PaymentMethod) || string.IsNullOrEmpty(model.StripePaymentIntentId))
                return BadRequest(new { error = "Invalid payment details." });

            int paymentId;
            try
            {
                var payment = await _paymentService.AddPaymentAsync(
                    model.OrderId, model.StripePaymentIntentId, model.PaymentMethod);
                paymentId = payment.PaymentId;
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }

            // One loop = one store
            await _paymentService.ProcessPostPaymentAsync(model.OrderId);

            // A payout problem must not make the shopper's payment fail
            try
            {
                await stripePayouts.SendOwnerSharesAsync(model.OrderId, model.StripePaymentIntentId);
            }
            catch (Exception ex)
            {
                Microsoft.Extensions.Logging.LoggerExtensions.LogError(
                    loggerFactory.CreateLogger("StripePayouts"),
                    ex, "Owner payouts failed for order {OrderId}", model.OrderId);
            }

            return Ok(new { message = "Payment successful!", paymentId });
        }

    }
}
