using mytown.DataAccess.Interfaces;
using mytown.Models;
using mytown.Models.mytown.DataAccess;
using Microsoft.EntityFrameworkCore;


namespace mytown.DataAccess.Repositories
{
    public class LocalPlanRepository : ILocalPlanRepository
    {
        private readonly AppDbContext _context;   // change to your DbContext class name

        public LocalPlanRepository(AppDbContext context)
        {
            _context = context;
        }

        public Task<TransporterRegister?> GetTransporterAsync(int transporterRegId) =>
                _context.TransporterRegisters
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.TransporterRegId == transporterRegId);

        public Task<TransporterLocalPlan?> GetLatestLocalPlanAsync(int transporterRegId) =>
            _context.TransporterLocalPlans
                .AsNoTracking()
                .Where(p => p.TransporterRegId == transporterRegId)
                .OrderByDescending(p => p.CreatedAt)
                .FirstOrDefaultAsync();

        public Task<TransporterTravelPlan?> GetLatestTravelPlanAsync(int transporterRegId) =>
            _context.TransporterTravelPlans
                .AsNoTracking()
                .Where(p => p.TransporterRegId == transporterRegId)
                .OrderByDescending(p => p.CreatedAt)
                .FirstOrDefaultAsync();

        public Task<TransporterLocalPlan?> GetPlanAsync(int localPlanId) =>
            _context.TransporterLocalPlans
                .AsNoTracking()
                .Include(p => p.Pincodes)
                .Include(p => p.Slots)
                .FirstOrDefaultAsync(p => p.LocalPlanId == localPlanId);

        public Task<List<TransporterLocalPlan>> GetByTransporterAsync(int transporterRegId) =>
            _context.TransporterLocalPlans
                .AsNoTracking()
                .Include(p => p.Pincodes)
                .Include(p => p.Slots)
                .Where(p => p.TransporterRegId == transporterRegId)
                .OrderByDescending(p => p.CreatedAt)
                .ToListAsync();

        // Same transporter, an active non-cancelled plan, same date, times overlap.
        // Two ranges overlap when each one starts before the other ends.
        public Task<bool> SlotOverlapsSavedPlanAsync(int transporterRegId, DateTime date, TimeSpan from, TimeSpan until, int? excludePlanId = null) =>
      _context.TransporterLocalPlanSlots.AnyAsync(s =>
          s.LocalPlan!.TransporterRegId == transporterRegId &&
          s.LocalPlan.IsActive &&
          s.LocalPlan.PlanStatus != "Cancelled" &&
          (excludePlanId == null || s.LocalPlanId != excludePlanId) &&   // ← new line
          s.SlotDate == date.Date &&
          s.StartTime < until &&
          from < s.EndTime);

        // Plan + its pincodes + its slots are inserted in one SaveChanges (one transaction)
        public async Task AddPlanAsync(TransporterLocalPlan plan)
        {
            _context.TransporterLocalPlans.Add(plan);
            await _context.SaveChangesAsync();
        }

        public Task<TransporterLocalPlan?> GetPlanForUpdateAsync(int localPlanId) =>
    _context.TransporterLocalPlans
        .Include(p => p.Slots)
        .FirstOrDefaultAsync(p => p.LocalPlanId == localPlanId);

        public void RemoveSlots(IEnumerable<TransporterLocalPlanSlot> slots) =>
            _context.TransporterLocalPlanSlots.RemoveRange(slots);

        public Task SaveChangesAsync() => _context.SaveChangesAsync();
    }
}


