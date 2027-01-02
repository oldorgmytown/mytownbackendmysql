using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MySqlConnector;
using mytown.DataAccess.Interfaces;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Models.mytown.DataAccess;
using mytown.Services.Interfaces;
using MyTown.Models;
using Razorpay.Api;
using System.Data;
using System.Diagnostics;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory;

namespace mytown.DataAccess.Repositories
{
    public class HubRepository : IHubRepository
    {

        private readonly AppDbContext _context;
        private readonly IEmailService _emailService;
        private readonly string _connectionString;
        private readonly IMemoryCache _cache;

        public HubRepository(AppDbContext context, IEmailService emailservice, IConfiguration config, IMemoryCache cache)
        {
            _context = context;
            _emailService = emailservice;
            _connectionString = config.GetConnectionString("mysqlConnection");
            _cache = cache;
        }

        public async Task<List<HubAddressDto>> GetAllHubLocationsAsync()
        {
            return await _context.HubDetails
                .AsNoTracking()
                .OrderBy(h => h.State).ThenBy(h => h.City).ThenBy(h => h.HubName)
                .Select(h => new HubAddressDto
                {
                    HubId = h.HubId,
                    HubAddressId = h.HubAddressId,
                    HubName = h.HubName,
                    AddressLine = h.AddressLine,
                    Town = h.Town,
                    City = h.City,
                    State = h.State,
                    Country = h.Country,
                    Pin = h.Pin,
                    Phone = h.Phone
                })
                .ToListAsync();
        }

        // Hub order list: same-pincode (local only) orders are kept out of the ORIGIN hub rows.
        // The only change is the 3 lines marked "✅ NEW" in section A.

        public async Task<List<HubStoreOrderListDto>> GetTransporterStoreOrdersAsync(int? hubId, int? month, int? year)
        {
            string? hubPin = null;
            if (hubId.HasValue)
            {
                hubPin = await _context.HubDetails
                    .Where(h => h.HubId == hubId.Value)
                    .Select(h => h.Pin)
                    .FirstOrDefaultAsync();

                if (string.IsNullOrWhiteSpace(hubPin))
                    return new List<HubStoreOrderListDto>();

                hubPin = hubPin.Trim();
            }

            // ── A. ORIGIN HUB rows (as today) ──
            var originRows = await (
                from sd in _context.ShippingDetails
                join so in _context.StoreOrders on sd.StoreOrderId equals so.StoreOrderId
                join o in _context.Orders on so.OrderId equals o.OrderId
                join b in _context.BusinessRegisters on so.StoreId equals b.BusRegId
                join t in _context.TransporterRegisters on sd.TransporterRegId equals t.TransporterRegId

                join tp in _context.TransporterTravelPlans
                    on sd.TransporterPlanId equals tp.PlanId into tpGroup
                from tp in tpGroup.DefaultIfEmpty()

                where sd.TransporterRegId != null
                   // ✅ NEW: a same-pincode order is delivered by a local transporter straight from the store, no hub
                   && !_context.OrderTransportLegs.Any(l =>
                          l.StoreOrderId == so.StoreOrderId && l.LegType == "Local" && l.LegNumber == 1)
                   && o.OrderStatus == "Paid"
                   && (hubPin == null || b.PostalCode == hubPin)
                   && (!year.HasValue || o.OrderDate.Year == year.Value)
                   && (!month.HasValue || o.OrderDate.Month == month.Value)
                orderby so.StoreOrderId descending
                select new
                {
                    so.StoreOrderId,
                    so.OrderId,
                    OrderDate = o.OrderDate,
                    so.Storeorder_Status,
                    t.TransporterRegId,
                    t.TransporterName,
                    PickupDate = tp != null ? tp.StartDate : (DateTime?)null,
                    EstimatedDeliveryDate = tp != null ? tp.ArrivalDate : (DateTime?)null,
                    StoreId = b.BusRegId,
                    b.BusinessName,
                    b.Town,
                    b.BusinessCity,

                    // ✅ changed: the origin hub's own verification row (LegNumber 0)
                    HubStatusDb = _context.HubStoreOrderVerifications
                        .Where(v => v.StoreOrderId == so.StoreOrderId && v.LegNumber == 0)
                        .Select(v => v.HubStatus)
                        .FirstOrDefault()
                }
            ).AsNoTracking().ToListAsync();

            // ── B. MIDDLE HUB rows (✅ NEW): a non-final leg that ends at this hub ──
            var middleRows = await (
      from l in _context.OrderTransportLegs                         // l  = the leg that delivered to this hub
      join nl in _context.OrderTransportLegs                        // nl = the next leg (picks up from this hub), may not exist yet
          on new { l.StoreOrderId, Next = l.LegNumber + 1 }
          equals new { nl.StoreOrderId, Next = nl.LegNumber } into nlGroup
      from nl in nlGroup.DefaultIfEmpty()

      join so in _context.StoreOrders on l.StoreOrderId equals so.StoreOrderId
      join o in _context.Orders on so.OrderId equals o.OrderId
      join b in _context.BusinessRegisters on so.StoreId equals b.BusRegId

      join t in _context.TransporterRegisters on nl.TransporterRegId equals t.TransporterRegId into tGroup
      from t in tGroup.DefaultIfEmpty()

      where !l.IsFinalLeg
         && l.LegStatus == "Delivered"           // shown at this hub only after the previous transporter delivered
         && o.OrderStatus == "Paid"
         && (hubPin == null || l.ToPin == hubPin)
         && (!year.HasValue || o.OrderDate.Year == year.Value)
         && (!month.HasValue || o.OrderDate.Month == month.Value)
      orderby so.StoreOrderId descending
      select new
      {
          so.StoreOrderId,
          so.OrderId,
          OrderDate = o.OrderDate,
          so.Storeorder_Status,

          NextLegExists = nl != null,
          TransporterRegId = t != null ? (int?)t.TransporterRegId : null,   // the ASSIGNED transporter
          TransporterName = t != null ? t.TransporterName : null,
          PickupDate = nl != null ? (DateTime?)nl.PlannedStart : null,
          EstimatedDeliveryDate = nl != null ? (DateTime?)nl.PlannedArrival : null,

          StoreId = b.BusRegId,
          b.BusinessName,
          b.Town,
          b.BusinessCity,
          LegNumber = l.LegNumber,                                           // hub stage (1 = hub after leg 1)
          LegStatus = nl != null ? nl.LegStatus : null,

          HubStatusDb = _context.HubStoreOrderVerifications
              .Where(v => v.StoreOrderId == so.StoreOrderId && v.LegNumber == l.LegNumber)
              .Select(v => v.HubStatus)
              .FirstOrDefault()
      }
  ).AsNoTracking().ToListAsync();

            var middleDtos = middleRows.Select(r => new HubStoreOrderListDto
            {
                StoreOrderId = r.StoreOrderId,
                OrderId = r.OrderId,
                OrderDate = r.OrderDate,
                OrderStatus = MapStatus(r.Storeorder_Status),
                TransporterRegId = r.TransporterRegId ?? 0,
                TransporterName = r.TransporterName ?? "",
                PickupDate = r.PickupDate,
                EstimatedDeliveryDate = r.EstimatedDeliveryDate,
                StoreId = r.StoreId,
                StoreName = r.BusinessName,
                StoreLocation = r.Town + ", " + r.BusinessCity,
                HubStatus = r.HubStatusDb ?? "New",
                LegNumber = r.LegNumber,
                LegStatus = r.LegStatus,

                // last hub: verified, but no local transporter matched yet
                LocalDeliveryStatus = (!r.NextLegExists && (r.HubStatusDb == "Package Reached Hub"))
                    ? "Waiting for local delivery"
                    : null
            });

            string MapStatus(string? s) =>
    s == "Pending" ? "New" :
    s == "Delivered" ? "Completed" :
    "In Progress";

            var originDtos = originRows.Select(r => new HubStoreOrderListDto
            {
                StoreOrderId = r.StoreOrderId,
                OrderId = r.OrderId,
                OrderDate = r.OrderDate,
                OrderStatus = MapStatus(r.Storeorder_Status),
                TransporterRegId = r.TransporterRegId,
                TransporterName = r.TransporterName,
                PickupDate = r.PickupDate,
                EstimatedDeliveryDate = r.EstimatedDeliveryDate,
                StoreId = r.StoreId,
                StoreName = r.BusinessName,
                StoreLocation = r.Town + ", " + r.BusinessCity,
                HubStatus = r.HubStatusDb ?? "New",
                LegNumber = 0,
                LegStatus = null
            });

            return originDtos.Concat(middleDtos)
                .OrderByDescending(x => x.StoreOrderId)
                .ThenBy(x => x.LegNumber)
                .ToList();

        }

