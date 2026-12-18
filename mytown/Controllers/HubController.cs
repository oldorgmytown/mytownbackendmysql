using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using mytown.Controllers.Helpers;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Models.mytown.DataAccess;
using mytown.Services;
using mytown.Services.Implementations;
using mytown.Services.Interfaces;
using System.Globalization;
using System.Runtime.CompilerServices;



namespace mytown.Controllers
{
    [Route("api/hub")]
    [ApiController]
    public class HubController : ControllerBase
    {
        private readonly IHubService _hubService;
        private readonly ILogger<HubController> _logger;
        private readonly IEmailService _emailService;
        private readonly ITransporterDashboardService _service;
        private readonly IStorePayoutService _storePayoutService;
        private readonly ITransporterPayoutService _transporterPayoutService;
        private readonly ILocalPlanService _localPlanService;

        public HubController(IHubService hubService,
                             ILogger<HubController> logger, IEmailService emailService, ITransporterDashboardService service, IStorePayoutService storePayoutService, ITransporterPayoutService transporterPayoutService, ILocalPlanService localPlanService)
        {
            _hubService = hubService ?? throw new ArgumentNullException(nameof(hubService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _emailService = emailService ?? throw new ArgumentNullException(nameof(emailService));
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _storePayoutService = storePayoutService ?? throw new ArgumentNullException(nameof(storePayoutService));
            _transporterPayoutService = transporterPayoutService ?? throw new ArgumentNullException(nameof(transporterPayoutService));
            _localPlanService = localPlanService ?? throw new ArgumentNullException(nameof(localPlanService));
        }

        // GET: api/hub/locations
        [HttpGet("get_allhub_locations")]
        public async Task<IActionResult> GetAllHubLocations()
        {
            var hubs = await _hubService.GetAllHubLocationsAsync();
            return Ok(hubs);
        }

        // Hub dashboard: GET api/hub/store-orders-onhub?hubId=1&month=9&year=2026
        // Admin panel:   GET api/hub/store-orders-onhub?month=9&year=2026
        [HttpGet("store-orders-onhub")]
        public async Task<IActionResult> GetStoreOrders(
            [FromQuery] int? hubId, [FromQuery] int? month, [FromQuery] int? year)
        {
            if (hubId.HasValue && hubId <= 0)
                return BadRequest(new { message = "hubId is invalid." });
            if (month.HasValue && (month < 1 || month > 12))
                return BadRequest(new { message = "Month must be between 1 and 12." });

            var data = await _hubService.GetTransporterStoreOrdersAsync(hubId, month, year);
            return Ok(data);
        }

        [HttpGet("sender-orders-onhub")]
        public async Task<IActionResult> GetSenderOrders(
            [FromQuery] int? hubId, [FromQuery] int? month, [FromQuery] int? year)
        {
            if (hubId.HasValue && hubId <= 0)
                return BadRequest(new { message = "hubId is invalid." });
            if (month.HasValue && (month < 1 || month > 12))
                return BadRequest(new { message = "Month must be between 1 and 12." });

            var data = await _hubService.GetTransporterSenderOrdersAsync(hubId, month, year);
            return Ok(data);
        }

        [HttpGet("get_store-orders_verified")]
        public async Task<IActionResult> GetVerification(int storeOrderId)
        {
            var data = await _hubService.GetVerificationAsync(storeOrderId);
            return Ok(data);   // null if the hub hasn't started verification yet
        }

        // PUT: api/hub/store-orders/490/verification
        //    [HttpPut("save-store-orders_verification")]
        //    public async Task<IActionResult> SaveVerification(
        //int storeOrderId, [FromBody] SaveHubVerificationDto dto)
        //    {
        //        // 1. Save all verification checks first
        //        var result = await _hubService.SaveVerificationAsync(storeOrderId, dto);

        //        if (!result.Success)
        //            return result.Error == "Store order not found."
        //                ? NotFound(new { message = result.Error })
        //                : BadRequest(new { message = result.Error });

        //        // 2. Package not verified: nothing more to do
        //        if (!dto.TransporterVerified)
        //            return Ok(result.Data);

        //        // 3. Package verified: trigger payout
        //        try
        //        {
        //            var payoutResult = await _storePayoutService.CreatePayoutAsync(storeOrderId);

        //            return Ok(new
        //            {
        //                verification = result.Data,
        //                payoutTriggered = payoutResult.Success,
        //                payoutError = payoutResult.Message
        //            });
        //        }
        //        catch (Exception ex)
        //        {
        //            // Verification is already saved, so don't fail the whole request
        //            return Ok(new
        //            {
        //                verification = result.Data,
        //                payoutTriggered = false,
        //                payoutError = ex.Message
        //            });
        //        }
        //    }

        [HttpPut("save-store-orders_verification")]
        public async Task<IActionResult> SaveVerification(
int storeOrderId, [FromBody] SaveHubVerificationDto dto)
        {
            // 1. Save all verification checks first
            var result = await _hubService.SaveVerificationAsync(storeOrderId, dto);

            if (!result.Success)
                return result.Error == "Store order not found."
                    ? NotFound(new { message = result.Error })
                    : BadRequest(new { message = result.Error });

            bool isOriginHub = result.Data!.LegNumber == 0;

            // 2. Last hub, package just verified: try to match a local transporter now.
            //    A failure here must never undo the saved verification.
            object? localDelivery = null;
            if (!isOriginHub && result.Data.HubStatus == "Package Reached Hub")
            {
                try
                {
                    var match = await _localPlanService.AutoMatchAfterVerificationAsync(
                        storeOrderId, dto.HubId, result.Data.LegNumber);

                    if (match != null)
                        localDelivery = new
                        {
                            assigned = match.Success,
                            message = match.Success ? "Local transporter assigned." : match.Error,
                            data = match.Data
                        };
                }
                catch (Exception ex)
                {
                    localDelivery = new { assigned = false, message = ex.Message, data = (object?)null };
                }
            }

            // 2. Decide whether a payout is due
            if (isOriginHub)
            {
                // origin hub: business payout, only when "Transporter verified" is ticked (as today)
                if (!dto.TransporterVerified)
                    return Ok(result.Data);
            }
            else
            {
                // middle hub: the transporter who delivered here is paid once the hub has verified the package
                if (result.Data.HubStatus != "Package Reached Hub" &&
                    result.Data.HubStatus != "Handed Over")
                    return Ok(result.Data);
            }

            // 3. Trigger payout
            try
            {
                // origin hub = business payout (as today); middle hub = transporter payout
                var payoutResult = isOriginHub
                    ? await _storePayoutService.CreatePayoutAsync(storeOrderId)
                    : await _transporterPayoutService.CreatePayoutAsync(storeOrderId);

                return Ok(new
                {
                    verification = result.Data,
                    payoutTriggered = payoutResult.Success,
                    payoutError = payoutResult.Message
                });
            }
            catch (Exception ex)
            {
                // Verification is already saved, so don't fail the whole request
                return Ok(new
                {
                    verification = result.Data,
                    payoutTriggered = false,
                    payoutError = ex.Message
                });
            }
        }
        // GET: api/hub/sender-orders/12/verification
        [HttpGet("get-sender-orders-verified")]
        public async Task<IActionResult> GetSenderVerification(int senderOrderId)
        {
            var data = await _hubService.GetSenderVerificationAsync(senderOrderId);
            return Ok(data);   // null if verification hasn't started
        }

        // PUT: api/hub/sender-orders/12/verification
        //[HttpPut("save-sender-orders-verification")]
        //public async Task<IActionResult> SaveSenderVerification(
        //    int senderOrderId, [FromBody] SaveHubVerificationDto dto)
        //{
        //    var result = await _hubService.SaveSenderVerificationAsync(senderOrderId, dto);

        //    if (!result.Success)
        //        return result.Error == "Sender order not found."
        //            ? NotFound(new { message = result.Error })
        //            : BadRequest(new { message = result.Error });

        //    return Ok(result.Data);
        //}


        [HttpPut("save-sender-orders-verification")]
        public async Task<IActionResult> SaveSenderVerification(
    int senderOrderId, [FromBody] SaveHubVerificationDto dto)
        {
            var result = await _hubService.SaveSenderVerificationAsync(senderOrderId, dto);

            if (!result.Success)
                return result.Error == "Sender order not found."
                    ? NotFound(new { message = result.Error })
                    : BadRequest(new { message = result.Error });

            // transporter who delivered to this (later) hub is paid when the hub verifies the package
            if (result.Data!.LegNumber >= 1 &&
        (result.Data.HubStatus == "Package Reached Hub" || result.Data.HubStatus == "Handed Over"))
            
                {
                try
                {
                    var payout = await _transporterPayoutService.CreateSenderLegPayoutsAsync(senderOrderId);

                    if (!payout.Success)
                        _logger.LogWarning("Sender payout failed for {Id}: {Message}", senderOrderId, payout.Message);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Sender payout threw for {Id}", senderOrderId);
                }
            }

            return Ok(result.Data);
        }
        // GET: api/hub/store-orders/490/details
        [HttpGet("get-store-orders-details")]
        public async Task<IActionResult> GetStoreOrderDetails(int storeOrderId)
        {
            var data = await _hubService.GetStoreOrderDetailsAsync(storeOrderId);

            if (data == null)
                return NotFound(new { message = "Store order not found or no transporter assigned." });

            return Ok(data);
        }

        // GET: api/hub/sender-orders/12/details
        [HttpGet("get-sender-orders-details")]
        public async Task<IActionResult> GetSenderOrderDetails(int senderOrderId)
        {
            var data = await _hubService.GetSenderOrderDetailsAsync(senderOrderId);

            if (data == null)
                return NotFound(new { message = "Sender order not found or no transporter assigned." });

            return Ok(data);
        }

   
        // Hub:   GET api/hub/store-order-summary-counts?hubId=1&month=9&year=2026
        // Admin: GET api/hub/store-order-summary-counts?month=9&year=2026
        [HttpGet("store-order-summary-counts")]
        public async Task<IActionResult> GetStoreOrderCounts(
            [FromQuery] int? hubId, [FromQuery] int? month, [FromQuery] int? year)
        {
            var m = month ?? DateTime.Today.Month;
            var y = year ?? DateTime.Today.Year;

            if (hubId.HasValue && hubId <= 0)
                return BadRequest(new { message = "hubId is invalid." });
            if (m < 1 || m > 12)
                return BadRequest(new { message = "Month must be between 1 and 12." });
            if (y < 2000 || y > 2100)
                return BadRequest(new { message = "Invalid year." });

            return Ok(await _hubService.GetStoreOrderCountsAsync(m, y, hubId));
        }

        // GET: api/hub/sender-order-summary-counts?month=9&year=2026&hubId=1
        [HttpGet("sender-order-summary-counts")]
        public async Task<IActionResult> GetSenderOrderCounts(
            [FromQuery] int? hubId, [FromQuery] int? month, [FromQuery] int? year)
        {
            var m = month ?? DateTime.Today.Month;
            var y = year ?? DateTime.Today.Year;

            if (hubId.HasValue && hubId <= 0)
                return BadRequest(new { message = "hubId is invalid." });
            if (m < 1 || m > 12)
                return BadRequest(new { message = "Month must be between 1 and 12." });
            if (y < 2000 || y > 2100)
                return BadRequest(new { message = "Invalid year." });

            return Ok(await _hubService.GetSenderOrderCountsAsync(m, y, hubId));
        }

        // POST: api/hub/send-pckrdy-transporter-email

        //    [HttpPost("send-pckrdy-transporter-email")]
        //    public async Task<IActionResult> SendTransporterEmail(
        //[FromQuery] string? transporteremail,
        //[FromQuery] string? transportername,
        //[FromQuery] string? packagedimensions,
        //[FromQuery] int transporterRegId,
        //[FromQuery] int storeOrderId,
        //[FromBody] HubLoginDto dto)
        //    {
        //        if (string.IsNullOrWhiteSpace(transporteremail))
        //            return BadRequest(new { message = "Transporter email is required." });
        //        if (transporterRegId <= 0 || storeOrderId <= 0)
        //            return BadRequest(new { message = "transporterRegId and storeOrderId are required." });

        //        try
        //        {
        //            await _emailService.SendTransporterHubEmailAsync(
        //                transporteremail,
        //                string.IsNullOrWhiteSpace(transportername) ? "Transporter" : transportername,
        //                packagedimensions ?? string.Empty,
        //                dto);
        //        }
        //        catch (Exception ex)
        //        {
        //            _logger.LogError(ex, "Failed to send package-ready email to transporter {Email}", transporteremail);
        //            return StatusCode(500, new { message = "Failed to send email to transporter." });
        //        }

        //        // Email succeeded. A notification failure should not fail the request.
        //        try
        //        {
        //            var transporterNotification = new TransporterDBNotifications
        //            {
        //                TransporterRegId = transporterRegId,
        //                Title = "Package Ready at Hub",
        //                Message = $"Order #{storeOrderId} package has reached the hub and is ready for pickup."
        //            };

        //            await _service.AddTransporterNotificationAsync(transporterNotification);
        //        }
        //        catch (Exception ex)
        //        {
        //            _logger.LogError(ex, "Email sent but notification failed for transporter {Id}, store order {storeOrderId}",
        //                transporterRegId, storeOrderId);
        //            return Ok(new { message = "Email sent to transporter. Notification could not be saved." });
        //        }

        //        return Ok(new { message = "Email sent and notification added for transporter." });
        //    }

        [HttpPost("send-pckrdy-transporter-email")]
        public async Task<IActionResult> SendTransporterEmail(
    [FromQuery] string? transporteremail,
    [FromQuery] string? transportername,
    [FromQuery] string? packagedimensions,
    [FromQuery] int transporterRegId,
    [FromQuery] int storeOrderId,
    [FromBody] HubLoginDto dto)
        {
            // ✅ NEW: with several transporters, the recipient is the transporter who picks up from THIS hub
            try
            {
                var pickup = await _service.GetPickupTransporterAsync(storeOrderId, dto.Pin);
                if (pickup != null && pickup.IsLocalLeg)
                    return Ok(new { message = "The local transporter is notified automatically when the match is made." });
                if (pickup != null)
                {
                    transporterRegId = pickup.TransporterRegId;
                    transportername = pickup.Name;
                    transporteremail = pickup.Email;
                }
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }

            if (string.IsNullOrWhiteSpace(transporteremail))
                return BadRequest(new { message = "Transporter email is required." });
            if (transporterRegId <= 0 || storeOrderId <= 0)
                return BadRequest(new { message = "transporterRegId and storeOrderId are required." });

            try
            {
                await _emailService.SendTransporterHubEmailAsync(
                    transporteremail,
                    string.IsNullOrWhiteSpace(transportername) ? "Transporter" : transportername,
                    packagedimensions ?? string.Empty,
                    dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send package-ready email to transporter {Email}", transporteremail);
                return StatusCode(500, new { message = "Failed to send email to transporter." });
            }

            // Email succeeded. A notification failure should not fail the request.
            try
            {
                var transporterNotification = new TransporterDBNotifications
                {
                    TransporterRegId = transporterRegId,
                    Title = "Package Ready at Hub",
                    // ✅ changed: includes the hub name, so transporter 2 knows which hub
                    Message = $"Order #{storeOrderId} package has reached {dto.HubName} and is ready for pickup."
                };

                await _service.AddTransporterNotificationAsync(transporterNotification);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email sent but notification failed for transporter {Id}, store order {storeOrderId}",
                    transporterRegId, storeOrderId);
                return Ok(new { message = "Email sent to transporter. Notification could not be saved." });
            }

            return Ok(new { message = "Email sent and notification added for transporter." });
        }


      
}
}