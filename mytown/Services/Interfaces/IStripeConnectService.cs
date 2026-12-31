using System.Threading.Tasks;

namespace mytown.Services.Interfaces
{
    public interface IStripeConnectService
    {
        Task<string> CreateOnboardingLinkAsync(int busRegId);
        Task<StripeConnectStatusDto> GetStatusAsync(int busRegId);
    }

    public class StripeConnectStatusDto
    {
        // NotStarted, Incomplete, MoreDetailsNeeded, UnderReview or Active
        public string Status { get; set; } = "NotStarted";
        public bool DetailsSubmitted { get; set; }
        public bool PayoutsEnabled { get; set; }
    }
}