        //public async Task<List<HubStoreOrderListDto>> GetTransporterStoreOrdersAsync(int? hubId, int? month, int? year)
        //{
        //    string? hubPin = null;
        //    if (hubId.HasValue)
        //    {
        //        hubPin = await _context.HubDetails
        //            .Where(h => h.HubId == hubId.Value)
        //            .Select(h => h.Pin)
        //            .FirstOrDefaultAsync();

        //        if (string.IsNullOrWhiteSpace(hubPin))
        //            return new List<HubStoreOrderListDto>();

        //        hubPin = hubPin.Trim();
        //    }

        //    var rows = await (
        //        from sd in _context.ShippingDetails
        //        join so in _context.StoreOrders on sd.StoreOrderId equals so.StoreOrderId
        //        join o in _context.Orders on so.OrderId equals o.OrderId
        //        join b in _context.BusinessRegisters on so.StoreId equals b.BusRegId
        //        join t in _context.TransporterRegisters on sd.TransporterRegId equals t.TransporterRegId

        //        join tp in _context.TransporterTravelPlans
        //            on sd.TransporterPlanId equals tp.PlanId into tpGroup
        //        from tp in tpGroup.DefaultIfEmpty()

        //        where sd.TransporterRegId != null
        //        && o.OrderStatus == "Paid"
        //              && (hubPin == null || b.PostalCode == hubPin)
        //              && (!year.HasValue || o.OrderDate.Year == year.Value)
        //              && (!month.HasValue || o.OrderDate.Month == month.Value)
        //        orderby so.StoreOrderId descending
        //        select new
        //        {
        //            so.StoreOrderId,
        //            so.OrderId,
        //            OrderDate = o.OrderDate,
        //            so.Storeorder_Status,
        //            t.TransporterRegId,
        //            t.TransporterName,
        //            PickupDate = tp != null ? tp.StartDate : (DateTime?)null,
        //            EstimatedDeliveryDate = tp != null ? tp.ArrivalDate : (DateTime?)null,
        //            StoreId = b.BusRegId,
        //            b.BusinessName,
        //            b.Town,
        //            b.BusinessCity,

        //            HubStatusDb = _context.HubStoreOrderVerifications
        //                .Where(v => v.StoreOrderId == so.StoreOrderId)
        //                .Select(v => v.HubStatus)
        //                .FirstOrDefault()
        //        }
        //    ).AsNoTracking().ToListAsync();

        //    return rows.Select(r => new HubStoreOrderListDto
        //    {
        //        StoreOrderId = r.StoreOrderId,
        //        OrderId = r.OrderId,
        //        OrderDate = r.OrderDate,
        //        OrderStatus =
        //            r.Storeorder_Status == "Pending" ? "New" :
        //            r.Storeorder_Status == "Delivered" ? "Completed" :
        //            "In Progress",

        //        TransporterRegId = r.TransporterRegId,
        //        TransporterName = r.TransporterName,
        //        PickupDate = r.PickupDate,
        //        EstimatedDeliveryDate = r.EstimatedDeliveryDate,

        //        StoreId = r.StoreId,
        //        StoreName = r.BusinessName,
        //        StoreLocation = r.Town + ", " + r.BusinessCity,

        //        HubStatus = r.HubStatusDb ?? "New"
        //    }).ToList();
        //}

        //public async Task<List<HubSenderOrderListDto>> GetTransporterSenderOrdersAsync(int? hubId, int? month, int? year)
        //{
        //    string? hubPin = null;
        //    if (hubId.HasValue)
        //    {
        //        hubPin = await _context.HubDetails
        //            .Where(h => h.HubId == hubId.Value)
        //            .Select(h => h.Pin)
        //            .FirstOrDefaultAsync();

        //        if (string.IsNullOrWhiteSpace(hubPin))
        //            return new List<HubSenderOrderListDto>();

        //        hubPin = hubPin.Trim();
        //    }

        //    var rows = await (
        //        from so in _context.SenderOrders
        //        join s in _context.SenderRegisters on so.SenderRegId equals s.SenderRegId
        //        join t in _context.TransporterRegisters on so.TransporterRegId equals t.TransporterRegId

        //        join tp in _context.TransporterTravelPlans
        //            on so.TransporterPlanId equals tp.PlanId into tpGroup
        //        from tp in tpGroup.DefaultIfEmpty()

        //        where so.TransporterRegId != null
        //              && so.OrderStatus == "Booked"
        //              && (hubPin == null || so.PickupPincode == hubPin)
        //              && (!year.HasValue || so.CreatedAt.Year == year.Value)
        //              && (!month.HasValue || so.CreatedAt.Month == month.Value)
        //        orderby so.SenderOrderId descending
        //        select new
        //        {
        //            so.SenderOrderId,
        //            OrderDate = so.CreatedAt,
        //            so.DeliveryStatus,
        //            t.TransporterRegId,
        //            t.TransporterName,
        //            PickupDate = tp != null ? tp.StartDate : so.PickupDate,
        //            EstimatedDeliveryDate = tp != null ? tp.ArrivalDate : (DateTime?)null,
        //            so.SenderRegId,
        //            s.SenderName,
        //            so.PickupTown,
        //            so.PickupCity,

        //            HubStatusDb = _context.HubSenderOrderVerifications
        //                .Where(v => v.SenderOrderId == so.SenderOrderId)
        //                .Select(v => v.HubStatus)
        //                .FirstOrDefault()
        //        }
        //    ).AsNoTracking().ToListAsync();

        //    return rows.Select(r => new HubSenderOrderListDto
        //    {
        //        SenderOrderId = r.SenderOrderId,
        //        OrderDate = r.OrderDate,
        //        OrderStatus =
        //            r.DeliveryStatus == "Pending" ? "New" :
        //            r.DeliveryStatus == "Delivered" ? "Completed" :
        //            "In Progress",

        //        TransporterRegId = r.TransporterRegId,
        //        TransporterName = r.TransporterName,
        //        PickupDate = r.PickupDate,
        //        EstimatedDeliveryDate = r.EstimatedDeliveryDate,

        //        SenderRegId = r.SenderRegId,
        //        SenderName = r.SenderName,
        //        SenderLocation = r.PickupTown + ", " + r.PickupCity,

        //        HubStatus = r.HubStatusDb ?? "New"
        //    }).ToList();
        //}

        //---------------Latest code to show multiple hops based on hub----------------//

