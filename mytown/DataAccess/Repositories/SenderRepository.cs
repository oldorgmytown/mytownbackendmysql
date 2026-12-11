using Microsoft.EntityFrameworkCore;

using mytown.DataAccess.Interfaces;
using mytown.DTOs;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Models.mytown.DataAccess;
using Stripe;

namespace mytown.DataAccess.Implementations
{
    public class SenderRepository : ISenderRepository
    {
        private readonly AppDbContext _context;
        private readonly ICourierServiceRepository _courierService;

        public SenderRepository(AppDbContext context, ICourierServiceRepository courierService)
        {
            _context = context;
            _courierService = courierService;
        }

        // ---------------- EMAIL CHECK ----------------
        public async Task<(bool isTaken, string message)> IsEmailTaken(string email)
        {
            var sender = await _context.SenderRegisters
                .FirstOrDefaultAsync(s => s.Email.ToLower() == email.ToLower());

            if (sender == null || sender.Status == "Deactivated")
                return (false, null);

            if (sender.Status == "Blocked")
                return (true, "This email is blocked. Please contact support.");

            return (true, null);
        }

        // ---------------- PENDING SENDER VERIFICATION ----------------
        public async Task SavePendingSenderVerification(PendingSenderVerification pending)
        {
            _context.PendingSenderVerifications.Add(pending);
            await _context.SaveChangesAsync();
        }

        public async Task<PendingSenderVerification> FindPendingSenderVerificationByToken(string token)
        {
            return await _context.PendingSenderVerifications
                .FirstOrDefaultAsync(p => p.Token == token);
        }

        public async Task<PendingSenderVerification> FindPendingSenderVerificationByEmail(string email)
        {
            return await _context.PendingSenderVerifications
                .FirstOrDefaultAsync(p => p.Email.ToLower() == email.ToLower()
                                       && p.ExpiryDate > DateTime.UtcNow);
        }

        public async Task DeletePendingSenderVerification(string token)
        {
            var pending = await _context.PendingSenderVerifications
                .FirstOrDefaultAsync(p => p.Token == token);

            if (pending != null)
            {
                _context.PendingSenderVerifications.Remove(pending);
                await _context.SaveChangesAsync();
            }
        }

        // ---------------- REGISTER SENDER ----------------
        public async Task<SenderRegister> RegisterSender(SenderRegister sender)
        {
            try
            {
                _context.SenderRegisters.Add(sender);
                await _context.SaveChangesAsync();
                return sender;
            }
            catch (DbUpdateException ex)
            {
                Console.WriteLine("Database Update Exception: " + ex.Message);
                if (ex.InnerException != null)
                    Console.WriteLine("Inner Exception: " + ex.InnerException.Message);

                throw new Exception("There was an error saving the sender registration to the database.");
            }
            catch (Exception ex)
            {
                Console.WriteLine("General Exception: " + ex.Message);
                throw new Exception("An unexpected error occurred during sender registration.");
            }
        }

        // ---------------- GET BY ID ----------------
        public async Task<SenderRegister> GetSenderByIdAsync(int senderRegId)
        {
            return await _context.SenderRegisters
                .FirstOrDefaultAsync(s => s.SenderRegId == senderRegId);
        }

        // ---------------- CREATE SENDER ORDER ----------------

        public async Task<int> CreateSenderOrderAsync(CreateSenderOrderDto dto)
        {
            var order = new SenderOrder
            {
                SenderRegId = dto.SenderId,

                ProductName = dto.ProductName,
                ProductCost = dto.ProductCost,

                PackageLength = dto.PackageLength,
                PackageWidth = dto.PackageWidth,
                PackageHeight = dto.PackageHeight,
                PackageWeight = dto.PackageWeight,

                IsFragile = dto.IsFragile,
                IsPerishable = dto.IsPerishable,

                SpecialInstructions = dto.SpecialInstructions,

                PickupAddress = dto.PickupAddress,
                PickupTown = dto.PickupTown,
                PickupCity = dto.PickupCity,
                PickupState = dto.PickupState,
                PickupCountry = dto.PickupCountry,
                PickupPincode = dto.PickupPincode,

                PickupDate = dto.PickupDate,
                PickupTime = dto.PickupTime,

                ReceiverName = dto.ReceiverName,
                ReceiverPhone = dto.ReceiverPhone,

                ReceiverAddress = dto.ReceiverAddress,
                ReceiverTown = dto.ReceiverTown,
                ReceiverCity = dto.ReceiverCity,
                ReceiverState = dto.ReceiverState,
                ReceiverCountry = dto.ReceiverCountry,
                ReceiverPincode = dto.ReceiverPincode,
                TransporterCharges = 50m, // Default transporter charges
            };

            _context.SenderOrders.Add(order);

            await _context.SaveChangesAsync();

            return order.SenderOrderId;
        }

        // geting transorter matching

        public async Task<MatchingTransporterDto?> GetMatchingTransportersAsync(int senderOrderId)
        {
            var order = await _context.SenderOrders
                .FirstOrDefaultAsync(x => x.SenderOrderId == senderOrderId);

            if (order == null)
                throw new Exception("Sender order not found");

            DateTime bookingDateTime =
                TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
                    DateTime.UtcNow,
                    "India Standard Time");
            var pickupTime = DateTime.ParseExact(order.PickupTime, "h:mm tt", System.Globalization.CultureInfo.InvariantCulture).TimeOfDay;

            var pickupDateTime = order.PickupDate.Date.Add(pickupTime);

            if (pickupDateTime < bookingDateTime)
                throw new Exception("Pickup date and time cannot be in the past.");

            // =========================================================
            // GET COURIER PRICE (unchanged)
            // =========================================================

            var courierOptions = await _courierService.GetBestCourierOptions(
                order.PickupCity,
                order.PickupState,
                order.PickupCountry,
                order.ReceiverState,
                order.PackageWeight ?? 0m
            );

            var courierOption = courierOptions
                .OrderBy(x => x.Cost)
                .FirstOrDefault();

            decimal transporterCharges;

