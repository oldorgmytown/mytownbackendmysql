using mytown.Models;
using mytown.Models.DTO_s;

public interface ITransporterPayoutRepository
{
    Task<TransporterPayoutDetailsDto?> GetTransporterPayoutDetailsAsync(int storeOrderId);
    Task<TransporterPayout?> GetPayoutByStoreOrderIdAsync(int storeOrderId);

    Task<List<int>> GetVerifiedHubStagesAsync(int storeOrderId);
    Task AddPayoutAsync(TransporterPayout payout);
    Task SaveAsync();

     Task<List<OrderTransportLeg>> GetLegsByStoreOrderIdAsync(int storeOrderId);
     Task<TransporterPayout?> GetPayoutByLegIdAsync(int orderTransportLegId);
     Task<string?> GetBeneficiaryIdAsync(int transporterRegId);

    Task<List<SenderOrderLeg>> GetSenderLegsAsync(int senderOrderId);
    Task<List<int>> GetVerifiedSenderHubStagesAsync(int senderOrderId);
    Task<TransporterPayout?> GetPayoutBySenderLegIdAsync(int senderOrderLegId);
}