using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using mytown.DTOs;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Models.mytown.DataAccess;
using mytown.Services.Implementations;
using mytown.Services.Interfaces;
using System.Globalization;

namespace mytown.Controllers
{
    //[Authorize]
    [ApiController]
    [Route("api/businessservices")]
    public class BusinessServiceController : ControllerBase
    {
        private readonly IServicesProfile _service;
        public BusinessServiceController(IServicesProfile service)
        {
            _service = service;
        }

        [HttpGet("GetBusinessServices")]
        public async Task<IActionResult> GetAllServices()
        {
            var services = await _service.GetAllServicesAsync();
            return Ok(services);
        }

        [HttpGet("Service_Subcategories/{busServId}")]
        public async Task<IActionResult> GetByBusServId(int busServId)
        {
            var result = await _service.GetByBusServIdAsync(busServId);

            if (result == null || !result.Any())
            {
                return NotFound(new
                {
                    message = "No service subcategories found"
                });
            }

            return Ok(result);
        }

        [HttpPost("add-service-profile")]
        public async Task<IActionResult> AddServiceProfile(CreateServiceProfileDto dto)
        {
            var result = await _service.AddServiceProfileAsync(dto);

            if (result)
            {
                return Ok("Service profile added successfully");
            }

            return BadRequest();
        }

        [HttpGet("GetBusinessServiceDetails/{busRegId}")]
        public async Task<IActionResult> GetByBusRegId(int busRegId)
        {
            var result = await _service.GetByBusRegIdAsync(busRegId);

            if (result == null)
            {
                return NotFound(new
                {
                    message = "Business not found"
                });
            }

            return Ok(result);
        }

        [HttpGet("service-profile-details/{busRegId}")]
        public async Task<IActionResult> GetServiceProfileDetails(int busRegId)
        {
            var result = await _service.GetServiceProfileDetailsAsync(busRegId);

            if (result == null)
            {
                return NotFound(new
                {
                    message = "Data not found"
                });
            }

            return Ok(result);
        }

        [HttpGet("getbusinessservicetypes_by_busregid")]
        public async Task<IActionResult> GetBusinessServiceTypes(
    [FromQuery] int busRegId)
        {
            if (busRegId <= 0)
                return BadRequest("Invalid BusRegId.");

            var result = await _service.GetBusinessServiceTypesAsync(busRegId);

            return Ok(result);
        }

        // get all services
        [HttpGet("getallservicesbybusregid")]
        public async Task<IActionResult> GetServicesByBusRegId([FromQuery] int busRegId)
        {
            if (busRegId <= 0)
                return BadRequest("Invalid BusRegId.");

            var services = await _service.GetServicesByBusRegIdAsync(busRegId);

            return Ok(services);
        }

        //edit service types on dashboard prod
        [HttpPut("editservicetypes")]
        public async Task<IActionResult> UpdateService(
    [FromBody] UpdateServiceDto dto)
        {
            var updated = await _service.UpdateServiceAsync(dto);

            if (!updated)
                return NotFound("Service not found.");

            return Ok("Service updated successfully.");
        }


        // ---------- Service enquiry ----------


        [HttpGet("enquiry-form-data/{busRegId:int}/{serviceId:int}")]
        public async Task<IActionResult> GetEnquiryFormData(
           int busRegId, int serviceId)
        {
            var result = await _service.GetEnquiryFormDataAsync(
                busRegId, serviceId);

            if (result == null)
                return NotFound(new { message = "Service or service profile not found." });

            return Ok(result);
        }

        [HttpGet("enquiry-available-dates/{busRegId:int}/{serviceId:int}")]
        public async Task<IActionResult> GetEnquiryAvailableDates(
            int busRegId, int serviceId, int year, int month)
        {
            var result = await _service.GetEnquiryAvailableDatesAsync(
                busRegId, serviceId, year, month);

            if (result == null)
                return NotFound(new { message = "Service or service profile not found." });

            return Ok(result);
        }


        [HttpGet("enquiry-available-slots/{busRegId:int}/{serviceId:int}")]
        public async Task<IActionResult> GetEnquiryAvailableSlots(
            int busRegId, int serviceId, DateTime date)
        {
            var result = await _service.GetEnquiryAvailableSlotsAsync(
                busRegId, serviceId, date);

            if (result == null)
                return NotFound(new { message = "Service or service profile not found." });

            return Ok(result);
        }

        [HttpPost("add-service-enquiry")]
        public async Task<IActionResult> AddServiceEnquiry(
            [FromBody] CreateServiceEnquiryDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var result = await _service.AddServiceEnquiryAsync(dto);

            if (!result.Success)
            {
                return result.Error switch
                {
                    EnquiryError.NotFound => NotFound(result),
                    EnquiryError.Conflict => Conflict(result),
                    _ => BadRequest(result)
                };
            }

            return Ok(result);
        }

        [HttpGet("enquiries/{busRegId:int}")]
        public async Task<IActionResult> GetBusinessServiceEnquiries(
    int busRegId,
    [FromQuery] string? status,
    [FromQuery] int? serviceId,
    [FromQuery] string? serviceType)
        {
            var result = await _service.GetBusinessServiceEnquiriesAsync(
                busRegId, status, serviceId, serviceType);

            return Ok(result);
        }

        [HttpGet("shopper-enquiries/{shopperRegId:int}")]
        public async Task<IActionResult> GetShopperServiceEnquiries(int shopperRegId)
        {
            var result = await _service.GetShopperServiceEnquiriesAsync(shopperRegId);
            return Ok(result);
        }

        // PUT api/businessservices/respond-service-enquiry
        [HttpPut("respond-service-enquiry")]
        public async Task<IActionResult> RespondToServiceEnquiry([FromBody] RespondServiceEnquiryDto dto)
        {
            var result = await _service.RespondToServiceEnquiryAsync(dto);

            if (result.Success)
                return Ok(new { message = result.Message, enquiryId = result.EnquiryId });

            return result.Error switch
            {
                EnquiryError.NotFound => NotFound(new { message = result.Message }),
                EnquiryError.Conflict => Conflict(new { message = result.Message }),
                _ => BadRequest(new { message = result.Message })
            };
        }

        // PUT api/businessservices/complete-service-enquiry
        [HttpPut("complete-service-enquiry")]
        public async Task<IActionResult> CompleteServiceEnquiry([FromBody] CompleteServiceEnquiryDto dto)
        {
            var result = await _service.CompleteServiceEnquiryAsync(dto);

            if (result.Success)
                return Ok(new { message = result.Message, enquiryId = result.EnquiryId });

            return result.Error switch
            {
                EnquiryError.NotFound => NotFound(new { message = result.Message }),
                EnquiryError.Conflict => Conflict(new { message = result.Message }),
                _ => BadRequest(new { message = result.Message })
            };
        }

    }
}