            if (courierOption != null)
            {
                transporterCharges = Math.Round(courierOption.Cost / 2m, 2);
            }
            else
            {
                transporterCharges = 50m;
            }

            decimal weight = order.PackageWeight ?? 0m;

            // ✅ NEW: open plans that start at or after the pickup time, accept fragile / perishable if needed,
            // and (optionally) can carry the weight. Used for every leg.
            IQueryable<SenderPlanLeg> Candidates(bool checkWeight) =>
                from x in _context.TransporterTravelPlans
                where x.IsActive
                   && x.PlanStatus == "Available"
                   && x.StartDate >= pickupDateTime
                   && (!order.IsFragile || x.AcceptsFragile)
                   && (!order.IsPerishable || x.AcceptsPerishable)
                   && (!checkWeight || x.MaxWeightKg >= weight)
                select new SenderPlanLeg
                {
                    PlanId = x.PlanId,
                    TransporterRegId = x.TransporterRegId,
                    TransporterName = x.TransporterRegister.TransporterName,
                    Email = x.TransporterRegister.Email,
                    PhoneNumber = x.TransporterRegister.PhoneNumber,
                    VehicleType = x.VehicleType,
                    VehicleName = x.VehicleName,
                    MaxWeightKg = x.MaxWeightKg,
                    StartLocationPin = x.StartLocationPin,
                    DestinationPin = x.DestinationPin,
                    StartDate = x.StartDate,
                    ArrivalDate = x.ArrivalDate,
                    PreferredContact = x.PreferredContact,
                    CreatedAt = x.CreatedAt
                };

            // =========================================================
            // STEP 1: ONE transporter (weight fits)
            // =========================================================
            var single = await Candidates(true)
                .Where(p => p.StartLocationPin == order.PickupPincode
                         && p.DestinationPin == order.ReceiverPincode)
                .OrderBy(p => p.CreatedAt)
                .AsNoTracking()
                .FirstOrDefaultAsync();

            if (single != null)
                return BuildSenderResult(new List<SenderPlanLeg> { single }, transporterCharges, pickupDateTime);

            // =========================================================
            // STEP 2 and 3: TWO or THREE transporters (weight fits on every leg)
            // =========================================================
            // List A: plans leaving from the pickup pincode. List B: plans arriving at the receiver pincode.
            var fromPickup = await Candidates(true)
                .Where(p => p.StartLocationPin == order.PickupPincode)
                .AsNoTracking()
                .ToListAsync();

            var toReceiver = fromPickup.Count == 0
                ? new List<SenderPlanLeg>()
                : await Candidates(true)
                    .Where(p => p.DestinationPin == order.ReceiverPincode)
                    .AsNoTracking()
                    .ToListAsync();

            if (fromPickup.Count > 0 && toReceiver.Count > 0)
            {
                // two transporters: the first ends where the second starts, the second starts after the first arrives
                var twoLegs = (from first in fromPickup
                               join second in toReceiver
                                   on first.DestinationPin equals second.StartLocationPin
                               where first.DestinationPin != order.PickupPincode
                                  && first.DestinationPin != order.ReceiverPincode
                                  && second.StartDate >= first.ArrivalDate
                                  && first.TransporterRegId != second.TransporterRegId
                               orderby second.ArrivalDate, first.StartDate     // earliest delivery first
                               select new List<SenderPlanLeg> { first, second })
                              .FirstOrDefault();

                if (twoLegs != null)
                    return BuildSenderResult(twoLegs, transporterCharges, pickupDateTime);

                // three transporters: add a middle plan between the two lists
                var firstEndPins = fromPickup.Select(p => p.DestinationPin).Distinct().ToList();
                var lastStartPins = toReceiver.Select(p => p.StartLocationPin).Distinct().ToList();

                var middle = await Candidates(true)
                    .Where(p => firstEndPins.Contains(p.StartLocationPin)
                             && lastStartPins.Contains(p.DestinationPin))
                    .AsNoTracking()
                    .ToListAsync();

                var threeLegs = (from first in fromPickup
                                 join mid in middle
                                     on first.DestinationPin equals mid.StartLocationPin
                                 join last in toReceiver
                                     on mid.DestinationPin equals last.StartLocationPin
                                 where mid.StartDate >= first.ArrivalDate
                                    && last.StartDate >= mid.ArrivalDate
                                    && first.TransporterRegId != mid.TransporterRegId
                                    && mid.TransporterRegId != last.TransporterRegId
                                    && first.TransporterRegId != last.TransporterRegId
                                    && new[] { order.PickupPincode, first.DestinationPin, mid.DestinationPin, order.ReceiverPincode }
                                           .Distinct().Count() == 4
                                 orderby last.ArrivalDate, first.StartDate
                                 select new List<SenderPlanLeg> { first, mid, last })
                                .FirstOrDefault();

                if (threeLegs != null)
                    return BuildSenderResult(threeLegs, transporterCharges, pickupDateTime);
            }

            // =========================================================
            // LAST RESORT (unchanged): a single transporter that matches everything except the weight
            // =========================================================
            var matchingQuery = _context.TransporterTravelPlans
                .Include(x => x.TransporterRegister)
                .Where(x =>
                    x.IsActive &&
                    x.PlanStatus == "Available" &&
                    x.StartDate >= pickupDateTime &&
                    x.ArrivalDate >= pickupDateTime &&
                    x.StartLocationPin == order.PickupPincode &&
                    x.DestinationPin == order.ReceiverPincode &&
                    (!order.IsFragile || x.AcceptsFragile) &&
                    (!order.IsPerishable || x.AcceptsPerishable)
                );

            var overweightTransporter = await matchingQuery
                .OrderByDescending(x => x.MaxWeightKg)
                .ThenBy(x => x.CreatedAt)
                .Select(x => new MatchingTransporterDto
                {
                    PlanId = x.PlanId,
                    TransporterRegId = x.TransporterRegId,
                    TransporterName = x.TransporterRegister.TransporterName,
                    Email = x.TransporterRegister.Email,
                    PhoneNumber = x.TransporterRegister.PhoneNumber,
                    VehicleType = x.VehicleType,
                    VehicleName = x.VehicleName,
                    MaxWeightKg = x.MaxWeightKg,
                    StartDate = x.StartDate,
                    ArrivalDate = x.ArrivalDate,
                    PreferredContact = x.PreferredContact,
                    HopCount = 1,
                    Message = "Package weight exceeds transporter maximum weight limit"
                })
                .FirstOrDefaultAsync();

