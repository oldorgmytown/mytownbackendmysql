using System.ComponentModel.DataAnnotations;

namespace mytown.Models.DTO_s
{
    public class CompleteServiceEnquiryDto
    {
        [Required] public int EnquiryId { get; set; }

        // TODO: read from the logged-in business (JWT) instead of the body
        [Required] public int BusRegId { get; set; }
    }
}