        public async Task<List<HubSenderOrderListDto>> GetTransporterSenderOrdersAsync(int? hubId, int? month, int? year)
        {
            string? hubPin = null;
            if (hubId.HasValue)
            {
                hubPin = await _context.HubDetails
                    .Where(h => h.HubId == hubId.Value)
                    .Select(h => h.Pin)
                    .FirstOrDefaultAsync();

                if (string.IsNullOrWhiteSpace(hubPin))
                    return new List<HubSenderOrderListDto>();

                hubPin = hubPin.Trim();
            }

            // ── A. ORIGIN HUB rows (as today) ──
            var originRows = await (
                from so in _context.SenderOrders
                join s in _context.SenderRegisters on so.SenderRegId equals s.SenderRegId
                join t in _context.TransporterRegisters on so.TransporterRegId equals t.TransporterRegId

                join tp in _context.TransporterTravelPlans
                    on so.TransporterPlanId equals tp.PlanId into tpGroup
                from tp in tpGroup.DefaultIfEmpty()

                where so.TransporterRegId != null
                      && so.OrderStatus == "Booked"
                      && (hubPin == null || so.PickupPincode == hubPin)
                      && (!year.HasValue || so.CreatedAt.Year == year.Value)
                      && (!month.HasValue || so.CreatedAt.Month == month.Value)
                orderby so.SenderOrderId descending
                select new
                {
                    so.SenderOrderId,
                    OrderDate = so.CreatedAt,
                    so.DeliveryStatus,
                    t.TransporterRegId,
                    t.TransporterName,
                    PickupDate = tp != null ? tp.StartDate : so.PickupDate,
                    EstimatedDeliveryDate = tp != null ? tp.ArrivalDate : (DateTime?)null,
                    so.SenderRegId,
                    s.SenderName,
                    so.PickupTown,
                    so.PickupCity,

                    // ✅ changed: the origin hub's own verification row (LegNumber 0)
                    HubStatusDb = _context.HubSenderOrderVerifications
                        .Where(v => v.SenderOrderId == so.SenderOrderId && v.LegNumber == 0)
                        .Select(v => v.HubStatus)
                        .FirstOrDefault()
                }
            ).AsNoTracking().ToListAsync();

            // ── B. LATER HUB rows (✅ NEW): a Delivered, non-final leg that ends at this hub ──
            // ── B. LATER HUB rows: previous leg Delivered at this hub; show the NEXT leg's (assigned) transporter ──
            var laterRows = await (
                from l in _context.SenderOrderLegs                       // l  = leg that delivered to this hub
                join nl in _context.SenderOrderLegs                      // nl = next leg, picks up from this hub
                    on new { l.SenderOrderId, Next = l.LegNumber + 1 }
                    equals new { nl.SenderOrderId, Next = nl.LegNumber }
                join so in _context.SenderOrders on l.SenderOrderId equals so.SenderOrderId
                join s in _context.SenderRegisters on so.SenderRegId equals s.SenderRegId
                join t in _context.TransporterRegisters on nl.TransporterRegId equals t.TransporterRegId

                where !l.IsFinalLeg
                      && l.LegStatus == "Delivered"                      // shown here only after the previous transporter delivered
                      && so.OrderStatus == "Booked"
                      && (hubPin == null || l.ToPin == hubPin)
                      && (!year.HasValue || so.CreatedAt.Year == year.Value)
                      && (!month.HasValue || so.CreatedAt.Month == month.Value)
                orderby so.SenderOrderId descending
                select new
                {
                    so.SenderOrderId,
                    OrderDate = so.CreatedAt,
                    so.DeliveryStatus,
                    t.TransporterRegId,                                  // the ASSIGNED (next) transporter
                    t.TransporterName,
                    PickupDate = (DateTime?)nl.PlannedStart,
                    EstimatedDeliveryDate = (DateTime?)nl.PlannedArrival,
                    so.SenderRegId,
                    s.SenderName,
                    so.PickupTown,
                    so.PickupCity,
                    LegNumber = l.LegNumber,                             // hub stage (1 = hub after leg 1)
                    LegStatus = nl.LegStatus,                            // status of the next leg

                    HubStatusDb = _context.HubSenderOrderVerifications
                        .Where(v => v.SenderOrderId == so.SenderOrderId && v.LegNumber == l.LegNumber)
                        .Select(v => v.HubStatus)
                        .FirstOrDefault()
                }
            ).AsNoTracking().ToListAsync();

            string MapStatus(string? s) =>
                s == "Pending" ? "New" :
                s == "Delivered" ? "Completed" :
                "In Progress";

            var originDtos = originRows.Select(r => new HubSenderOrderListDto
            {
                SenderOrderId = r.SenderOrderId,
                OrderDate = r.OrderDate,
                OrderStatus = MapStatus(r.DeliveryStatus),

                TransporterRegId = r.TransporterRegId,
                TransporterName = r.TransporterName,
                PickupDate = r.PickupDate,
                EstimatedDeliveryDate = r.EstimatedDeliveryDate,

                SenderRegId = r.SenderRegId,
                SenderName = r.SenderName,
                SenderLocation = r.PickupTown + ", " + r.PickupCity,

                HubStatus = r.HubStatusDb ?? "New",
                LegNumber = 0,
                LegStatus = null
            });

            var laterDtos = laterRows.Select(r => new HubSenderOrderListDto
            {
                SenderOrderId = r.SenderOrderId,
                OrderDate = r.OrderDate,
                OrderStatus = MapStatus(r.DeliveryStatus),

                TransporterRegId = r.TransporterRegId,
                TransporterName = r.TransporterName,
                PickupDate = r.PickupDate,
                EstimatedDeliveryDate = r.EstimatedDeliveryDate,

                SenderRegId = r.SenderRegId,
                SenderName = r.SenderName,
                SenderLocation = r.PickupTown + ", " + r.PickupCity,

                HubStatus = r.HubStatusDb ?? "New",
                LegNumber = r.LegNumber,
                LegStatus = r.LegStatus
            });

            return originDtos.Concat(laterDtos)
                .OrderByDescending(x => x.SenderOrderId)
                .ThenBy(x => x.LegNumber)
                .ToList();
        }

        public Task<bool> StoreOrderExistsAsync(int storeOrderId)
    => _context.StoreOrders.AnyAsync(s => s.StoreOrderId == storeOrderId);

        public async Task<HubStoreVerificationDto?> GetVerificationAsync(int storeOrderId)
        {
            var v = await _context.HubStoreOrderVerifications
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.StoreOrderId == storeOrderId);

            return v == null ? null : ToDto(v);
        }
        private static string GetHubStatus(HubStoreOrderVerification v)
        {
            if (v.PackageHandedOver)
                return "Handed Over";

            if (v.PackageVerified && v.SecurityCheck)
                return "Package Reached Hub";

            return "New";
        }

        //------------save store ordre veriifcation with status in hub_status column----------------

        private static HubStoreVerificationDto ToDto(HubStoreOrderVerification v) => new()
        {
            VerificationId = v.VerificationId,
            StoreOrderId = v.StoreOrderId,
            HubId = v.HubId,
            PackageVerified = v.PackageVerified,
            SecurityCheck = v.SecurityCheck,
            TravelPlanVerified = v.TravelPlanVerified,
            TransporterVerified = v.TransporterVerified,
            PackageHandedOver = v.PackageHandedOver,
            Remarks = v.Remarks,
            UpdatedAt = v.UpdatedAt,
            HubStatus = v.HubStatus,
            LegNumber = v.LegNumber
        };

        public async Task<HubStoreVerificationDto> SaveVerificationAsync(
    int storeOrderId, SaveHubVerificationDto dto)
        {
            var legs = await _context.OrderTransportLegs
                .Where(l => l.StoreOrderId == storeOrderId)
                .OrderBy(l => l.LegNumber)
                .ToListAsync();

            // stage = number of the last non-final leg that is Delivered (0 = none yet = origin hub)
            var deliveredMiddleLeg = legs.LastOrDefault(l => !l.IsFinalLeg && l.LegStatus == "Delivered");
            int stage = deliveredMiddleLeg?.LegNumber ?? 0;

            // ✅ NEW: last long-distance hub = no other travel leg after this stage (the local leg is not counted)
            bool isLastHub = stage > 0 && !legs.Any(l => l.LegType != "Local" && l.LegNumber > stage);
            var localLeg = legs.FirstOrDefault(l => l.LegType == "Local");

            // ✅ NEW: the last hub can hand over only after a local transporter is assigned
            if (isLastHub && dto.PackageHandedOver && localLeg == null)
                throw new InvalidOperationException(
                    "No local transporter is assigned yet. Use 'Check local delivery' first, then hand over.");

            // with several transporters only the hub where the package really is may verify it
            if (legs.Count > 1 || (legs.Count == 1 && !legs[0].IsFinalLeg))
            {
                string expectedPin = stage == 0 ? legs.First().FromPin : deliveredMiddleLeg!.ToPin;

                var thisHubPin = await _context.HubDetails
                    .Where(h => h.HubId == dto.HubId)
                    .Select(h => h.Pin)
                    .FirstOrDefaultAsync();

                if (string.IsNullOrWhiteSpace(thisHubPin) || thisHubPin.Trim() != expectedPin.Trim())
                    throw new InvalidOperationException("This package is not at your hub yet.");
            }

            // this hub's own verification row
            var v = await _context.HubStoreOrderVerifications
                .FirstOrDefaultAsync(x => x.StoreOrderId == storeOrderId && x.LegNumber == stage);

            if (v == null)
            {
                v = new HubStoreOrderVerification
                {
                    StoreOrderId = storeOrderId,
                    HubId = dto.HubId,
                    LegNumber = stage,
                    CreatedAt = DateTime.UtcNow
                };
                _context.HubStoreOrderVerifications.Add(v);
            }

            v.PackageVerified = dto.PackageVerified;
            v.SecurityCheck = dto.SecurityCheck;
            v.TravelPlanVerified = dto.TravelPlanVerified;
            v.TransporterVerified = dto.TransporterVerified;
            v.PackageHandedOver = dto.PackageHandedOver;
            v.Remarks = dto.Remarks;

            v.HubStatus = GetHubStatus(v);       // stored in hub_status
            v.UpdatedAt = DateTime.UtcNow;

            // hub status on the leg that picks up from THIS hub (leg number = stage + 1; at the last hub this is the local leg)
            var pickupLeg = legs.FirstOrDefault(l => l.LegNumber == stage + 1);

            if (pickupLeg != null)
            {
                pickupLeg.HubStatus = v.HubStatus switch
                {
                    "Package Reached Hub" => "Reached hub",
                    "Handed Over" => "Handed over",
                    _ => pickupLeg.HubStatus
                };
            }

            // origin hub: shipping_details is updated exactly as before (middle hubs do not touch it)
            if (stage == 0)
            {
                var shipping = await _context.ShippingDetails
                    .FirstOrDefaultAsync(s => s.StoreOrderId == storeOrderId);

                if (shipping != null && v.HubStatus != "New")
                {
                    shipping.ShippingStatus = v.HubStatus;   // "Package Reached Hub" / "Handed Over"
                }
            }

            // ✅ NEW: on handover at the last hub, the local request moves from Pending to Assigned
            if (isLastHub && v.HubStatus == "Handed Over" && localLeg?.LocalRequestId != null)
            {
                var req = await _context.TransporterLocalPlanRequests
                    .FirstOrDefaultAsync(r => r.RequestId == localLeg.LocalRequestId);

                if (req != null && req.Status == "Pending")
                {
                    req.Status = "Assigned";
                    req.UpdatedAt = DateTime.UtcNow;
                }
            }

            await _context.SaveChangesAsync();
            return ToDto(v);
        }