            if (overweightTransporter != null)
            {
                overweightTransporter.transporterCharge = transporterCharges;
            }

            return overweightTransporter;
        }

        // ---------------------------------------------------------------
        // 5. Add this method next to it: builds the result for 1, 2 or 3 transporters
        // ---------------------------------------------------------------
        private static MatchingTransporterDto BuildSenderResult(
            List<SenderPlanLeg> legs, decimal singleCharge, DateTime pickupDateTime)
        {
            var first = legs.First();
            var last = legs.Last();

            TimeSpan total = last.ArrivalDate - pickupDateTime;
            if (total < TimeSpan.Zero) total = TimeSpan.Zero;

            int totalDays = (int)total.TotalDays;
            string totalText = totalDays > 0
                ? $"{totalDays} day(s) {total.Hours} hr"
                : $"{total.Hours} hr";

            return new MatchingTransporterDto
            {
                // first transporter, so existing screens keep working
                PlanId = first.PlanId,
                TransporterRegId = first.TransporterRegId,
                TransporterName = first.TransporterName,
                Email = first.Email,
                PhoneNumber = first.PhoneNumber,
                VehicleType = first.VehicleType,
                VehicleName = first.VehicleName,
                MaxWeightKg = first.MaxWeightKg,
                PreferredContact = first.PreferredContact,
                StartDate = first.StartDate,
                ArrivalDate = last.ArrivalDate,           // when the package reaches the receiver

                // one transporter keeps the existing charge. 2 or 3 transporters: 50 per transporter (to confirm).
                transporterCharge = legs.Count == 1 ? singleCharge : 50m * legs.Count,

                Message = legs.Count == 1
                    ? "Matching transporter found"
                    : $"Delivery through {legs.Count} transporters",

                HopCount = legs.Count,
                TotalDurationHours = Math.Round(total.TotalHours, 1),
                TotalDurationText = totalText,

                Hops = legs.Select((l, i) => new SenderHopDto
                {
                    LegNumber = i + 1,
                    IsFinalLeg = i == legs.Count - 1,
                    PlanId = l.PlanId,
                    TransporterRegId = l.TransporterRegId,
                    TransporterName = l.TransporterName,
                    Email = l.Email,
                    PhoneNumber = l.PhoneNumber,
                    VehicleType = l.VehicleType,
                    VehicleName = l.VehicleName,
                    MaxWeightKg = l.MaxWeightKg,
                    FromPin = l.StartLocationPin,
                    ToPin = l.DestinationPin,
                    StartDate = l.StartDate,
                    ArrivalDate = l.ArrivalDate,
                    PreferredContact = l.PreferredContact
                }).ToList()
            };
        }
        //    public async Task<MatchingTransporterDto?> GetMatchingTransportersAsync(int senderOrderId)
        //    {
        //        var order = await _context.SenderOrders
        //            .FirstOrDefaultAsync(x => x.SenderOrderId == senderOrderId);

        //        if (order == null)
        //            throw new Exception("Sender order not found");

        //        DateTime bookingDateTime =
        //            TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
        //                DateTime.UtcNow,
        //                "India Standard Time");
        //        var pickupTime = DateTime.ParseExact(order.PickupTime, "h:mm tt", System.Globalization.CultureInfo.InvariantCulture).TimeOfDay;

        //        var pickupDateTime = order.PickupDate.Date.Add(pickupTime);

        //        if (pickupDateTime < bookingDateTime)
        //            throw new Exception("Pickup date and time cannot be in the past.");

        //        // =========================================================
        //        // GET COURIER PRICE
        //        // =========================================================

        //        var courierOptions = await _courierService.GetBestCourierOptions(
        //            order.PickupCity,
        //            order.PickupState,
        //            order.PickupCountry,
        //            order.ReceiverState,
        //            order.PackageWeight ?? 0m
        //        );

        //        // Get cheapest courier option
        //        var courierOption = courierOptions
        //            .OrderBy(x => x.Cost)
        //            .FirstOrDefault();

        //        decimal transporterCharges;

        //        if (courierOption != null)
        //        {
        //            transporterCharges = Math.Round(courierOption.Cost / 2m, 2);
        //        }
        //        else
        //        {
        //            transporterCharges = 50m;
        //        }

        //        // Common matching query
        //        var matchingQuery = _context.TransporterTravelPlans
        //.Include(x => x.TransporterRegister)
        //.Where(x =>
        //    x.IsActive &&
        //    x.PlanStatus == "Available" &&
        //    x.StartDate >= pickupDateTime &&
        //    x.ArrivalDate >= pickupDateTime &&
        //     x.StartLocationPin == order.PickupPincode &&
        //        x.DestinationPin == order.ReceiverPincode &&


        //    (!order.IsFragile || x.AcceptsFragile) &&
        //    (!order.IsPerishable || x.AcceptsPerishable)
        //);
        //        // First priority -> weight matching
        //        var exactWeightMatch = await matchingQuery
        //            .Where(x => x.MaxWeightKg >= order.PackageWeight)
        //            .OrderBy(x => x.CreatedAt)
        //            .Select(x => new MatchingTransporterDto
        //            {
        //                PlanId = x.PlanId,
        //                TransporterRegId = x.TransporterRegId,
        //                TransporterName = x.TransporterRegister.TransporterName,
        //                Email = x.TransporterRegister.Email,
        //                PhoneNumber = x.TransporterRegister.PhoneNumber,
        //                VehicleType = x.VehicleType,
        //                VehicleName = x.VehicleName,
        //                MaxWeightKg = x.MaxWeightKg,
        //                StartDate = x.StartDate,
        //                ArrivalDate = x.ArrivalDate,
        //                PreferredContact = x.PreferredContact,
        //               // transporterCharge = transporterCharges,
        //                Message = "Matching transporter found"
        //            })
        //            .FirstOrDefaultAsync();

