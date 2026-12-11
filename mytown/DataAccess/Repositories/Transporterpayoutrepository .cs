using Microsoft.EntityFrameworkCore;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Models.mytown.DataAccess;

public class TransporterPayoutRepository : ITransporterPayoutRepository
{
    private readonly AppDbContext _context;

    public TransporterPayoutRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<TransporterPayoutDetailsDto?> GetTransporterPayoutDetailsAsync(int storeOrderId)
    {
        // ADJUST: confirm which table links a StoreOrderId to a TransporterId
        // in your schema - mirrored here from ShippingDetails/CourierBranch,
        // change to whatever your actual Transporter order relationship is.
        return await _context.ShippingDetails
           .Where(x => x.StoreOrderId == storeOrderId && x.TransporterRegId.HasValue)
           .Select(x => new TransporterPayoutDetailsDto
           {
               StoreOrderId = x.StoreOrderId,
               TransporterRegId = x.TransporterRegId!.Value,

               // Currently using shipping cost as transporter payout
               Amount = x.Cost,

               BeneficiaryId = _context.TransporterAccountDetails
                   .Where(a => a.TransporterRegId == x.TransporterRegId.Value)
                   .Select(a => a.CashfreeBeneficiaryId)
                   .FirstOrDefault()
           })
           .FirstOrDefaultAsync();
    }

    public async Task<List<int>> GetVerifiedHubStagesAsync(int storeOrderId)
    {
        return await _context.HubStoreOrderVerifications
            .Where(v => v.StoreOrderId == storeOrderId
                     && (v.HubStatus == "Package Reached Hub" || v.HubStatus == "Handed Over"))
            .Select(v => v.LegNumber)
            .ToListAsync();
    }

    public async Task<TransporterPayout?> GetPayoutByStoreOrderIdAsync(int storeOrderId)
    {
        return await _context.TransporterPayouts
            .FirstOrDefaultAsync(x => x.StoreOrderId == storeOrderId);
    }

    public async Task AddPayoutAsync(TransporterPayout payout)
    {
        await _context.TransporterPayouts.AddAsync(payout);
    }

    public async Task SaveAsync()
    {
        await _context.SaveChangesAsync();
    }

    public async Task<List<OrderTransportLeg>> GetLegsByStoreOrderIdAsync(int storeOrderId)
    {
        // tracked on purpose: the service sets IsPaid and PaidAt on these rows
        return await _context.OrderTransportLegs
            .Where(l => l.StoreOrderId == storeOrderId)
            .OrderBy(l => l.LegNumber)
            .ToListAsync();
    }

    public async Task<TransporterPayout?> GetPayoutByLegIdAsync(int orderTransportLegId)
    {
        return await _context.TransporterPayouts
            .FirstOrDefaultAsync(x => x.OrderTransportLegId == orderTransportLegId);
    }

    public async Task<string?> GetBeneficiaryIdAsync(int transporterRegId)
    {
        return await _context.TransporterAccountDetails
            .Where(a => a.TransporterRegId == transporterRegId)
            .Select(a => a.CashfreeBeneficiaryId)
            .FirstOrDefaultAsync();
    }

    public async Task<List<SenderOrderLeg>> GetSenderLegsAsync(int senderOrderId)
    {
        return await _context.SenderOrderLegs
            .Where(l => l.SenderOrderId == senderOrderId)
            .OrderBy(l => l.LegNumber)
            .ToListAsync();
    }
    public async Task<List<int>> GetVerifiedSenderHubStagesAsync(int senderOrderId)
    {
        return await _context.HubSenderOrderVerifications
       .Where(v => v.SenderOrderId == senderOrderId
                && (v.HubStatus == "Package Reached Hub" || v.HubStatus == "Handed Over"))
       .Select(v => v.LegNumber)
       .ToListAsync();
    }

    //sender-multi transporter payout

  

    public async Task<TransporterPayout?> GetPayoutBySenderLegIdAsync(int senderOrderLegId)
    {
        return await _context.TransporterPayouts
            .FirstOrDefaultAsync(x => x.SenderOrderLegId == senderOrderLegId);
    }

}