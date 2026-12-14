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

        // Two time ranges overlap when each one starts before the other ends.
        public Task<bool> HasOverlappingPlanAsync(int transporterRegId, DateTime planDate, TimeSpan from, TimeSpan until, int? excludePlanId = null) =>
            _context.TransporterLocalPlans.AnyAsync(p =>
                p.TransporterRegId == transporterRegId &&
                p.IsActive &&
                p.PlanStatus != "Cancelled" &&
                p.PlanDate == planDate.Date &&
                p.AvailableFrom < until &&
                from < p.AvailableUntil &&
                (excludePlanId == null || p.LocalPlanId != excludePlanId));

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

        public async Task<TransporterLocalPlan> AddAsync(TransporterLocalPlan plan)
        {
            // Pincodes in plan.Pincodes are inserted in the same SaveChanges (one transaction)
            _context.TransporterLocalPlans.Add(plan);
            await _context.SaveChangesAsync();
            return plan;
        }

        public Task<TransporterLocalPlan?> GetByIdAsync(int localPlanId) =>
            _context.TransporterLocalPlans
                .AsNoTracking()
                .Include(p => p.Pincodes)
                .FirstOrDefaultAsync(p => p.LocalPlanId == localPlanId);

        public Task<List<TransporterLocalPlan>> GetByTransporterAsync(int transporterRegId) =>
            _context.TransporterLocalPlans
                .AsNoTracking()
                .Include(p => p.Pincodes)
                .Where(p => p.TransporterRegId == transporterRegId)
                .OrderByDescending(p => p.PlanDate)
                .ThenBy(p => p.AvailableFrom)
                .ToListAsync();
    }
}