        //        if (exactWeightMatch != null)
        //        {
        //            exactWeightMatch.transporterCharge = transporterCharges;
        //            return exactWeightMatch;
        //        }

        //        // Second priority -> all matched except weight
        //        var overweightTransporter = await matchingQuery
        //         .OrderByDescending(x => x.MaxWeightKg)
        //         .ThenBy(x => x.CreatedAt)
        //         .Select(x => new MatchingTransporterDto
        //         {
        //             PlanId = x.PlanId,
        //             TransporterRegId = x.TransporterRegId,
        //             TransporterName = x.TransporterRegister.TransporterName,
        //             Email = x.TransporterRegister.Email,
        //             PhoneNumber = x.TransporterRegister.PhoneNumber,
        //             VehicleType = x.VehicleType,
        //             VehicleName = x.VehicleName,
        //             MaxWeightKg = x.MaxWeightKg,
        //             StartDate = x.StartDate,
        //             ArrivalDate = x.ArrivalDate,
        //             PreferredContact = x.PreferredContact,
        //           //  transporterCharge = transporterCharges,
        //             Message = "Package weight exceeds transporter maximum weight limit"
        //         })
        //         .FirstOrDefaultAsync();

        //        if (overweightTransporter != null)
        //        {
        //            overweightTransporter.transporterCharge = transporterCharges;
        //        }

        //        return overweightTransporter;
        //    }
        //    // changed as per transporetr columns - town, city, state, country

        //    public async Task<SenderOrderSummaryDto> GetOrderSummaryAsync(
        //SenderOrderSummaryRequestDto dto)
        //    {
        //        var order = await _context.SenderOrders
        //            .FirstOrDefaultAsync(x => x.SenderOrderId == dto.SenderOrderId);

        //        if (order == null)
        //            throw new Exception("Order not found");

        //        var sender = await _context.SenderRegisters
        //            .FirstOrDefaultAsync(x => x.SenderRegId == order.SenderRegId);

        //        var transporter = await _context.TransporterRegisters
        //            .FirstOrDefaultAsync(x => x.TransporterRegId == dto.TransporterRegId);

        //        var plan = await _context.TransporterTravelPlans
        //            .FirstOrDefaultAsync(x => x.PlanId == dto.TransporterPlanId);

        //        decimal transportCharge = order.TransporterCharges ??  0m;
        //        decimal gstAmount = transportCharge * 0m; // changed to 0% GST as per new requirement
        //        decimal totalAmount = transportCharge + gstAmount;

        //        string startLocation =
        //            $"{plan.StartTown}, {plan.StartCity}, {plan.StartState}, {plan.StartCountry}";

        //        string destinationLocation =
        //            $"{plan.DestinationTown}, {plan.DestinationCity}, {plan.DestinationState}, {plan.DestinationCountry}";

        //        return new SenderOrderSummaryDto
        //        {
        //            ProductName = order.ProductName,
        //            ProductCost = order.ProductCost,

        //            PackageLength = order.PackageLength,
        //            PackageWidth = order.PackageWidth,
        //            PackageHeight = order.PackageHeight,
        //            PackageWeight = order.PackageWeight,

        //            SenderName = sender.SenderName,
        //            SenderPhone = sender.PhoneNumber,

        //            PickupAddress = order.PickupAddress,
        //            PickupDate = order.PickupDate,
        //            PickupTime = order.PickupTime,

        //            ReceiverName = order.ReceiverName,
        //            ReceiverPhone = order.ReceiverPhone,
        //            ReceiverAddress = order.ReceiverAddress,

        //            TransporterRegId = transporter.TransporterRegId,
        //            TransporterName = transporter.TransporterName,
        //            TransporterPhone = transporter.PhoneNumber,

        //            VehicleType = plan.VehicleType,

        //            StartLocation = startLocation,
        //            Destination = destinationLocation,

        //            TransportCharge = transportCharge,
        //            GstAmount = gstAmount,
        //            TotalAmount = totalAmount
        //        };
        //    }

