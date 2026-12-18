using Microsoft.EntityFrameworkCore;
//using MyTown.Data;     // change to the namespace of your DbContext
using mytown.DataAccess.Interfaces;
using mytown.DTOs;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Models.mytown.DataAccess;

namespace mytown.Repositories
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
        // excludePlanId: when editing, the plan's own slots don't count as a clash
        public Task<bool> SlotOverlapsSavedPlanAsync(int transporterRegId, DateTime date, TimeSpan from, TimeSpan until, int? excludePlanId = null) =>
            _context.TransporterLocalPlanSlots.AnyAsync(s =>
                s.LocalPlan!.TransporterRegId == transporterRegId &&
                s.LocalPlan.IsActive &&
                s.LocalPlan.PlanStatus != "Cancelled" &&
                (excludePlanId == null || s.LocalPlanId != excludePlanId) &&
                s.SlotDate == date.Date &&
                s.StartTime < until &&
                from < s.EndTime);

        // A travel plan (not cancelled/completed) whose StartDate..ArrivalDate covers this date
        public Task<TransporterTravelPlan?> GetTravelPlanOnDateAsync(int transporterRegId, DateTime date)
        {
            var dayStart = date.Date;
            var nextDay = dayStart.AddDays(1);

            return _context.TransporterTravelPlans
                .AsNoTracking()
                .Where(t => t.TransporterRegId == transporterRegId &&
                            t.IsActive &&
                            t.PlanStatus != "Cancelled" &&
                            t.PlanStatus != "Completed" &&
                            t.StartDate < nextDay &&
                            t.ArrivalDate >= dayStart)
                .OrderBy(t => t.StartDate)
                .FirstOrDefaultAsync();
        }

        // Plan + its pincodes + its slots are inserted in one SaveChanges (one transaction)
        public async Task AddPlanAsync(TransporterLocalPlan plan)
        {
            _context.TransporterLocalPlans.Add(plan);
            await _context.SaveChangesAsync();
        }

        // Tracked (no AsNoTracking) because it is changed and saved
        public Task<TransporterLocalPlan?> GetPlanForUpdateAsync(int localPlanId) =>
            _context.TransporterLocalPlans
                .Include(p => p.Slots)
                .FirstOrDefaultAsync(p => p.LocalPlanId == localPlanId);

        public void RemoveSlots(IEnumerable<TransporterLocalPlanSlot> slots) =>
            _context.TransporterLocalPlanSlots.RemoveRange(slots);

        public Task SaveChangesAsync() => _context.SaveChangesAsync();


        public Task<TransporterLocalPlanSlot?> GetSlotWithPlanAsync(int slotId) =>
    _context.TransporterLocalPlanSlots
        .AsNoTracking()
        .Include(s => s.LocalPlan!)
            .ThenInclude(p => p.Pincodes)
        .Include(s => s.LocalPlan!)
            .ThenInclude(p => p.TransporterRegister)
        .FirstOrDefaultAsync(s => s.SlotId == slotId);

        public Task<bool> HasActiveRequestForStoreOrderAsync(int storeOrderId, string[] activeStatuses) =>
     _context.TransporterLocalPlanRequests
         .AnyAsync(r => r.StoreOrderId == storeOrderId && activeStatuses.Contains(r.Status));

        // Locks the slot row, re-counts, then inserts, so two hubs can't both take the last place.
        // Returns false when the slot is already full.
        public async Task<bool> AddRequestIfSlotFreeAsync(TransporterLocalPlanRequest request, int maxPackagesPerSlot, string[] activeStatuses)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();

            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT slot_id FROM transporter_local_plan_slots WHERE slot_id = {request.SlotId} FOR UPDATE");

            var count = await _context.TransporterLocalPlanRequests
                .CountAsync(r => r.SlotId == request.SlotId && activeStatuses.Contains(r.Status));

            if (count >= maxPackagesPerSlot)
            {
                await tx.RollbackAsync();
                return false;
            }

            _context.TransporterLocalPlanRequests.Add(request);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return true;
        }

        // =========================================================
        // MATCHING: plan serves the pincode, can carry the weight,
        // slot not over yet, and the slot has fewer than maxPackagesPerSlot active requests
        // =========================================================
        public Task<List<LocalPlanMatchRow>> FindMatchesAsync(string deliveryPincode, decimal packageWeightKg,
            DateTime today, TimeSpan nowTime, int maxPackagesPerSlot, string[] activeStatuses, int take)
        {
            var query =
                from s in _context.TransporterLocalPlanSlots
                join p in _context.TransporterLocalPlans on s.LocalPlanId equals p.LocalPlanId
                join t in _context.TransporterRegisters on p.TransporterRegId equals t.TransporterRegId
                where p.IsActive
                      && p.PlanStatus == "Available"
                      && p.MaxWeightKg >= packageWeightKg
                      && p.Pincodes.Any(pc => pc.Pincode == deliveryPincode)
                      && (s.SlotDate > today || (s.SlotDate == today && s.EndTime > nowTime))
                let assigned = _context.TransporterLocalPlanRequests.Count(r =>
                      r.SlotId == s.SlotId &&
                      activeStatuses.Contains(r.Status))
                where assigned < maxPackagesPerSlot
                orderby s.SlotDate, s.StartTime
                select new LocalPlanMatchRow
                {
                    LocalPlanId = p.LocalPlanId,
                    SlotId = s.SlotId,
                    TransporterRegId = t.TransporterRegId,
                    TransporterName = t.TransporterName,
                    TransporterPhone = t.PhoneNumber,
                    VehicleType = p.VehicleType,
                    VehicleRegistration = p.VehicleRegistration,
                    VehicleName = p.VehicleName,
                    MaxWeightKg = p.MaxWeightKg,
                    PackageSize = p.PackageSize,
                    DeliveryRadiusKm = p.DeliveryRadiusKm,
                    SlotDate = s.SlotDate,
                    StartTime = s.StartTime,
                    EndTime = s.EndTime,
                    AssignedPackages = assigned
                };

            return query.AsNoTracking().Take(take).ToListAsync();
        }

        // Slots of this plan that already have active (Pending/Accepted) requests.
        // Used by edit, so a slot with packages can't be removed or changed.
        public Task<List<int>> GetSlotIdsWithRequestsAsync(int localPlanId, string[] activeStatuses) =>
            _context.TransporterLocalPlanRequests
                .Where(r => r.LocalPlanId == localPlanId && activeStatuses.Contains(r.Status))
                .Select(r => r.SlotId)
                .Distinct()
                .ToListAsync();



        public Task<List<OrderTransportLeg>> GetLegsForStoreOrderAsync(int storeOrderId) =>
    _context.OrderTransportLegs
        .AsNoTracking()
        .Where(l => l.StoreOrderId == storeOrderId)
        .OrderBy(l => l.LegNumber)
        .ToListAsync();

        public Task<string?> GetHubPinAsync(int hubId) =>
            _context.HubDetails
                .AsNoTracking()
                .Where(h => h.HubId == hubId)
                .Select(h => h.Pin)
                .FirstOrDefaultAsync();

        // the hub's own saved status for this stage (LegNumber in the verification table)
        public Task<string?> GetHubStatusForStageAsync(int storeOrderId, int stage) =>
            _context.HubStoreOrderVerifications
                .AsNoTracking()
                .Where(v => v.StoreOrderId == storeOrderId && v.LegNumber == stage)
                .Select(v => v.HubStatus)
                .FirstOrDefaultAsync();

        public async Task<decimal> GetStoreOrderWeightAsync(int storeOrderId)
        {
            return await (
                from od in _context.OrderDetails
                join sku in _context.Sku_ProductVariants on od.SkuId equals sku.SkuId
                where od.StoreOrderId == storeOrderId
                select (sku.Weight ?? 0) * od.Quantity
            ).SumAsync();
        }

        public Task<TransporterLocalPlanRequest?> GetActiveRequestForStoreOrderAsync(int storeOrderId, string[] activeStatuses) =>
            _context.TransporterLocalPlanRequests
                .AsNoTracking()
                .Include(r => r.Slot)
                .Include(r => r.TransporterRegister)
                .Where(r => r.StoreOrderId == storeOrderId && activeStatuses.Contains(r.Status))
                .OrderByDescending(r => r.RequestId)
                .FirstOrDefaultAsync();

        // One transaction: lock the slot, re-count, save the request AND the local leg, link them.
        // Returns false when the slot is already full.
        public async Task<bool> AddRequestAndLegIfSlotFreeAsync(
            TransporterLocalPlanRequest request, OrderTransportLeg leg, int maxPackagesPerSlot, string[] activeStatuses)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();

            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT slot_id FROM transporter_local_plan_slots WHERE slot_id = {request.SlotId} FOR UPDATE");

            var count = await _context.TransporterLocalPlanRequests
                .CountAsync(r => r.SlotId == request.SlotId && activeStatuses.Contains(r.Status));

            if (count >= maxPackagesPerSlot)
            {
                await tx.RollbackAsync();
                return false;
            }

            _context.TransporterLocalPlanRequests.Add(request);
            await _context.SaveChangesAsync();                 // gives request.RequestId

            leg.LocalRequestId = request.RequestId;
            _context.OrderTransportLegs.Add(leg);
            await _context.SaveChangesAsync();

            await tx.CommitAsync();
            return true;
        }


        public Task<TransporterContactDto?> GetTransporterContactAsync(int transporterRegId) =>
    _context.TransporterRegisters
        .AsNoTracking()
        .Where(t => t.TransporterRegId == transporterRegId)
        .Select(t => new TransporterContactDto
        {
            TransporterRegId = t.TransporterRegId,
            Name = t.TransporterName,
            Email = t.Email                      
        })
        .FirstOrDefaultAsync();

        // the same fields the hub's login returns, read by hub id
        public Task<HubLoginDto?> GetHubLoginInfoAsync(int hubId) =>
            _context.HubDetails
                .AsNoTracking()
                .Where(h => h.HubId == hubId)
                .Select(h => new HubLoginDto
                {
                    HubId = h.HubId,
                    HubAddressId = h.HubAddressId,
                    HubName = h.HubName,
                    HubEmail = h.HubEmail,
                    AddressLine = h.AddressLine,
                    Town = h.Town,
                    City = h.City,
                    State = h.State,
                    Country = h.Country,
                    Pin = h.Pin,
                    Phone = h.Phone
                })
                .FirstOrDefaultAsync();

        public async Task AddTransporterNotificationAsync(TransporterDBNotifications notification)
        {
            _context.TransporterDBNotifications.Add(notification);   // <-- your DbSet name
            await _context.SaveChangesAsync();
        }

        public Task<List<LocalDeliveryRow>> GetLocalDeliveriesAsync(int transporterRegId) =>
    (from l in _context.OrderTransportLegs
     join r in _context.TransporterLocalPlanRequests on l.LocalRequestId equals (int?)r.RequestId
     join s in _context.TransporterLocalPlanSlots on r.SlotId equals s.SlotId
     join sd in _context.ShippingDetails on l.ShippingDetailId equals sd.ShippingDetailId
     join h in _context.HubDetails on r.HubId equals (int?)h.HubId into hubGroup
     from h in hubGroup.DefaultIfEmpty()
     where l.LegType == "Local" && l.TransporterRegId == transporterRegId
     orderby s.SlotDate, s.StartTime
     select new LocalDeliveryRow
     {
         LocalRequestId = r.RequestId,
         StoreOrderId = l.StoreOrderId,
         LegStatus = l.LegStatus,
         HubStatus = l.HubStatus,
         SlotDate = s.SlotDate,
         StartTime = s.StartTime,
         EndTime = s.EndTime,
         PackageWeightKg = r.PackageWeightKg,
         DeliveryPincode = r.DeliveryPincode,
         DeliveryAddress = sd.DeliveryAddress,
         HubName = h != null ? h.HubName : null,
         HubAddressLine = h != null ? h.AddressLine : null,
         HubTown = h != null ? h.Town : null,
         HubCity = h != null ? h.City : null,
         HubPin = h != null ? h.Pin : null,
         LegCost = l.LegCost,
         IsPaid = l.IsPaid
     })
    .AsNoTracking()
    .ToListAsync();

        // tracked: it is changed and saved
        public Task<OrderTransportLeg?> GetLocalLegForUpdateAsync(int localRequestId, int transporterRegId) =>
            _context.OrderTransportLegs.FirstOrDefaultAsync(l =>
                l.LegType == "Local" &&
                l.LocalRequestId == localRequestId &&
                l.TransporterRegId == transporterRegId);

        public Task<ShippingDetails?> GetShippingForUpdateAsync(int shippingDetailId) =>
            _context.ShippingDetails.FirstOrDefaultAsync(s => s.ShippingDetailId == shippingDetailId);

        public Task<OrderShopperInfo?> GetOrderShopperInfoAsync(int orderId) =>
            _context.Orders
                .AsNoTracking()
                .Where(o => o.OrderId == orderId)
                .Select(o => new OrderShopperInfo { ShopperRegId = o.ShopperRegId, IsGuestOrder = o.IsGuestOrder })
                .FirstOrDefaultAsync();

        // added to the context only: they are saved together with the leg and shipping change (one SaveChanges)
        public void QueueNotifications(ShopperDBNotifications? shopper, TransporterDBNotifications transporter)
        {
            if (shopper != null) _context.ShopperDBNotifications.Add(shopper);
            _context.TransporterDBNotifications.Add(transporter);
        }
        // (SaveChangesAsync already exists in the repository)

        public async Task<Dictionary<int, int>> GetActiveRequestCountsBySlotAsync(int localPlanId, string[] activeStatuses) =>
    await _context.TransporterLocalPlanRequests
        .AsNoTracking()
        .Where(r => r.LocalPlanId == localPlanId && activeStatuses.Contains(r.Status))
        .GroupBy(r => r.SlotId)
        .Select(g => new { SlotId = g.Key, Count = g.Count() })
        .ToDictionaryAsync(x => x.SlotId, x => x.Count);

        // old Cancelled/Expired requests of dates that are being deleted (added to the context, saved by the service)
        public async Task RemoveInactiveRequestsForSlotsAsync(IEnumerable<int> slotIds, string[] activeStatuses)
        {
            var ids = slotIds.ToList();
            if (ids.Count == 0) return;

            var old = await _context.TransporterLocalPlanRequests
                .Where(r => ids.Contains(r.SlotId) && !activeStatuses.Contains(r.Status))
                .ToListAsync();

            if (old.Count > 0)
                _context.TransporterLocalPlanRequests.RemoveRange(old);
        }



    }
}