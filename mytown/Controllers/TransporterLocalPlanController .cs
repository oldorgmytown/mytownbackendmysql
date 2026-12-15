using Microsoft.AspNetCore.Mvc;
using mytown.DTOs;
using mytown.Services.Interfaces;

namespace mytown.Controllers
{
    [ApiController]
    [Route("api/transporter/local-plan")]
    public class TransporterLocalPlanController : ControllerBase
    {
        private readonly ILocalPlanService _service;

        public TransporterLocalPlanController(ILocalPlanService service)
        {
            _service = service;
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
    }
}