        public async Task<SenderOrderSummaryDto> GetOrderSummaryAsync(
    SenderOrderSummaryRequestDto dto)
        {
            var order = await _context.SenderOrders
                .FirstOrDefaultAsync(x => x.SenderOrderId == dto.SenderOrderId);

            if (order == null)
                throw new Exception("Order not found");

            var sender = await _context.SenderRegisters
                .FirstOrDefaultAsync(x => x.SenderRegId == order.SenderRegId);

            // ✅ CHANGED: the chain of plans (1, 2 or 3 transporters) instead of one plan
            List<TransporterTravelPlan> chain;

            if (dto.Hops != null && dto.Hops.Count > 1)
            {
                chain = await ValidateSenderChainAsync(order, dto.Hops);     // checked again on the server
            }
            else
            {
                // one transporter: as before
                var singlePlan = await _context.TransporterTravelPlans
                    .FirstOrDefaultAsync(x => x.PlanId == dto.TransporterPlanId);

                if (singlePlan == null)
                    throw new Exception("Transporter plan not found");

                chain = new List<TransporterTravelPlan> { singlePlan };
            }

            var firstPlan = chain.First();
            var lastPlan = chain.Last();

            // ✅ CHANGED: all the transporters of the chain (the first one is shown on the page)
            int firstTransporterId = chain.Count > 1 ? firstPlan.TransporterRegId : dto.TransporterRegId;
            var transporterIds = chain.Select(c => c.TransporterRegId).Append(firstTransporterId).Distinct().ToList();

            var transporters = await _context.TransporterRegisters
                .AsNoTracking()
                .Where(t => transporterIds.Contains(t.TransporterRegId))
                .ToListAsync();

            var transporter = transporters.FirstOrDefault(t => t.TransporterRegId == firstTransporterId);

            if (transporter == null)
                throw new Exception("Transporter not found");

            decimal transportCharge = order.TransporterCharges ?? 0m;

            // ✅ NEW: 2 or 3 transporters = 50 per transporter, same as shown in matching
            if (chain.Count > 1)
            {
                transportCharge = 50m * chain.Count;
                order.TransporterCharges = transportCharge;
            }

            decimal gstAmount = transportCharge * 0m; // changed to 0% GST as per new requirement
            decimal totalAmount = transportCharge + gstAmount;

            // ✅ NEW: save one leg row per transporter (the summary can be opened again, so old rows are replaced)
            var oldLegs = await _context.SenderOrderLegs
                .Where(l => l.SenderOrderId == order.SenderOrderId)
                .ToListAsync();
            _context.SenderOrderLegs.RemoveRange(oldLegs);

            decimal legCost = decimal.Round(transportCharge / chain.Count, 2);

            _context.SenderOrderLegs.AddRange(chain.Select((p, i) => new SenderOrderLeg
            {
                SenderOrderId = order.SenderOrderId,
                LegNumber = i + 1,
                IsFinalLeg = i == chain.Count - 1,         // decided here, never by the app
                TransporterPlanId = p.PlanId,
                TransporterRegId = p.TransporterRegId,
                FromPin = p.StartLocationPin,
                ToPin = p.DestinationPin,
                PlannedStart = p.StartDate,
                PlannedArrival = p.ArrivalDate,
                LegStatus = "Assigned",
                HubStatus = "New order",
                LegCost = legCost
            }));

            await _context.SaveChangesAsync();

            string StartText(TransporterTravelPlan p) =>
                $"{p.StartTown}, {p.StartCity}, {p.StartState}, {p.StartCountry}";
            string DestText(TransporterTravelPlan p) =>
                $"{p.DestinationTown}, {p.DestinationCity}, {p.DestinationState}, {p.DestinationCountry}";

            return new SenderOrderSummaryDto
            {
                ProductName = order.ProductName,
                ProductCost = order.ProductCost,

                PackageLength = order.PackageLength,
                PackageWidth = order.PackageWidth,
                PackageHeight = order.PackageHeight,
                PackageWeight = order.PackageWeight,

                SenderName = sender.SenderName,
                SenderPhone = sender.PhoneNumber,

                PickupAddress = order.PickupAddress,
                PickupDate = order.PickupDate,
                PickupTime = order.PickupTime,

                ReceiverName = order.ReceiverName,
                ReceiverPhone = order.ReceiverPhone,
                ReceiverAddress = order.ReceiverAddress,

                // first transporter (the page shows this one)
                TransporterRegId = transporter.TransporterRegId,
                TransporterName = transporter.TransporterName,
                TransporterPhone = transporter.PhoneNumber,

                VehicleType = firstPlan.VehicleType,

                StartLocation = StartText(firstPlan),
                Destination = DestText(lastPlan),          // ✅ CHANGED: the receiver's end, not the first hub

                TransportCharge = transportCharge,
                GstAmount = gstAmount,
                TotalAmount = totalAmount,

                // ✅ NEW
                HopCount = chain.Count,
                Hops = chain.Select((p, i) =>
                {
                    var t = transporters.FirstOrDefault(x => x.TransporterRegId == p.TransporterRegId);
                    return new SenderSummaryHopDto
                    {
                        LegNumber = i + 1,
                        IsFinalLeg = i == chain.Count - 1,
                        TransporterRegId = p.TransporterRegId,
                        TransporterName = t?.TransporterName ?? "",
                        TransporterPhone = t?.PhoneNumber,
                        VehicleType = p.VehicleType,
                        StartLocation = StartText(p),
                        Destination = DestText(p),
                        StartDate = p.StartDate,
                        ArrivalDate = p.ArrivalDate
                    };
                }).ToList()
            };
        }

        // ✅ NEW helper: checks the hops sent by the app (same rules as the sender matching)
        private async Task<List<TransporterTravelPlan>> ValidateSenderChainAsync(
            SenderOrder order, List<SelectedHopRequestDto> hops)
        {
            var ids = hops.OrderBy(h => h.LegNumber).Select(h => h.TransporterPlanId).ToList();

            if (ids.Count > 3 || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Count)
                throw new Exception("Invalid transporter route selected.");

            var pickupTime = DateTime.ParseExact(order.PickupTime, "h:mm tt",
                System.Globalization.CultureInfo.InvariantCulture).TimeOfDay;
            var pickupDateTime = order.PickupDate.Date.Add(pickupTime);
            decimal weight = order.PackageWeight ?? 0m;

            // every plan must still be open, start after the pickup time, fit the weight and the item type
            var plans = await _context.TransporterTravelPlans
                .AsNoTracking()
                .Where(p => ids.Contains(p.PlanId)
                         && p.IsActive
                         && p.PlanStatus == "Available"
                         && p.StartDate >= pickupDateTime
                         && p.MaxWeightKg >= weight
                         && (!order.IsFragile || p.AcceptsFragile)
                         && (!order.IsPerishable || p.AcceptsPerishable))
                .ToListAsync();

            if (plans.Count != ids.Count)
                throw new Exception("Selected transporters are no longer available.");

            var chain = ids.Select(id => plans.First(p => p.PlanId == id)).ToList();

            // if the app sent a transporter id for a hop, it must belong to that plan
            foreach (var hop in hops)
            {
                if (hop.TransporterRegId.HasValue && hop.TransporterRegId.Value > 0)
                {
                    var plan = chain.First(p => p.PlanId == hop.TransporterPlanId);
                    if (plan.TransporterRegId != hop.TransporterRegId.Value)
                        throw new Exception("Selected transporter route is no longer valid.");
                }
            }

            // the chain must start at the pickup pincode and end at the receiver pincode
            if (chain.First().StartLocationPin != order.PickupPincode ||
                chain.Last().DestinationPin != order.ReceiverPincode)
                throw new Exception("Selected transporters do not match the pickup and delivery locations.");

            // each next plan starts where the previous ends, after it arrives, by a different transporter
            for (int i = 1; i < chain.Count; i++)
            {
                var prev = chain[i - 1];
                var next = chain[i];

                if (next.StartLocationPin != prev.DestinationPin
                    || next.StartDate < prev.ArrivalDate
                    || next.TransporterRegId == prev.TransporterRegId)
                    throw new Exception("Selected transporter route is no longer valid.");
            }

            return chain;
        }
        // select transporter
        public async Task<bool> SelectTransporterAsync(
    SelectTransporterDto dto)
        {
            var order =
                await _context.SenderOrders
                .FirstOrDefaultAsync(x =>
                    x.SenderOrderId ==
                    dto.SenderOrderId);

            if (order == null)
                throw new Exception("Order not found");

            order.TransporterRegId =
                dto.TransporterRegId;

            order.TransporterPlanId =
                dto.TransporterPlanId;

            order.OrderStatus =
                "TransporterSelected";
            order.TransporterCharges = dto.TransporterCharges;

            await _context.SaveChangesAsync();

            return true;
        }