        //    public async Task<HubStoreVerificationDto> SaveVerificationAsync(
        //int storeOrderId, SaveHubVerificationDto dto)
        //    {
        //        var legs = await _context.OrderTransportLegs
        //            .Where(l => l.StoreOrderId == storeOrderId)
        //            .OrderBy(l => l.LegNumber)
        //            .ToListAsync();

        //        // stage = number of the last non-final leg that is Delivered (0 = none yet = origin hub)
        //        var deliveredMiddleLeg = legs.LastOrDefault(l => !l.IsFinalLeg && l.LegStatus == "Delivered");
        //        int stage = deliveredMiddleLeg?.LegNumber ?? 0;

        //        // with several transporters only the hub where the package really is may verify it
        //        //  if (legs.Count > 1)
        //        if (legs.Count > 1 || (legs.Count == 1 && !legs[0].IsFinalLeg))
        //        {
        //            string expectedPin = stage == 0 ? legs.First().FromPin : deliveredMiddleLeg!.ToPin;

        //            var thisHubPin = await _context.HubDetails
        //                .Where(h => h.HubId == dto.HubId)
        //                .Select(h => h.Pin)
        //                .FirstOrDefaultAsync();

        //            if (string.IsNullOrWhiteSpace(thisHubPin) || thisHubPin.Trim() != expectedPin.Trim())
        //                throw new InvalidOperationException("This package is not at your hub yet.");
        //        }

        //        // this hub's own verification row
        //        var v = await _context.HubStoreOrderVerifications
        //            .FirstOrDefaultAsync(x => x.StoreOrderId == storeOrderId && x.LegNumber == stage);

        //        if (v == null)
        //        {
        //            v = new HubStoreOrderVerification
        //            {
        //                StoreOrderId = storeOrderId,
        //                HubId = dto.HubId,
        //                LegNumber = stage,
        //                CreatedAt = DateTime.UtcNow
        //            };
        //            _context.HubStoreOrderVerifications.Add(v);
        //        }

        //        v.PackageVerified = dto.PackageVerified;
        //        v.SecurityCheck = dto.SecurityCheck;
        //        v.TravelPlanVerified = dto.TravelPlanVerified;
        //        v.TransporterVerified = dto.TransporterVerified;
        //        v.PackageHandedOver = dto.PackageHandedOver;
        //        v.Remarks = dto.Remarks;

        //        v.HubStatus = GetHubStatus(v);       // stored in hub_status
        //        v.UpdatedAt = DateTime.UtcNow;

        //        // ✅ hub status on the leg that picks up from THIS hub (leg number = stage + 1)
        //        var pickupLeg = legs.FirstOrDefault(l => l.LegNumber == stage + 1);

        //        if (pickupLeg != null)
        //        {
        //            pickupLeg.HubStatus = v.HubStatus switch
        //            {
        //                "Package Reached Hub" => "Reached hub",
        //                "Handed Over" => "Handed over",
        //                _ => pickupLeg.HubStatus
        //            };
        //        }

        //        // origin hub: shipping_details is updated exactly as before (middle hubs do not touch it)
        //        if (stage == 0)
        //        {
        //            var shipping = await _context.ShippingDetails
        //                .FirstOrDefaultAsync(s => s.StoreOrderId == storeOrderId);

        //            if (shipping != null && v.HubStatus != "New")
        //            {
        //                shipping.ShippingStatus = v.HubStatus;   // "Package Reached Hub" / "Handed Over"
        //            }
        //        }

        //        await _context.SaveChangesAsync();
        //        return ToDto(v);
        //    }

        //public async Task<HubStoreVerificationDto> SaveVerificationAsync(
        //    int storeOrderId, SaveHubVerificationDto dto)
        //{
        //    var v = await _context.HubStoreOrderVerifications
        //        .FirstOrDefaultAsync(x => x.StoreOrderId == storeOrderId);

        //    if (v == null)
        //    {
        //        v = new HubStoreOrderVerification
        //        {
        //            StoreOrderId = storeOrderId,
        //            HubId = dto.HubId,
        //            CreatedAt = DateTime.UtcNow
        //        };
        //        _context.HubStoreOrderVerifications.Add(v);
        //    }

        //    v.PackageVerified = dto.PackageVerified;
        //    v.SecurityCheck = dto.SecurityCheck;
        //    v.TravelPlanVerified = dto.TravelPlanVerified;
        //    v.TransporterVerified = dto.TransporterVerified;
        //    v.PackageHandedOver = dto.PackageHandedOver;
        //    v.Remarks = dto.Remarks;

        //    v.HubStatus = GetHubStatus(v);       // stored in hub_status
        //    v.UpdatedAt = DateTime.UtcNow;

        //    var shipping = await _context.ShippingDetails
        //.FirstOrDefaultAsync(s => s.StoreOrderId == storeOrderId);

        //    if (shipping != null && v.HubStatus != "New")
        //    {
        //        shipping.ShippingStatus = v.HubStatus;   // "Package Reached Hub" / "Handed Over"
        //    }



        //    await _context.SaveChangesAsync();
        //    return ToDto(v);
        //}

        // ---------------- SENDER ORDER VERIFICATION ----------------
        public Task<bool> SenderOrderExistsAsync(int senderOrderId)
            => _context.SenderOrders.AnyAsync(s => s.SenderOrderId == senderOrderId);

        public async Task<SenderVerificationDto?> GetSenderVerificationAsync(int senderOrderId)
        {
            var v = await _context.HubSenderOrderVerifications
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.SenderOrderId == senderOrderId);

            if (v == null)
                return null;

