using System.Threading.Tasks;

namespace mytown.Services.Interfaces
{
    public interface IStripePayoutService
    {
        Task SendOwnerSharesAsync(int orderId, string stripePaymentIntentId);
    }
}