        // sender payment

        public async Task<SenderOrder>
             GetSenderOrderAsync(int senderOrderId)
        {
            return await _context.SenderOrders
                .FirstOrDefaultAsync(x =>
                    x.SenderOrderId ==
                    senderOrderId);
        }

        public async Task AddSenderOrderPaymentAsync(
            SenderOrderPayment payment)
        {
            await _context
                .SenderOrderPayments
                .AddAsync(payment);
        }

        public async Task SaveChangesAsync()
        {
            await _context.SaveChangesAsync();
        }

        public async Task<SenderOrderConfirmationDto>
      GetOrderConfirmationAsync(
          int senderOrderId)
        {
            var order =
                await _context.SenderOrders
                .FirstOrDefaultAsync(x =>
                    x.SenderOrderId == senderOrderId);

            if (order == null)
                throw new Exception("Order not found");

            var transporter =
                await _context.TransporterRegisters
                .FirstOrDefaultAsync(x =>
                    x.TransporterRegId == order.TransporterRegId);

            var sender =
                await _context.SenderRegisters
                .FirstOrDefaultAsync(x =>
                    x.SenderRegId == order.SenderRegId);

            var plan =
                            await _context.TransporterTravelPlans
                            .FirstOrDefaultAsync(x =>
                                x.PlanId == order.TransporterPlanId);

            if (transporter == null)
                throw new Exception("Transporter record not found.");
            if (plan == null)
                throw new Exception("Travel plan not found.");
            if (sender == null)
                throw new Exception("Sender record not found.");

            return new SenderOrderConfirmationDto
            {
                SenderOrderId = order.SenderOrderId,
                BookingDate = order.CreatedAt,

                ProductName = order.ProductName,
                Dimensions = $"{order.PackageLength ?? 0} x {order.PackageWidth ?? 0} x {order.PackageHeight ?? 0} cm",
                Weight = $"{order.PackageWeight ?? 0} kg",
                DeclaredValue = order.ProductCost,

                PickupAddress = order.PickupAddress,
                PickupTown = order.PickupTown,
                PickupCity = order.PickupCity,
                PickupState = order.PickupState,
                PickupCountry = order.PickupCountry,
                PickupDate = order.PickupDate,
                PickupTime = order.PickupTime,

                ReceiverName = order.ReceiverName,
                ReceiverPhone = order.ReceiverPhone,
                DeliveryAddress = order.ReceiverAddress,

                EstimatedDeliveryDate = plan.ArrivalDate,

                TransporterName = transporter.TransporterName,
                TransporterPhone = transporter.PhoneNumber,
                VehicleType = plan.VehicleType,

                TransportationCharge = order.TransporterCharges ?? 0m,
                PaymentMethod = "Online Payment",

                SenderName = sender.SenderName,
                SenderPhone = sender.PhoneNumber
            };
        }

        // sender package delivery status

        public async Task<bool>
UpdateSenderPackageDeliveryStatusAsync(
    UpdateSenderPackageDeliveryStatusDto dto)
        {
            var order =
                await _context.SenderOrders
                .FirstOrDefaultAsync(x =>
                    x.SenderOrderId ==
                    dto.SenderOrderId);

            if (order == null)
                throw new Exception("Order not found");

            if (!order.TransporterRegId.HasValue)
                throw new Exception(
                    "Transporter not assigned");

            var legs = await _context.SenderOrderLegs
                .Where(l => l.SenderOrderId == dto.SenderOrderId)
                .OrderBy(l => l.LegNumber)
                .ToListAsync();

            // hub status words saved on the legs
            string? LegHubStatus(string status) =>
                status.Equals("Package Reached Hub", StringComparison.OrdinalIgnoreCase) ? "Reached hub" :
                status.Equals("Handed Over", StringComparison.OrdinalIgnoreCase) ? "Handed over" :
                null;

            int transporterToNotify = order.TransporterRegId.Value;

            if (legs.Count <= 1)
            {
                // one transporter: exactly as today (plus the leg row, if there is one)
                if (order.DeliveryStatus == dto.DeliveryStatus)
                    throw new Exception("Status already updated");

                order.DeliveryStatus = dto.DeliveryStatus;

                var onlyLeg = legs.FirstOrDefault();
                var hubWord = LegHubStatus(dto.DeliveryStatus);
                if (onlyLeg != null && hubWord != null)
                    onlyLeg.HubStatus = hubWord;
            }
            else
            {
                // several transporters: the package is at the hub where the last delivered leg ended,
                // so the leg that picks up from this hub is the first one that is not Delivered yet
                var pickupLeg = legs.FirstOrDefault(l => l.LegStatus != "Delivered") ?? legs.Last();

                var hubWord = LegHubStatus(dto.DeliveryStatus);
                if (hubWord == null)
                    throw new Exception("Only hub statuses can be set here for a shipment with several transporters.");

                if (pickupLeg.HubStatus == hubWord)
                    throw new Exception("Status already updated");

                pickupLeg.HubStatus = hubWord;
                transporterToNotify = pickupLeg.TransporterRegId;     // the transporter who picks up from this hub

                // the origin hub also keeps the order's main status, as today
                if (pickupLeg.LegNumber == 1)
                    order.DeliveryStatus = dto.DeliveryStatus;
            }

            _context.SenderDBNotifications.Add(
                new SenderDBNotifications
                {
                    SenderRegId =
                        order.SenderRegId,

                    Title =
                        "Shipment Status Updated",

                    Message =
                        $"Your shipment #{order.SenderOrderId} is now {dto.DeliveryStatus}.",

                    IsRead = false,

                    CreatedDate =
                        DateTime.UtcNow
                });

            _context.TransporterDBNotifications.Add(
                new TransporterDBNotifications
                {
                    TransporterRegId =
                        transporterToNotify,

                    Title =
                        "Shipment Status Updated",

                    Message =
                        $"Shipment #{order.SenderOrderId} status updated to {dto.DeliveryStatus}.",

                    IsRead = false,

                    CreatedDate =
                        DateTime.UtcNow
                });

            await _context.SaveChangesAsync();

            return true;
        }
        //public async Task<bool>
        //UpdateSenderPackageDeliveryStatusAsync(
        //    UpdateSenderPackageDeliveryStatusDto dto)
        //{
        //    var order =
        //        await _context.SenderOrders
        //        .FirstOrDefaultAsync(x =>
        //            x.SenderOrderId ==
        //            dto.SenderOrderId);

