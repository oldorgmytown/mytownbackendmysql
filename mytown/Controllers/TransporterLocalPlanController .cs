using Microsoft.AspNetCore.Mvc;
using mytown.DTOs;
using mytown.Models.DTO_s;
using mytown.Services.Interfaces;

namespace mytown.Controllers
{
    [ApiController]
    [Route("api/transporter/local-plan")]
    public class TransporterLocalPlanController : ControllerBase
    {
        private readonly ILocalPlanService _service;
        private readonly ITransporterPayoutService _transporterPayoutService;
        private readonly ILogger<TransporterDashboardController> _logger;

        public TransporterLocalPlanController(ILocalPlanService service, ITransporterPayoutService transporterPayoutService, ILogger<TransporterDashboardController> logger)
        {
            _service = service;
            _transporterPayoutService = transporterPayoutService;
            _logger = logger;
        }

        // Page load: options + prefilled values
        // GET api/transporter/local-plan/get-details?transporterRegId=5
        [HttpGet("get-details")]
        public async Task<IActionResult> GetFormData([FromQuery] int transporterRegId)
        {
            var result = await _service.GetFormDataAsync(transporterRegId);
            if (!result.Success)
                return NotFound(new { message = result.Error });

            return Ok(result.Data);
        }

        // "Submit Delivery Plan": saves plan + pincodes + all date/time slots
        // POST api/transporter/local-plan/create-plan
        [HttpPost("create-plan")]
        public async Task<IActionResult> Create([FromBody] LocalPlanCreateDto dto)
        {
            if (!ModelState.IsValid)
            {
                var firstError = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "Invalid data.";
                return BadRequest(new { message = firstError });
            }

            var result = await _service.CreateAsync(dto);
            if (!result.Success)
                return result.IsNotFound
                    ? NotFound(new { message = result.Error })
                    : BadRequest(new { message = result.Error });

            return Ok(new { message = "Delivery plan submitted successfully.", data = result.Data });
        }

        // GET api/transporter/local-plan/get-byplanid?localPlanId=12
        [HttpGet("get-byplanid")]
        public async Task<IActionResult> GetById([FromQuery] int localPlanId)
        {
            var plan = await _service.GetByIdAsync(localPlanId);
            if (plan == null)
                return NotFound(new { message = "Local plan not found." });

            return Ok(plan);
        }

        // "All Plans"
        // GET api/transporter/local-plan/by-transporter?transporterRegId=5
        [HttpGet("by-transporter")]
        public async Task<IActionResult> GetByTransporter([FromQuery] int transporterRegId)
        {
            var plans = await _service.GetByTransporterAsync(transporterRegId);
            return Ok(plans);   // empty list, not 404, when there are none
        }

        [HttpPut("update-plan")]
        public async Task<IActionResult> Update([FromQuery] int localPlanId, [FromBody] LocalPlanUpdateDto dto)
        {
            if (!ModelState.IsValid)
            {
                var firstError = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "Invalid data.";
                return BadRequest(new { message = firstError });
            }

            var result = await _service.UpdateAsync(localPlanId, dto);
            if (!result.Success)
                return result.IsNotFound
                    ? NotFound(new { message = result.Error })
                    : BadRequest(new { message = result.Error });

            return Ok(new { message = "Delivery plan updated successfully.", data = result.Data });
        }

        // POST api/transporter/local-plan/create-request
        [HttpPost("match-request")]
        public async Task<IActionResult> CreateRequest([FromBody] LocalPlanRequestCreateDto dto)
        {
            if (!ModelState.IsValid)
            {
                var firstError = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "Invalid data.";
                return BadRequest(new { message = firstError });
            }

            var result = await _service.CreateMatchRequestAsync(dto);
            if (!result.Success)
                return result.IsNotFound
                    ? NotFound(new { message = result.Error })
                    : BadRequest(new { message = result.Error });


            return Ok(new { message = "Request sent to transporter.", data = result.Data });
        }

        // POST api/transporter/local-plan/check-local-delivery?storeOrderId=12&hubId=4
        [HttpPost("check-local-delivery")]
        public async Task<IActionResult> CheckLocalDelivery([FromQuery] int storeOrderId, [FromQuery] int hubId)
        {
            if (storeOrderId <= 0 || hubId <= 0)
                return BadRequest(new { message = "Store order id and hub id are required." });

            var result = await _service.CheckLocalDeliveryAsync(storeOrderId, hubId);
            if (!result.Success)
                return result.IsNotFound
                    ? NotFound(new { message = result.Error })
                    : BadRequest(new { message = result.Error });

            return Ok(new { message = "Local transporter assigned.", data = result.Data });
        }

        // GET api/transporter/local-plan/my-deliveries?transporterRegId=7
        [HttpGet("my-deliveries")]
        public async Task<IActionResult> GetMyDeliveries([FromQuery] int transporterRegId)
        {
            var list = await _service.GetLocalDeliveriesAsync(transporterRegId);
            return Ok(list);   // empty list when there are none
        }

        // PUT api/transporter/local-plan/update-delivery-status
        [HttpPut("update-delivery-status")]
        public async Task<IActionResult> UpdateDeliveryStatus([FromBody] LocalDeliveryStatusDto dto)
        {
            if (!ModelState.IsValid)
            {
                var firstError = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "Invalid data.";
                return BadRequest(new { message = firstError });
            }

            var result = await _service.UpdateLocalDeliveryStatusAsync(dto);
            if (!result.Success)
                return result.IsNotFound
                    ? NotFound(new { message = result.Error })
                    : BadRequest(new { message = result.Error });

            // final delivery: pay the local transporter. A payout problem must not undo the delivery update.
            bool payoutTriggered = false;
            string? payoutError = null;

            if (result.Data!.IsFinalDelivery)
            {
                try
                {
                    var payout = await _transporterPayoutService.CreatePayoutAsync(result.Data.StoreOrderId);
                    payoutTriggered = payout.Success;
                    if (!payout.Success)
                    {
                        payoutError = payout.Message;
                        _logger.LogWarning("Local transporter payout failed for store order {Id}: {Message}",
                            result.Data.StoreOrderId, payout.Message);
                    }
                }
                catch (Exception ex)
                {
                    payoutError = ex.Message;
                    _logger.LogError(ex, "Local transporter payout threw for store order {Id}", result.Data.StoreOrderId);
                }
            }

            return Ok(new
            {
                message = $"Delivery status updated to '{dto.NewStatus}'.",
                data = result.Data,
                payoutTriggered,
                payoutError
            });
        }


        // PUT api/transporter/local-plan/deactivate-plan?localPlanId=12
        [HttpPut("deactivate-plan")]
        public async Task<IActionResult> Deactivate([FromQuery] int localPlanId, [FromBody] LocalPlanDeactivateDto dto)
        {
            if (!ModelState.IsValid)
            {
                var firstError = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "Invalid data.";
                return BadRequest(new { message = firstError });
            }

            var result = await _service.DeactivateAsync(localPlanId, dto);
            if (!result.Success)
                return result.IsNotFound
                    ? NotFound(new { message = result.Error })
                    : BadRequest(new { message = result.Error });

            return Ok(new { message = result.Data!.Message, data = result.Data });
        }

    }
}