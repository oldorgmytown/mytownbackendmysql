using mytown.Models;

namespace mytown.DataAccess.Interfaces
{
    public interface ILocalPlanRepository
    {
        Task<TransporterRegister?> GetTransporterAsync(int transporterRegId);
        Task<TransporterLocalPlan?> GetLatestLocalPlanAsync(int transporterRegId);
        Task<TransporterTravelPlan?> GetLatestTravelPlanAsync(int transporterRegId);

        Task<TransporterLocalPlan?> GetPlanAsync(int localPlanId);
        Task<List<TransporterLocalPlan>> GetByTransporterAsync(int transporterRegId);

        Task<bool> SlotOverlapsSavedPlanAsync(int transporterRegId, DateTime date, TimeSpan from, TimeSpan until, int? excludePlanId = null);

        Task AddPlanAsync(TransporterLocalPlan plan);

        Task<TransporterLocalPlan?> GetPlanForUpdateAsync(int localPlanId);
        void RemoveSlots(IEnumerable<TransporterLocalPlanSlot> slots);
        Task SaveChangesAsync();


    }
}