        //    if (order == null)
        //        throw new Exception("Order not found");

        //    if (!order.TransporterRegId.HasValue)
        //        throw new Exception(
        //            "Transporter not assigned");

        //    if (order.DeliveryStatus ==
        //        dto.DeliveryStatus)
        //        throw new Exception(
        //            "Status already updated");

        //    order.DeliveryStatus =
        //        dto.DeliveryStatus;

        //    _context.SenderDBNotifications.Add(
        //        new SenderDBNotifications
        //        {
        //            SenderRegId =
        //                order.SenderRegId,

        //            Title =
        //                "Shipment Status Updated",

        //            Message =
        //                $"Your shipment #{order.SenderOrderId} is now {dto.DeliveryStatus}.",

        //            IsRead = false,

        //            CreatedDate =
        //                DateTime.UtcNow
        //        });

        //    _context.TransporterDBNotifications.Add(
        //        new TransporterDBNotifications
        //        {
        //            TransporterRegId =
        //                order.TransporterRegId.Value,

        //            Title =
        //                "Shipment Status Updated",

        //            Message =
        //                $"Shipment #{order.SenderOrderId} status updated to {dto.DeliveryStatus}.",

        //            IsRead = false,

        //            CreatedDate =
        //                DateTime.UtcNow
        //        });

        //    await _context.SaveChangesAsync();

        //    return true;
        //}

        // update notifications

        public async Task AddSenderNotificationAsync(
    SenderDBNotifications notification)
        {
            await _context
                .SenderDBNotifications
                .AddAsync(notification);
        }

        public async Task AddTransporterNotificationAsync(
    TransporterDBNotifications notification)
        {
            await _context
                .TransporterDBNotifications
                .AddAsync(notification);
        }

        // get trasprter email
        public async Task<TransporterEmailDto>
GetTransporterByIdAsync(int transporterId)
        {
            return await _context.TransporterRegisters
                .Where(t => t.TransporterRegId == transporterId)
                .Select(t => new TransporterEmailDto
                {
                    TransporterId = t.TransporterRegId,
                    TransporterName = t.TransporterName,
                    Email = t.Email
                })
                .FirstOrDefaultAsync();
        }

        public async Task<List<SenderOrdersTabDto>> GetSenderOrdersAsync(int senderId, string orderStatus)
        {
            var today = DateTime.UtcNow.Date;

            var query =
                from o in _context.SenderOrders
                where o.SenderRegId == senderId
                      && o.TransporterRegId != null

                join t in _context.TransporterRegisters
                    on o.TransporterRegId equals t.TransporterRegId
                    into transporterGroup
                from transporter in transporterGroup.DefaultIfEmpty()



                select new SenderOrdersTabDto
                {
                    SenderOrderId = o.SenderOrderId,
                    ProductName = o.ProductName,
                    BookingDate = o.CreatedAt,
                    PickupLocation = o.PickupAddress,
                    DeliveryLocation = o.ReceiverAddress,
                    DeliveryStatus = o.DeliveryStatus,

                    OrderType =
                        o.DeliveryStatus == "Delivered"
                            ? "Delivered"
                            : o.DeliveryStatus == "Pending"
                                ? (o.CreatedAt.Date == today ? "New" : "Pending")
                                : "InProgress",   // includes Package Reached Hub / Handed Over

                    TransporterName = transporter != null ? transporter.TransporterName : null,
                    TransporterPhone = transporter != null ? transporter.PhoneNumber : null,
                    TrackingId = o.TrackingId,

                    EstDeliveryDate = _context.TransporterTravelPlans
        .Where(tp => tp.PlanId == o.TransporterPlanId)
        .Select(tp => (DateTime?)tp.ArrivalDate)
        .FirstOrDefault()
                };

            if (orderStatus == "New")
            {
                query = query.Where(x =>
                    x.DeliveryStatus == "Pending" &&
                    x.BookingDate.Date == today);
            }
            else if (orderStatus == "Pending")
            {
                query = query.Where(x => x.DeliveryStatus == "Pending");
            }
            else if (orderStatus == "In Progress")
            {
                query = query.Where(x =>
                    x.DeliveryStatus.ToLower() == "pickedup" ||
                    x.DeliveryStatus.ToLower() == "inprogress" ||
                    x.DeliveryStatus.ToLower() == "in progress" ||
                    x.DeliveryStatus.ToLower() == "intransit" ||
                    x.DeliveryStatus.ToLower() == "in transit" ||
                    x.DeliveryStatus.ToLower() == "package reached hub" ||
                    x.DeliveryStatus.ToLower() == "handed over");
            }
            else if (orderStatus == "Delivered")
            {
                query = query.Where(x => x.DeliveryStatus == "Delivered");
            }

            return await query
                .OrderByDescending(x => x.BookingDate)
                .ToListAsync();
        }
        public async Task<SenderRegisterDto?> GetSenderProfileAsync(int senderRegId)
        {
            return await _context.SenderRegisters
                .Where(x => x.SenderRegId == senderRegId)
                .Select(x => new SenderRegisterDto
                {
                    SenderId = x.SenderRegId,
                    SenderName = x.SenderName,
                    Email = x.Email,

                    // Usually don't expose password in API
                    Password = "",

                    Address = x.Address,
                    Town = x.Town,
                    City = x.City,
                    State = x.State,
                    Country = x.Country,
                    PostalCode = x.PostalCode,
                    PhoneNumber = x.PhoneNumber,

                    Status = x.Status,
                    SenderRegDate = x.SenderRegDate,
                    IsEmailVerified = x.IsEmailVerified
                })
                .FirstOrDefaultAsync();
        }

