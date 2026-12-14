using mytown.Models;

namespace mytown.DataAccess.Interfaces
{
    public interface ILocalPlanRepository
    {
        Task<TransporterRegister?> GetTransporterAsync(int transporterRegId);
        Task<bool> HasOverlappingPlanAsync(int transporterRegId, DateTime planDate, TimeSpan from, TimeSpan until, int? excludePlanId = null);
        Task<TransporterLocalPlan?> GetLatestLocalPlanAsync(int transporterRegId);
        Task<TransporterTravelPlan?> GetLatestTravelPlanAsync(int transporterRegId);
        Task<TransporterLocalPlan> AddAsync(TransporterLocalPlan plan);
        Task<TransporterLocalPlan?> GetByIdAsync(int localPlanId);
        Task<List<TransporterLocalPlan>> GetByTransporterAsync(int transporterRegId);
    }
}
