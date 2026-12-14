using Microsoft.AspNetCore.Mvc;
using mytown.DTOs;
using mytown.Services;
using mytown.Services.Interfaces;
using MyTown.Models;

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

        // GET api/transporter/local-plan/form-data/5
        // Options (vehicle types, radius chips, time slots, limits) + prefilled values
        [HttpGet("form-data/{transporterRegId:int}")]
        public async Task<IActionResult> GetFormData(int transporterRegId)
        {
            var result = await _service.GetFormDataAsync(transporterRegId);
            if (!result.Success)
                return NotFound(new { message = result.Error });

            return Ok(result.Data);
        }

        // POST api/transporter/local-plan
        [HttpPost]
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
                return BadRequest(new { message = result.Error });

            return CreatedAtAction(nameof(GetById), new { localPlanId = result.Data!.LocalPlanId },
                new { message = "Local plan created successfully.", data = result.Data });
        }

        // GET api/transporter/local-plan/12
        [HttpGet("{localPlanId:int}")]
        public async Task<IActionResult> GetById(int localPlanId)
        {
            var plan = await _service.GetByIdAsync(localPlanId);
            if (plan == null)
                return NotFound(new { message = "Local plan not found." });

            return Ok(plan);
        }

        // GET api/transporter/local-plan/by-transporter/5   (for "All Plans")
        [HttpGet("by-transporter/{transporterRegId:int}")]
        public async Task<IActionResult> GetByTransporter(int transporterRegId)
        {
            var plans = await _service.GetByTransporterAsync(transporterRegId);
            return Ok(plans);   // empty list, not 404, when there are none
        }
    }
}