        public async Task<bool> UpdateSenderProfileAsync(
    int senderRegId,
    UpdateSenderProfileDto dto)
        {
            var sender = await _context.SenderRegisters
                .FirstOrDefaultAsync(x =>
                    x.SenderRegId == senderRegId);

            if (sender == null)
                return false;

            sender.SenderName = dto.SenderName;
            sender.Address = dto.Address;
            sender.Town = dto.Town;
            sender.City = dto.City;
            sender.State = dto.State;
            sender.Country = dto.Country;
            sender.PostalCode = dto.PostalCode;
            sender.PhoneNumber = dto.PhoneNumber;

            await _context.SaveChangesAsync();

            return true;
        }

        // -------------------------------------------------------------------------
        // NOTIFICATIONS
        // -------------------------------------------------------------------------

        public async Task<List<SenderDBNotifications>>
        GetUnreadNotificationsAsync(int senderId)
        {
            return await _context.SenderDBNotifications
                .Where(n =>
                    n.SenderRegId == senderId &&
                    !n.IsRead)
                .OrderByDescending(n => n.CreatedDate)
                .ToListAsync();
        }

        public async Task MarkAllAsReadAsync(int senderId)
        {
            var notifications =
                await _context.SenderDBNotifications
                .Where(n =>
                    n.SenderRegId == senderId &&
                    !n.IsRead)
                .ToListAsync();

            notifications.ForEach(n =>
                n.IsRead = true);

            await _context.SaveChangesAsync();
        }

        public async Task MarkEachNotificationReadAsync(int notificationId)
        {
            var notification =
                await _context.SenderDBNotifications
                .FirstOrDefaultAsync(n =>
                    n.NotificationId == notificationId);

            if (notification != null)
            {
                notification.IsRead = true;

                await _context.SaveChangesAsync();
            }
        }

        public async Task<IEnumerable<SenderAlternateAddressDto>>
GetAddressesBySenderIdAsync(int senderRegId)
        {
            return await _context.SenderAlternateAddresses
                .Where(x =>
                    x.SenderRegId == senderRegId &&
                    !x.IsDeleted)

                .Select(x => new SenderAlternateAddressDto
                {
                    AltAddressId = x.AltAddressId,
                    SenderRegId = x.SenderRegId,
                    AltName = x.AltName,
                    AltPhoneNumber = x.AltPhoneNumber,
                    AltAddress = x.AltAddress,
                    AltTown = x.AltTown,
                    AltCity = x.AltCity,
                    AltState = x.AltState,
                    AltCountry = x.AltCountry,
                    AltPostalCode = x.AltPostalCode,
                    DeliveryNotes = x.DeliveryNotes
                })
                .ToListAsync();
        }


        public async Task<SenderAlternateAddressDto>
        AddAddressAsync(SenderAlternateAddress address)
        {
            SenderAlternateAddress entity;

            if (address.AltAddressId > 0)
            {
                entity = await _context.SenderAlternateAddresses
                    .FirstOrDefaultAsync(x =>
                        x.AltAddressId == address.AltAddressId &&
                        x.SenderRegId == address.SenderRegId)

                    ?? throw new Exception("Address not found");

                entity.AltName = address.AltName;
                entity.AltPhoneNumber = address.AltPhoneNumber;
                entity.AltAddress = address.AltAddress;
                entity.AltTown = address.AltTown;
                entity.AltCity = address.AltCity;
                entity.AltState = address.AltState;
                entity.AltCountry = address.AltCountry;
                entity.AltPostalCode = address.AltPostalCode;
                entity.DeliveryNotes = address.DeliveryNotes;
            }
            else
            {
                entity = address;

                _context.SenderAlternateAddresses
                    .Add(entity);
            }

            await _context.SaveChangesAsync();

            return new SenderAlternateAddressDto
            {
                AltAddressId = entity.AltAddressId,
                SenderRegId = entity.SenderRegId,
                AltName = entity.AltName,
                AltPhoneNumber = entity.AltPhoneNumber,
                AltAddress = entity.AltAddress,
                AltTown = entity.AltTown,
                AltCity = entity.AltCity,
                AltState = entity.AltState,
                AltCountry = entity.AltCountry,
                AltPostalCode = entity.AltPostalCode,
                DeliveryNotes = entity.DeliveryNotes
            };
        }


        public async Task<bool>
        DeleteAddressAsync(int id)
        {
            var address =
                await _context.SenderAlternateAddresses
                .FirstOrDefaultAsync(x =>
                    x.AltAddressId == id &&
                    !x.IsDeleted);

            if (address == null)
                return false;

            address.IsDeleted = true;

            await _context.SaveChangesAsync();

            return true;
        }


        public async Task<SenderOrderPayment> GetSenderPaymentByGatewayPaymentIdAsync(string paymentId)
        {
            return await _context.SenderOrderPayments
                .FirstOrDefaultAsync(p => p.StripePaymentIntentId == paymentId);
        }

        public async Task<List<SenderOrderLeg>> GetLegsBySenderOrderIdAsync(int senderOrderId)
        {
            return await _context.SenderOrderLegs
                .AsNoTracking()
                .Where(l => l.SenderOrderId == senderOrderId)
                .OrderBy(l => l.LegNumber)
                .ToListAsync();
        }
    

    public async Task<decimal> GetSenderOrderTransportCostAsync(int senderOrderId)
        {
            return await _context.SenderOrderLegs
                .Where(l => l.SenderOrderId == senderOrderId)
                .SumAsync(l => (decimal?)l.LegCost) ?? 0m;
        }


    }
}
