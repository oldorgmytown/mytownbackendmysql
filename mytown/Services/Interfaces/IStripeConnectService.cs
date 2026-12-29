using System.Threading.Tasks;

namespace mytown.Services.Interfaces
{
    public interface IStripeConnectService
    {
        Task<string> CreateOnboardingLinkAsync(int busRegId);
    }
}