            return ToSenderDto(v);
        }

        //------------SAVE sender order verification checks---------------

        private static string GetSenderHubStatus(HubSenderOrderVerification v)
        {
            if (v.PackageHandedOver)
                return "Handed Over";

            if (v.PackageVerified && v.SecurityCheck)
                return "Package Reached Hub";

            return "New";
        }

        //public async Task<SenderVerificationDto> SaveSenderVerificationAsync(
        //    int senderOrderId, SaveHubVerificationDto dto)
        //{
        //    var v = await _context.HubSenderOrderVerifications
        //        .FirstOrDefaultAsync(x => x.SenderOrderId == senderOrderId);

        //    if (v == null)
        //    {
        //        v = new HubSenderOrderVerification
        //        {
        //            SenderOrderId = senderOrderId,
        //            HubId = dto.HubId,
        //            CreatedAt = DateTime.UtcNow
        //        };
        //        _context.HubSenderOrderVerifications.Add(v);
        //    }

        //    v.PackageVerified = dto.PackageVerified;
        //    v.SecurityCheck = dto.SecurityCheck;
        //    v.TravelPlanVerified = dto.TravelPlanVerified;
        //    v.TransporterVerified = dto.TransporterVerified;
        //    v.PackageHandedOver = dto.PackageHandedOver;
        //    v.Remarks = dto.Remarks;

        //    v.HubStatus = GetSenderHubStatus(v);   // stored in hub_status
        //    v.UpdatedAt = DateTime.UtcNow;

        //    // Keep sender_orders.delivery_status in step with the hub status
        //    var senderOrder = await _context.SenderOrders
        //        .FirstOrDefaultAsync(s => s.SenderOrderId == senderOrderId);

        //    if (senderOrder != null && v.HubStatus != "New")
        //    {
        //        senderOrder.DeliveryStatus = v.HubStatus;
        //    }

        //    await _context.SaveChangesAsync();
        //    return ToSenderDto(v);
        //}

        //private static SenderVerificationDto ToSenderDto(HubSenderOrderVerification v) => new()
        //{
        //    VerificationId = v.VerificationId,
        //    SenderOrderId = v.SenderOrderId,
        //    HubId = v.HubId,
        //    PackageVerified = v.PackageVerified,
        //    SecurityCheck = v.SecurityCheck,
        //    TravelPlanVerified = v.TravelPlanVerified,
        //    TransporterVerified = v.TransporterVerified,
        //    PackageHandedOver = v.PackageHandedOver,
        //    Remarks = v.Remarks,
        //    UpdatedAt = v.UpdatedAt,
        //    HubStatus = v.HubStatus
        //};

        public async Task<SenderVerificationDto> SaveSenderVerificationAsync(
    int senderOrderId, SaveHubVerificationDto dto)
        {
            // ✅ NEW: which hub is this? stage = number of the last non-final leg that is Delivered (0 = origin hub)
            var legs = await _context.SenderOrderLegs
                .Where(l => l.SenderOrderId == senderOrderId)
                .OrderBy(l => l.LegNumber)
                .ToListAsync();

            var deliveredMiddleLeg = legs.LastOrDefault(l => !l.IsFinalLeg && l.LegStatus == "Delivered");
            int stage = deliveredMiddleLeg?.LegNumber ?? 0;

            // with several transporters only the hub where the package really is may verify it
            if (legs.Count > 1)
            {
                string expectedPin = stage == 0 ? legs.First().FromPin : deliveredMiddleLeg!.ToPin;

                var thisHubPin = await _context.HubDetails
                    .Where(h => h.HubId == dto.HubId)
                    .Select(h => h.Pin)
                    .FirstOrDefaultAsync();

                if (string.IsNullOrWhiteSpace(thisHubPin) || thisHubPin.Trim() != expectedPin.Trim())
                    throw new InvalidOperationException("This package is not at your hub yet.");
            }

            // ✅ changed: this hub's own verification row (sender order + stage)
            var v = await _context.HubSenderOrderVerifications
                .FirstOrDefaultAsync(x => x.SenderOrderId == senderOrderId && x.LegNumber == stage);

            if (v == null)
            {
                v = new HubSenderOrderVerification
                {
                    SenderOrderId = senderOrderId,
                    HubId = dto.HubId,
                    LegNumber = stage,
                    CreatedAt = DateTime.UtcNow
                };
                _context.HubSenderOrderVerifications.Add(v);
            }

            v.PackageVerified = dto.PackageVerified;
            v.SecurityCheck = dto.SecurityCheck;
            v.TravelPlanVerified = dto.TravelPlanVerified;
            v.TransporterVerified = dto.TransporterVerified;
            v.PackageHandedOver = dto.PackageHandedOver;
            v.Remarks = dto.Remarks;

            v.HubStatus = GetSenderHubStatus(v);   // stored in hub_status
            v.UpdatedAt = DateTime.UtcNow;

            // ✅ NEW: the hub status goes on the leg that picks up from THIS hub (leg number = stage + 1)
            var pickupLeg = legs.FirstOrDefault(l => l.LegNumber == stage + 1);

            if (pickupLeg != null)
            {
                pickupLeg.HubStatus = v.HubStatus switch
                {
                    "Package Reached Hub" => "Reached hub",
                    "Handed Over" => "Handed over",
                    _ => pickupLeg.HubStatus
                };
            }

            // Keep sender_orders.delivery_status in step with the hub status
            // ✅ changed: the ORIGIN hub only. Later hubs do not touch the order's main status.
            if (stage == 0)
            {
                var senderOrder = await _context.SenderOrders
                    .FirstOrDefaultAsync(s => s.SenderOrderId == senderOrderId);

                if (senderOrder != null && v.HubStatus != "New")
                {
                    senderOrder.DeliveryStatus = v.HubStatus;
                }
            }

            await _context.SaveChangesAsync();
            return ToSenderDto(v);
        }


        private static SenderVerificationDto ToSenderDto(HubSenderOrderVerification v) => new()
        {
            VerificationId = v.VerificationId,
            SenderOrderId = v.SenderOrderId,
            HubId = v.HubId,
            LegNumber = v.LegNumber,                 // new
            PackageVerified = v.PackageVerified,
            SecurityCheck = v.SecurityCheck,
            TravelPlanVerified = v.TravelPlanVerified,
            TransporterVerified = v.TransporterVerified,
            PackageHandedOver = v.PackageHandedOver,
            Remarks = v.Remarks,
            UpdatedAt = v.UpdatedAt,
            HubStatus = v.HubStatus
        };
        public async Task<HubStoreOrderDetailsDto?> GetStoreOrderDetailsAsync(int storeOrderId)
        {
            // ✅ NEW: which leg picks up from the package's current hub?
            var legs = await _context.OrderTransportLegs
                .AsNoTracking()
                .Where(l => l.StoreOrderId == storeOrderId)
                .OrderBy(l => l.LegNumber)
                .ToListAsync();

            OrderTransportLeg? pickupLeg = null;
            OrderTransportLeg? arrivedLeg = null;   // set only when the package is waiting at the last hub
            int stage = 0;                          // 0 = origin hub, k = hub after leg k

            if (legs.Count > 0)
            {
                pickupLeg = legs.FirstOrDefault(l => l.LegStatus != "Delivered");

                if (pickupLeg != null)
                {
                    stage = pickupLeg.LegNumber - 1;
                }
                else
                {
                    var lastLeg = legs.Last();
                    if (lastLeg.LegType != "Local")
                    {
                        arrivedLeg = lastLeg;            // last hub, no local leg yet
                        stage = lastLeg.LegNumber;
                    }
                    else
                    {
                        pickupLeg = lastLeg;             // everything delivered, including the local leg
                        stage = lastLeg.LegNumber - 1;
                    }
                }
            }

            // order, store and the first transporter ids (the transporter and plan joins are removed here)
            var r = await (
                from sd in _context.ShippingDetails
                join so in _context.StoreOrders on sd.StoreOrderId equals so.StoreOrderId
                join b in _context.BusinessRegisters on so.StoreId equals b.BusRegId

                where sd.StoreOrderId == storeOrderId && sd.TransporterRegId != null
                select new
                {
                    so.StoreOrderId,
                    so.OrderId,
                    so.Storeorder_Status,

                    ShippingTransporterRegId = sd.TransporterRegId,
                    ShippingPlanId = sd.TransporterPlanId,

                    b.BusRegId,
                    b.BusinessName,
                    b.Address1,
                    b.Address2,
                    b.Town,
                    b.BusinessCity,
                    b.BusinessState,
                    b.PostalCode,
                    b.BusMobileNo,

                    Package = _context.ShippingPackageDetails
                        .Where(p => p.StoreOrderId == so.StoreOrderId)
                        .Select(p => new PackageDetailsDto
                        {
                            Length = p.PackageLength,
                            Width = p.PackageWidth,
                            Height = p.PackageHeight,
                            DimensionUnit = p.DimensionUnit,
                            Weight = p.PackageWeight,
                            WeightUnit = p.WeightUnit
                        })
                        .FirstOrDefault()
                }
            ).AsNoTracking().FirstOrDefaultAsync();

            if (r == null)
                return null;

            // ✅ changed: transporter and plan of the pickup leg (the first ones for old orders)
            int transporterRegId = pickupLeg?.TransporterRegId ?? r.ShippingTransporterRegId!.Value;
            int? planId = pickupLeg?.TransporterPlanId ?? r.ShippingPlanId;

            var t = await _context.TransporterRegisters
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.TransporterRegId == transporterRegId);

            if (t == null)
                return null;

            var tp = planId.HasValue
                ? await _context.TransporterTravelPlans
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.PlanId == planId.Value)
                : null;

            // ✅ changed: start location = the hub where the pickup leg starts (the store's hub for old orders)
            string? startPin = pickupLeg?.FromPin ?? r.PostalCode;

            var hub = await _context.HubDetails
                .AsNoTracking()
                .Where(h => h.Pin == startPin)
                .Select(h => new { h.HubName, h.City, h.State })
                .FirstOrDefaultAsync();

            // ✅ changed: this hub's own verification row (store order + stage)
            var v = await _context.HubStoreOrderVerifications
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.StoreOrderId == storeOrderId && x.LegNumber == stage);

            return new HubStoreOrderDetailsDto
            {
                StoreOrderId = r.StoreOrderId,
                OrderId = r.OrderId,
                OrderStatus =
                    r.Storeorder_Status == "Pending" ? "New" :
                    r.Storeorder_Status == "Delivered" ? "Completed" : "In Progress",
                HubStatus = (v != null && v.PackageHandedOver) ? "Handed Over" : "New",

                Package = r.Package,

                Business = new BusinessDetailsDto
                {
                    StoreId = r.BusRegId,
                    StoreName = r.BusinessName,
                    Address = string.Join(", ", new[] { r.Address1, r.Address2, r.Town, r.BusinessCity, r.BusinessState }
                                  .Where(s => !string.IsNullOrWhiteSpace(s)))
                              + (string.IsNullOrEmpty(r.PostalCode) ? "" : " " + r.PostalCode),
                    Phone = r.BusMobileNo
                },

                Transporter = new TransporterDetailsDto
                {
                    TransporterRegId = t.TransporterRegId,
                    TransporterName = t.TransporterName,
                    Address = string.Join(", ", new[] { t.Address, t.Town, t.City, t.State }
                                  .Where(s => !string.IsNullOrWhiteSpace(s)))
                              + (string.IsNullOrEmpty(t.PostalCode) ? "" : " - " + t.PostalCode),
                    Phone = t.PhoneNumber,
                    Email = t.Email,
                    Status = t.Status
                },

                Travel = new TravelDetailsDto
                {
                    StartLocationName = hub?.HubName,
                    StartLocationAddress = hub == null ? null : $"{hub.City}, {hub.State}",

                    DestinationTown = tp?.DestinationTown,
                    DestinationCity = tp?.DestinationCity,
                    DestinationState = tp?.DestinationState,
                    DestinationCountry = tp?.DestinationCountry,
                    DestinationPin = tp?.DestinationPin,

                    StartDate = tp?.StartDate,
                    EtaDate = tp?.ArrivalDate,

                    VehicleName = tp?.VehicleName,
                    VehicleNumber = tp?.VehicleRegistration,
                    VehicleType = tp?.VehicleType
                },

                Checklist = new ChecklistDto
                {
                    PackageVerified = v?.PackageVerified ?? false,
                    SecurityCheck = v?.SecurityCheck ?? false,
                    TravelPlanVerified = v?.TravelPlanVerified ?? false,
                    TransporterVerified = v?.TransporterVerified ?? false,
                    PackageHandedOver = v?.PackageHandedOver ?? false
                }
            };
        }
        //public async Task<HubStoreOrderDetailsDto?> GetStoreOrderDetailsAsync(int storeOrderId)
        //{
        //    var r = await (
        //        from sd in _context.ShippingDetails
        //        join so in _context.StoreOrders on sd.StoreOrderId equals so.StoreOrderId
        //        join b in _context.BusinessRegisters on so.StoreId equals b.BusRegId
        //        join t in _context.TransporterRegisters on sd.TransporterRegId equals t.TransporterRegId

        //        join tp in _context.TransporterTravelPlans
        //            on sd.TransporterPlanId equals tp.PlanId into tpGroup
        //        from tp in tpGroup.DefaultIfEmpty()

        //        where sd.StoreOrderId == storeOrderId && sd.TransporterRegId != null
        //        select new
        //        {
        //            so.StoreOrderId,
        //            so.OrderId,
        //            so.Storeorder_Status,

        //            b.BusRegId,
        //            b.BusinessName,
        //            b.Address1,
        //            b.Address2,
        //            b.Town,
        //            b.BusinessCity,
        //            b.BusinessState,
        //            b.PostalCode,
        //            b.BusMobileNo,

        //            t.TransporterRegId,
        //            t.TransporterName,
        //            t.Address,
        //            TransporterTown = t.Town,
        //            TransporterCity = t.City,
        //            TransporterState = t.State,
        //            TransporterPostal = t.PostalCode,
        //            t.PhoneNumber,
        //            TransporterEmail = t.Email,
        //            t.Status,

        //            PlanStartDate = tp != null ? tp.StartDate : (DateTime?)null,
        //            PlanArrivalDate = tp != null ? tp.ArrivalDate : (DateTime?)null,
        //            DestTown = tp != null ? tp.DestinationTown : null,
        //            DestCity = tp != null ? tp.DestinationCity : null,
        //            DestState = tp != null ? tp.DestinationState : null,
        //            DestCountry = tp != null ? tp.DestinationCountry : null,
        //            DestPin = tp != null ? tp.DestinationPin : null,
        //            VehicleName = tp != null ? tp.VehicleName : null,
        //            VehicleReg = tp != null ? tp.VehicleRegistration : null,
        //            VehicleType = tp != null ? tp.VehicleType : null,

        //            // Start location = hub whose pin matches the store pincode
        //            Hub = _context.HubDetails
        //                .Where(h => h.Pin == b.PostalCode)
        //                .Select(h => new { h.HubName, h.City, h.State })
        //                .FirstOrDefault(),

        //            Package = _context.ShippingPackageDetails
        //                .Where(p => p.StoreOrderId == so.StoreOrderId)
        //                .Select(p => new PackageDetailsDto
        //                {
        //                    Length = p.PackageLength,
        //                    Width = p.PackageWidth,
        //                    Height = p.PackageHeight,
        //                    DimensionUnit = p.DimensionUnit,
        //                    Weight = p.PackageWeight,
        //                    WeightUnit = p.WeightUnit
        //                })
        //                .FirstOrDefault()
        //        }
        //    ).AsNoTracking().FirstOrDefaultAsync();

        //    if (r == null)
        //        return null;

        //    var v = await _context.HubStoreOrderVerifications
        //        .AsNoTracking()
        //        .FirstOrDefaultAsync(x => x.StoreOrderId == storeOrderId);

        //    return new HubStoreOrderDetailsDto
        //    {
        //        StoreOrderId = r.StoreOrderId,
        //        OrderId = r.OrderId,
        //        OrderStatus =
        //            r.Storeorder_Status == "Pending" ? "New" :
        //            r.Storeorder_Status == "Delivered" ? "Completed" : "In Progress",
        //        HubStatus = (v != null && v.PackageHandedOver) ? "Handed Over" : "New",

        //        Package = r.Package,

        //        Business = new BusinessDetailsDto
        //        {
        //            StoreId = r.BusRegId,
        //            StoreName = r.BusinessName,
        //            Address = string.Join(", ", new[] { r.Address1, r.Address2, r.Town, r.BusinessCity, r.BusinessState }
        //                          .Where(s => !string.IsNullOrWhiteSpace(s)))
        //                      + (string.IsNullOrEmpty(r.PostalCode) ? "" : " " + r.PostalCode),
        //            Phone = r.BusMobileNo
        //        },

        //        Transporter = new TransporterDetailsDto
        //        {
        //            TransporterRegId = r.TransporterRegId,
        //            TransporterName = r.TransporterName,
        //            Address = string.Join(", ", new[] { r.Address, r.TransporterTown, r.TransporterCity, r.TransporterState }
        //                          .Where(s => !string.IsNullOrWhiteSpace(s)))
        //                      + (string.IsNullOrEmpty(r.TransporterPostal) ? "" : " - " + r.TransporterPostal),
        //            Phone = r.PhoneNumber,
        //            Email = r.TransporterEmail,
        //            Status = r.Status
        //        },

        //        Travel = new TravelDetailsDto
        //        {
        //            StartLocationName = r.Hub?.HubName,
        //            StartLocationAddress = r.Hub == null ? null : $"{r.Hub.City}, {r.Hub.State}",

        //            DestinationTown = r.DestTown,
        //            DestinationCity = r.DestCity,
        //            DestinationState = r.DestState,
        //            DestinationCountry = r.DestCountry,
        //            DestinationPin = r.DestPin,

        //            StartDate = r.PlanStartDate,
        //            EtaDate = r.PlanArrivalDate,

        //            VehicleName = r.VehicleName,
        //            VehicleNumber = r.VehicleReg,
        //            VehicleType = r.VehicleType
        //        },

        //        Checklist = new ChecklistDto
        //        {
        //            PackageVerified = v?.PackageVerified ?? false,
        //            SecurityCheck = v?.SecurityCheck ?? false,
        //            TravelPlanVerified = v?.TravelPlanVerified ?? false,
        //            TransporterVerified = v?.TransporterVerified ?? false,
        //            PackageHandedOver = v?.PackageHandedOver ?? false
        //        }
        //    };


        //}

        //public async Task<HubSenderOrderDetailsDto?> GetSenderOrderDetailsAsync(int senderOrderId)
        //{
        //    var r = await (
        //        from so in _context.SenderOrders
        //        join s in _context.SenderRegisters on so.SenderRegId equals s.SenderRegId
        //        join t in _context.TransporterRegisters on so.TransporterRegId.Value equals t.TransporterRegId

        //        join tp in _context.TransporterTravelPlans
        //            on so.TransporterPlanId equals tp.PlanId into tpGroup
        //        from tp in tpGroup.DefaultIfEmpty()

        //        where so.SenderOrderId == senderOrderId && so.TransporterRegId != null
        //        select new
        //        {
        //            so.SenderOrderId,
        //            so.DeliveryStatus,

        //            // Package (from sender_orders)
        //            so.PackageLength,
        //            so.PackageWidth,
        //            so.PackageHeight,
        //            so.PackageWeight,

        //            // Sender (from sender register)
        //            SenderId = s.SenderRegId,
        //            SenderName = s.SenderName,
        //            SenderAddr = s.Address,
        //            SenderTown = s.Town,
        //            SenderCity = s.City,
        //            SenderState = s.State,
        //            SenderPostal = s.PostalCode,
        //            SenderPhone = s.PhoneNumber,
        //            SenderEmail = s.Email,

        //            // Transporter
        //            TransporterId = t.TransporterRegId,
        //            TransporterName = t.TransporterName,
        //            TransporterAddr = t.Address,
        //            TransporterTown = t.Town,
        //            TransporterCity = t.City,
        //            TransporterState = t.State,
        //            TransporterPostal = t.PostalCode,
        //            TransporterPhone = t.PhoneNumber,
        //            TransporterEmail = t.Email,
        //            TransporterStatus = t.Status,

        //            // Travel plan
        //            PlanStartDate = tp != null ? tp.StartDate : (DateTime?)null,
        //            PlanArrivalDate = tp != null ? tp.ArrivalDate : (DateTime?)null,
        //            DestTown = tp != null ? tp.DestinationTown : null,
        //            DestCity = tp != null ? tp.DestinationCity : null,
        //            DestState = tp != null ? tp.DestinationState : null,
        //            DestCountry = tp != null ? tp.DestinationCountry : null,
        //            DestPin = tp != null ? tp.DestinationPin : null,
        //            VehicleName = tp != null ? tp.VehicleName : null,
        //            VehicleReg = tp != null ? tp.VehicleRegistration : null,
        //            VehicleType = tp != null ? tp.VehicleType : null,

        //            // Start location = assigned hub (pin matches pickup pincode)
        //            Hub = _context.HubDetails
        //                .Where(h => h.Pin == so.PickupPincode)
        //                .Select(h => new { h.HubName, h.City, h.State })
        //                .FirstOrDefault()
        //        }
        //    ).AsNoTracking().FirstOrDefaultAsync();

        //    if (r == null)
        //        return null;

        //    var v = await _context.HubSenderOrderVerifications
        //        .AsNoTracking()
        //        .FirstOrDefaultAsync(x => x.SenderOrderId == senderOrderId);

        //    return new HubSenderOrderDetailsDto
        //    {
        //        SenderOrderId = r.SenderOrderId,
        //        OrderStatus =
        //            r.DeliveryStatus == "Pending" ? "New" :
        //            r.DeliveryStatus == "Delivered" ? "Completed" : "In Progress",
        //        HubStatus = (v != null && v.PackageHandedOver) ? "Handed Over" : "New",

        //        Package = new PackageDetailsDto
        //        {
        //            Length = r.PackageLength,
        //            Width = r.PackageWidth,
        //            Height = r.PackageHeight,
        //            DimensionUnit = "cm",
        //            Weight = r.PackageWeight,
        //            WeightUnit = "kg"
        //        },

        //        Sender = new SenderDetailsDto
        //        {
        //            SenderRegId = r.SenderId,
        //            SenderName = r.SenderName,
        //            Address = string.Join(", ", new[] { r.SenderAddr, r.SenderTown, r.SenderCity, r.SenderState }
        //                          .Where(x => !string.IsNullOrWhiteSpace(x)))
        //                      + (string.IsNullOrEmpty(r.SenderPostal) ? "" : " " + r.SenderPostal),
        //            Phone = r.SenderPhone,
        //            Email = r.SenderEmail
        //        },

        //        Transporter = new TransporterDetailsDto
        //        {
        //            TransporterRegId = r.TransporterId,
        //            TransporterName = r.TransporterName,
        //            Address = string.Join(", ", new[] { r.TransporterAddr, r.TransporterTown, r.TransporterCity, r.TransporterState }
        //                          .Where(x => !string.IsNullOrWhiteSpace(x)))
        //                      + (string.IsNullOrEmpty(r.TransporterPostal) ? "" : " - " + r.TransporterPostal),
        //            Phone = r.TransporterPhone,
        //            Email = r.TransporterEmail,
        //            Status = r.TransporterStatus
        //        },

        //        Travel = new TravelDetailsDto
        //        {
        //            StartLocationName = r.Hub?.HubName,
        //            StartLocationAddress = r.Hub == null ? null : $"{r.Hub.City}, {r.Hub.State}",

        //            DestinationTown = r.DestTown,
        //            DestinationCity = r.DestCity,
        //            DestinationState = r.DestState,
        //            DestinationCountry = r.DestCountry,
        //            DestinationPin = r.DestPin,

        //            StartDate = r.PlanStartDate,
        //            EtaDate = r.PlanArrivalDate,

        //            VehicleName = r.VehicleName,
        //            VehicleNumber = r.VehicleReg,
        //            VehicleType = r.VehicleType
        //        },

        //        Checklist = new ChecklistDto
        //        {
        //            PackageVerified = v?.PackageVerified ?? false,
        //            SecurityCheck = v?.SecurityCheck ?? false,
        //            TravelPlanVerified = v?.TravelPlanVerified ?? false,
        //            TransporterVerified = v?.TransporterVerified ?? false,
        //            PackageHandedOver = v?.PackageHandedOver ?? false
        //        }
        //    };
        //}


        public async Task<HubSenderOrderDetailsDto?> GetSenderOrderDetailsAsync(int senderOrderId)
        {
            // ✅ NEW: which leg picks up from the package's current hub?
            var legs = await _context.SenderOrderLegs
                .AsNoTracking()
                .Where(l => l.SenderOrderId == senderOrderId)
                .OrderBy(l => l.LegNumber)
                .ToListAsync();

            SenderOrderLeg? pickupLeg = null;
            int stage = 0;                                   // 0 = origin hub, k = hub after leg k

            if (legs.Count > 0)
            {
                pickupLeg = legs.FirstOrDefault(l => l.LegStatus != "Delivered") ?? legs.Last();
                stage = pickupLeg.LegNumber - 1;
            }

            // order and sender (the transporter and plan joins are removed here)
            var r = await (
                from so in _context.SenderOrders
                join s in _context.SenderRegisters on so.SenderRegId equals s.SenderRegId

                where so.SenderOrderId == senderOrderId && so.TransporterRegId != null
                select new
                {
                    so.SenderOrderId,
                    so.DeliveryStatus,
                    so.PickupPincode,

                    ShippingTransporterRegId = so.TransporterRegId,
                    ShippingPlanId = so.TransporterPlanId,

                    // Package (from sender_orders)
                    so.PackageLength,
                    so.PackageWidth,
                    so.PackageHeight,
                    so.PackageWeight,

                    // Sender (from sender register)
                    SenderId = s.SenderRegId,
                    SenderName = s.SenderName,
                    SenderAddr = s.Address,
                    SenderTown = s.Town,
                    SenderCity = s.City,
                    SenderState = s.State,
                    SenderPostal = s.PostalCode,
                    SenderPhone = s.PhoneNumber,
                    SenderEmail = s.Email
                }
            ).AsNoTracking().FirstOrDefaultAsync();

            if (r == null)
                return null;

            // ✅ changed: transporter and plan of the pickup leg (the order's own for old orders)
            int transporterRegId = pickupLeg?.TransporterRegId ?? r.ShippingTransporterRegId!.Value;
            int? planId = pickupLeg?.TransporterPlanId ?? r.ShippingPlanId;

            var t = await _context.TransporterRegisters
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.TransporterRegId == transporterRegId);

            if (t == null)
                return null;

            var tp = planId.HasValue
                ? await _context.TransporterTravelPlans
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.PlanId == planId.Value)
                : null;

            // ✅ changed: start location = the hub where the pickup leg starts (the pickup pincode for old orders)
            string? startPin = pickupLeg?.FromPin ?? r.PickupPincode;

            var hub = await _context.HubDetails
                .AsNoTracking()
                .Where(h => h.Pin == startPin)
                .Select(h => new { h.HubName, h.City, h.State })
                .FirstOrDefaultAsync();

            // ✅ changed: this hub's own verification row
            var v = await _context.HubSenderOrderVerifications
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.SenderOrderId == senderOrderId && x.LegNumber == stage);

            return new HubSenderOrderDetailsDto
            {
                SenderOrderId = r.SenderOrderId,
                OrderStatus =
                    r.DeliveryStatus == "Pending" ? "New" :
                    r.DeliveryStatus == "Delivered" ? "Completed" : "In Progress",
                HubStatus = (v != null && v.PackageHandedOver) ? "Handed Over" : "New",

                Package = new PackageDetailsDto
                {
                    Length = r.PackageLength,
                    Width = r.PackageWidth,
                    Height = r.PackageHeight,
                    DimensionUnit = "cm",
                    Weight = r.PackageWeight,
                    WeightUnit = "kg"
                },

                Sender = new SenderDetailsDto
                {
                    SenderRegId = r.SenderId,
                    SenderName = r.SenderName,
                    Address = string.Join(", ", new[] { r.SenderAddr, r.SenderTown, r.SenderCity, r.SenderState }
                                  .Where(x => !string.IsNullOrWhiteSpace(x)))
                              + (string.IsNullOrEmpty(r.SenderPostal) ? "" : " " + r.SenderPostal),
                    Phone = r.SenderPhone,
                    Email = r.SenderEmail
                },

                Transporter = new TransporterDetailsDto
                {
                    TransporterRegId = t.TransporterRegId,
                    TransporterName = t.TransporterName,
                    Address = string.Join(", ", new[] { t.Address, t.Town, t.City, t.State }
                                  .Where(x => !string.IsNullOrWhiteSpace(x)))
                              + (string.IsNullOrEmpty(t.PostalCode) ? "" : " - " + t.PostalCode),
                    Phone = t.PhoneNumber,
                    Email = t.Email,
                    Status = t.Status
                },

                Travel = new TravelDetailsDto
                {
                    StartLocationName = hub?.HubName,
                    StartLocationAddress = hub == null ? null : $"{hub.City}, {hub.State}",

                    DestinationTown = tp?.DestinationTown,
                    DestinationCity = tp?.DestinationCity,
                    DestinationState = tp?.DestinationState,
                    DestinationCountry = tp?.DestinationCountry,
                    DestinationPin = tp?.DestinationPin,

                    StartDate = tp?.StartDate,
                    EtaDate = tp?.ArrivalDate,

                    VehicleName = tp?.VehicleName,
                    VehicleNumber = tp?.VehicleRegistration,
                    VehicleType = tp?.VehicleType
                },

                Checklist = new ChecklistDto
                {
                    PackageVerified = v?.PackageVerified ?? false,
                    SecurityCheck = v?.SecurityCheck ?? false,
                    TravelPlanVerified = v?.TravelPlanVerified ?? false,
                    TransporterVerified = v?.TransporterVerified ?? false,
                    PackageHandedOver = v?.PackageHandedOver ?? false
                }
            };
        }


        //summary counts
        public async Task<HubMonthlyCountsDto> GetStoreOrderCountsAsync(int month, int year, int? hubId)
        {
            var start = new DateTime(year, month, 1);
            var end = start.AddMonths(1);

            string? hubPin = null;
            if (hubId.HasValue)
            {
                hubPin = await _context.HubDetails
                    .Where(h => h.HubId == hubId.Value)
                    .Select(h => h.Pin)
                    .FirstOrDefaultAsync();

                // Unknown hub -> zero counts
                if (string.IsNullOrWhiteSpace(hubPin))
                    return new HubMonthlyCountsDto { Month = month, Year = year };

                hubPin = hubPin.Trim();
            }

            var rows = await (
                from sd in _context.ShippingDetails
                join so in _context.StoreOrders on sd.StoreOrderId equals so.StoreOrderId
                join o in _context.Orders on so.OrderId equals o.OrderId
                join b in _context.BusinessRegisters on so.StoreId equals b.BusRegId
                where sd.TransporterRegId != null && o.OrderStatus == "Paid"
                      && o.OrderDate >= start && o.OrderDate < end
                      && (hubPin == null || b.PostalCode == hubPin)
                select new
                {
                    sd.ShippingStatus,
                    HubStatus = _context.HubStoreOrderVerifications
                        .Where(v => v.StoreOrderId == so.StoreOrderId)
                        .Select(v => v.HubStatus)
                        .FirstOrDefault()
                }
            ).AsNoTracking().ToListAsync();

            return new HubMonthlyCountsDto
            {
                Month = month,
                Year = year,
                Total = rows.Count,
                Pending = rows.Count(x =>
                    string.IsNullOrWhiteSpace(x.ShippingStatus) ||
                    x.ShippingStatus.Trim().Equals("Pending", StringComparison.OrdinalIgnoreCase) ||
                    x.ShippingStatus.Trim().Equals("Not Shipped", StringComparison.OrdinalIgnoreCase) ||
                    x.ShippingStatus.Trim().Equals("NotShipped", StringComparison.OrdinalIgnoreCase)),
                ReachedHub = rows.Count(x => x.HubStatus == "Package Reached Hub"),
                HandedOver = rows.Count(x => x.HubStatus == "Handed Over")
            };
        }

        public async Task<HubMonthlyCountsDto> GetSenderOrderCountsAsync(int month, int year, int? hubId)
        {
            var start = new DateTime(year, month, 1);
            var end = start.AddMonths(1);

            string? hubPin = null;
            if (hubId.HasValue)
            {
                hubPin = await _context.HubDetails
                    .Where(h => h.HubId == hubId.Value)
                    .Select(h => h.Pin)
                    .FirstOrDefaultAsync();

                if (string.IsNullOrWhiteSpace(hubPin))
                    return new HubMonthlyCountsDto { Month = month, Year = year };

                hubPin = hubPin.Trim();
            }

            var rows = await (
                from so in _context.SenderOrders
                where so.TransporterRegId != null && so.OrderStatus == "Booked"
                      && so.CreatedAt >= start && so.CreatedAt < end
                      && (hubPin == null || so.PickupPincode == hubPin)
                select new
                {
                    so.DeliveryStatus,
                    HubStatus = _context.HubSenderOrderVerifications
                        .Where(v => v.SenderOrderId == so.SenderOrderId)
                        .Select(v => v.HubStatus)
                        .FirstOrDefault()
                }
            ).AsNoTracking().ToListAsync();

            return new HubMonthlyCountsDto
            {
                Month = month,
                Year = year,
                Total = rows.Count,
                Pending = rows.Count(x =>
                    string.IsNullOrWhiteSpace(x.DeliveryStatus) ||
                    x.DeliveryStatus.Trim().Equals("Pending", StringComparison.OrdinalIgnoreCase)),
                ReachedHub = rows.Count(x => x.HubStatus == "Package Reached Hub"),
                HandedOver = rows.Count(x => x.HubStatus == "Handed Over")
            };
        }

        public async Task<List<OrderTransportLeg>> GetLegsByStoreOrderIdAsync(int storeOrderId)
        {
            return await _context.OrderTransportLegs
                .AsNoTracking()
                .Where(l => l.StoreOrderId == storeOrderId)
                .OrderBy(l => l.LegNumber)
                .ToListAsync();
        }

        public async Task<TransporterContactDto?> GetTransporterContactAsync(int transporterRegId)
        {
            return await _context.TransporterRegisters
                .AsNoTracking()
                .Where(t => t.TransporterRegId == transporterRegId)
                .Select(t => new TransporterContactDto
                {
                    TransporterRegId = t.TransporterRegId,
                    Name = t.TransporterName,
                    Email = t.Email                       // <-- your email column name
                })
                .FirstOrDefaultAsync();
        }
    }
}



