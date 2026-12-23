using mytown.DataAccess.Interfaces;
using mytown.DTOs;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Repositories;
using mytown.Services.Interfaces;
using System.Globalization;
using System.Text.RegularExpressions;

namespace mytown.Services
{
    public class LocalPlanService : ILocalPlanService
    {
        // Single source of truth for the form's options
        private static readonly string[] VehicleTypes = { "Car", "TwoWheeler", "Bus", "Auto" };
        private static readonly int[] RadiusOptions = { 5, 10, 15, 20, 30, 50 };
        private const int MinRadiusKm = 5;
        private const int MaxRadiusKm = 50;
        private const decimal MaxWeightLimitKg = 200m;

        private const int MaxPackagesPerSlot = 2;
       
        private const decimal LocalLegCost = 25m;

        private static readonly Regex PincodeRegex = new(@"^[1-9][0-9]{5}$", RegexOptions.Compiled);
        private static readonly string[] TimeFormats =
        {
            "hh:mm tt", "h:mm tt", "hh:mmtt",          // 09:00 AM
            "hh:mm:ss tt", "h:mm:ss tt",              // 09:00:00 AM
            "HH:mm", "H:mm",                          // 18:00
            "HH:mm:ss", "H:mm:ss"                     // 18:00:00
        };

        // Request statuses that use up a slot place
        private static readonly string[] ActiveRequestStatuses = { "Pending", "Accepted" };

        private readonly ILocalPlanRepository _repo;
      //  private readonly ILocalPlanRepository _repo;
        private readonly IEmailService _emailService;
        private readonly ILogger<LocalPlanService> _logger;

     

        public LocalPlanService(ILocalPlanRepository repo, IEmailService emailService, ILogger<LocalPlanService> logger)
        {
            _repo = repo;
            _emailService = emailService;
            _logger = logger;
        }
        // India time; avoids time-zone-id differences between Windows and Linux hosts
        private static DateTime NowIst => DateTime.UtcNow.AddHours(5.5);
        private static DateTime TodayIst => NowIst.Date;

        // =========================================================
        // PAGE LOAD: options + prefill
        // =========================================================
        public async Task<ServiceResult<LocalPlanFormDataDto>> GetFormDataAsync(int transporterRegId)
        {
            var transporter = await _repo.GetTransporterAsync(transporterRegId);
            if (transporter == null)
                return ServiceResult<LocalPlanFormDataDto>.NotFound("Transporter not found.");

            var form = new LocalPlanFormDataDto
            {
                TransporterRegId = transporterRegId,
                TransporterName = transporter.TransporterName,
                Today = TodayIst.ToString("yyyy-MM-dd"),
                VehicleTypes = VehicleTypes.ToList(),
                RadiusOptions = RadiusOptions.ToList(),
                MinRadiusKm = MinRadiusKm,
                MaxRadiusKm = MaxRadiusKm,
                MaxWeightLimitKg = MaxWeightLimitKg,
                TimeSlots = BuildTimeSlots()
            };

            if (!string.IsNullOrWhiteSpace(transporter.PostalCode) && PincodeRegex.IsMatch(transporter.PostalCode.Trim()))
                form.DefaultPincodes.Add(transporter.PostalCode.Trim());

            // Prefill vehicle from the last local plan, else from the last travel plan
            var lastLocal = await _repo.GetLatestLocalPlanAsync(transporterRegId);
            if (lastLocal != null)
            {
                form.LastVehicleType = lastLocal.VehicleType;
                form.LastVehicleRegistration = lastLocal.VehicleRegistration;
                form.LastVehicleName = lastLocal.VehicleName;
                form.DefaultRadiusKm = lastLocal.DeliveryRadiusKm;
            }
            else
            {
                var lastTravel = await _repo.GetLatestTravelPlanAsync(transporterRegId);
                if (lastTravel != null && VehicleTypes.Contains(lastTravel.VehicleType))
                {
                    form.LastVehicleType = lastTravel.VehicleType;
                    form.LastVehicleRegistration = lastTravel.VehicleRegistration;
                    form.LastVehicleName = lastTravel.VehicleName;
                }
            }

            return ServiceResult<LocalPlanFormDataDto>.Ok(form);
        }

        // =========================================================
        // CREATE: validate everything, save plan + pincode + slots
        // =========================================================
        public async Task<ServiceResult<LocalPlanResponseDto>> CreateAsync(LocalPlanCreateDto dto)
        {
            var transporter = await _repo.GetTransporterAsync(dto.TransporterRegId);
            if (transporter == null)
                return ServiceResult<LocalPlanResponseDto>.NotFound("Transporter not found.");

            // ---- Pincode (one per plan for now) ----
            var pincodes = (dto.Pincodes ?? new List<string>())
                .Select(p => (p ?? "").Trim())
                .Where(p => p.Length > 0)
                .Distinct()
                .ToList();

            if (pincodes.Count == 0)
                return Fail("Add at least one valid serviceable pincode.");

            if (pincodes.Count > 1)
                return Fail("Only one serviceable pincode is allowed per plan.");

            var badPin = pincodes.FirstOrDefault(p => !PincodeRegex.IsMatch(p));
            if (badPin != null)
                return Fail($"Invalid pincode: {badPin}. Enter a 6-digit pincode.");

            // ---- Radius ----
            if (dto.DeliveryRadiusKm < MinRadiusKm || dto.DeliveryRadiusKm > MaxRadiusKm)
                return Fail($"Delivery radius must be between {MinRadiusKm} and {MaxRadiusKm} km.");

            // ---- Vehicle ----
            var vehicleType = VehicleTypes.FirstOrDefault(v => v.Equals(dto.VehicleType?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (vehicleType == null)
                return Fail("Select a valid vehicle type.");

            // ---- Capacity ----
            if (dto.MaxWeightKg <= 0 || dto.MaxWeightKg > MaxWeightLimitKg)
                return Fail($"Maximum weight must be between 0 and {MaxWeightLimitKg} kg.");

            var packageSize = string.IsNullOrWhiteSpace(dto.PackageSize) ? null : dto.PackageSize.Trim();
            if (packageSize != null && packageSize.Length > 50)
                return Fail("Package size can be at most 50 characters.");

            if (dto.NumberOfPackages < 1)
                return Fail("Number of packages must be at least 1.");

            // ---- Dates + time slots ----
            if (dto.Slots == null || dto.Slots.Count == 0)
                return Fail("Select at least one date and time.");

            var slots = new List<TransporterLocalPlanSlot>();
            foreach (var slotDto in dto.Slots)
            {
                var error = ParseSlot(slotDto, out var date, out var from, out var until);
                if (error != null)
                    return Fail(error);

                // overlap with another slot in this same request
                if (slots.Any(s => s.SlotDate == date && s.StartTime < until && from < s.EndTime))
                    return Fail($"Two of your time slots overlap on {FormatDate(date)}.");

                // overlap with a plan this transporter already saved
                if (await _repo.SlotOverlapsSavedPlanAsync(dto.TransporterRegId, date, from, until))
                    return Fail($"You already have a plan that overlaps {FormatDate(date)}, {FormatTime(from)} – {FormatTime(until)}.");

                // transporter is on a travel plan that day
                var travelError = await CheckTravelPlanAsync(dto.TransporterRegId, date);
                if (travelError != null)
                    return Fail(travelError);

                slots.Add(new TransporterLocalPlanSlot { SlotDate = date, StartTime = from, EndTime = until });
            }

            // ---- Save ----
            var plan = new TransporterLocalPlan
            {
                TransporterRegId = dto.TransporterRegId,
                DeliveryRadiusKm = dto.DeliveryRadiusKm,
                BaseLatitude = dto.BaseLatitude,
                BaseLongitude = dto.BaseLongitude,
                VehicleType = vehicleType,
                VehicleRegistration = string.IsNullOrWhiteSpace(dto.VehicleRegistration) ? null : dto.VehicleRegistration.Trim().ToUpperInvariant(),
                VehicleName = string.IsNullOrWhiteSpace(dto.VehicleName) ? null : dto.VehicleName.Trim(),
                MaxWeightKg = dto.MaxWeightKg,
                PackageSize = packageSize,
                NumberOfPackages = dto.NumberOfPackages,
                IsActive = true,
                PlanStatus = "Available",
                CreatedAt = DateTime.UtcNow,
                Pincodes = pincodes.Select(p => new TransporterLocalPlanPincode { Pincode = p }).ToList(),
                Slots = slots
            };

            await _repo.AddPlanAsync(plan);

            return ServiceResult<LocalPlanResponseDto>.Ok(ToDto(plan));
        }

        // =========================================================
        // EDIT AFTER SUBMIT: dates/times + vehicle
        // dto.Slots is the full list after the edit. Unchanged slots keep their row
        // (and SlotId); removed ones are deleted; new/changed ones are added.
        // =========================================================
        public async Task<ServiceResult<LocalPlanResponseDto>> UpdateAsync(int localPlanId, LocalPlanUpdateDto dto)
        {
            var plan = await _repo.GetPlanForUpdateAsync(localPlanId);
            if (plan == null || plan.TransporterRegId != dto.TransporterRegId)
                return ServiceResult<LocalPlanResponseDto>.NotFound("Local plan not found.");

            if (!plan.IsActive || plan.PlanStatus != "Available")
                return Fail($"This plan is {plan.PlanStatus} and can no longer be edited.");

            // ---- Vehicle ----
            var vehicleType = VehicleTypes.FirstOrDefault(v => v.Equals(dto.VehicleType?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (vehicleType == null)
                return Fail("Select a valid vehicle type.");

            // ---- Slots ----
            if (dto.Slots == null || dto.Slots.Count == 0)
                return Fail("Keep at least one date and time.");

            var existing = plan.Slots.ToList();
            var kept = new List<TransporterLocalPlanSlot>();
            var added = new List<TransporterLocalPlanSlot>();

            foreach (var slotDto in dto.Slots)
            {
                // check format + order first; past-date check depends on whether the slot is new
                var error = ParseSlot(slotDto, out var date, out var from, out var until, checkPast: false);
                if (error != null)
                    return Fail(error);

                var unchanged = existing.FirstOrDefault(e =>
                    e.SlotDate == date && e.StartTime == from && e.EndTime == until && !kept.Contains(e));

                // overlap with another slot in this request
                if (kept.Concat(added).Any(s => s.SlotDate == date && s.StartTime < until && from < s.EndTime))
                    return Fail($"Two of your time slots overlap on {FormatDate(date)}.");

                if (unchanged != null)
                {
                    // already saved and not changed: keep it, even if its date has passed
                    kept.Add(unchanged);
                    continue;
                }

                // new or changed slot: must be in the future and must not clash with other plans
                if (IsPast(date, until))
                    return Fail(date < TodayIst
                        ? $"{FormatDate(date)} is in the past."
                        : "Today's time window has already passed.");

                if (await _repo.SlotOverlapsSavedPlanAsync(plan.TransporterRegId, date, from, until, plan.LocalPlanId))
                    return Fail($"You already have another plan that overlaps {FormatDate(date)}, {FormatTime(from)} – {FormatTime(until)}.");

                var travelError = await CheckTravelPlanAsync(plan.TransporterRegId, date);
                if (travelError != null)
                    return Fail(travelError);

                added.Add(new TransporterLocalPlanSlot { SlotDate = date, StartTime = from, EndTime = until });
            }

            // ---- Apply ----
            _repo.RemoveSlots(existing.Except(kept));
            foreach (var slot in added)
                plan.Slots.Add(slot);

            plan.VehicleType = vehicleType;
            plan.VehicleRegistration = string.IsNullOrWhiteSpace(dto.VehicleRegistration) ? null : dto.VehicleRegistration.Trim().ToUpperInvariant();
            plan.VehicleName = string.IsNullOrWhiteSpace(dto.VehicleName) ? null : dto.VehicleName.Trim();
            plan.UpdatedAt = DateTime.UtcNow;

            await _repo.SaveChangesAsync();

            var fresh = await _repo.GetPlanAsync(localPlanId);
            return ServiceResult<LocalPlanResponseDto>.Ok(ToDto(fresh!));
        }

        // =========================================================
        // READ
        // =========================================================
        public async Task<LocalPlanResponseDto?> GetByIdAsync(int localPlanId)
        {
            var plan = await _repo.GetPlanAsync(localPlanId);
            return plan == null ? null : ToDto(plan);
        }

        public async Task<List<LocalPlanResponseDto>> GetByTransporterAsync(int transporterRegId)
        {
            var plans = await _repo.GetByTransporterAsync(transporterRegId);
            return plans.Select(ToDto).ToList();
        }

        // =========================================================
        // HELPERS
        // =========================================================
        private static ServiceResult<LocalPlanResponseDto> Fail(string error) =>
            ServiceResult<LocalPlanResponseDto>.Fail(error);

        private static bool IsPast(DateTime date, TimeSpan until) =>
            date.Date < TodayIst || (date.Date == TodayIst && until <= NowIst.TimeOfDay);

        // null = valid
        private static string? ParseSlot(TimeSlotDto? dto, out DateTime date, out TimeSpan from, out TimeSpan until, bool checkPast = true)
        {
            date = default; from = default; until = default;

            if (dto == null)
                return "Time slot is required.";

            date = dto.SlotDate.Date;
            if (date == default)
                return "Select a date.";

            if (!TryParseTime(dto.StartTime, out from))
                return $"Invalid start time for {FormatDate(date)}.";
            if (!TryParseTime(dto.EndTime, out until))
                return $"Invalid end time for {FormatDate(date)}.";
            if (until <= from)
                return $"End time must be later than start time on {FormatDate(date)}.";

            if (checkPast)
            {
                if (date < TodayIst)
                    return $"{FormatDate(date)} is in the past.";
                if (date == TodayIst && until <= NowIst.TimeOfDay)
                    return "Today's time window has already passed.";
            }

            return null;
        }

        private static bool TryParseTime(string? value, out TimeSpan time)
        {
            time = default;
            if (string.IsNullOrWhiteSpace(value)) return false;

            if (DateTime.TryParseExact(value.Trim().ToUpperInvariant(), TimeFormats,
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            {
                time = dt.TimeOfDay;
                return true;
            }
            return false;
        }

        private static string FormatTime(TimeSpan t) =>
            DateTime.Today.Add(t).ToString("hh:mm tt", CultureInfo.InvariantCulture);

        private static string FormatDate(DateTime d) =>
            d.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);

        private static List<string> BuildTimeSlots()
        {
            // "12:00", "12:30", "01:00" ... "11:30"  (paired with the AM/PM dropdown)
            var slots = new List<string>();
            for (int h = 0; h < 12; h++)
            {
                int display = h == 0 ? 12 : h;
                slots.Add($"{display:00}:00");
                slots.Add($"{display:00}:30");
            }
            return slots;
        }

        private static string VehicleLabel(string type) => type == "TwoWheeler" ? "Two-Wheeler" : type;

        private static LocalPlanResponseDto ToDto(TransporterLocalPlan p)
        {
            var capacityParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(p.PackageSize))
                capacityParts.Add($"{p.PackageSize} cm");
            capacityParts.Add(p.NumberOfPackages == 1 ? "1 package" : $"{p.NumberOfPackages} packages");

            var vehicleParts = new List<string> { VehicleLabel(p.VehicleType) };
            if (!string.IsNullOrWhiteSpace(p.VehicleRegistration)) vehicleParts.Add(p.VehicleRegistration);
            if (!string.IsNullOrWhiteSpace(p.VehicleName)) vehicleParts.Add(p.VehicleName);

            return new LocalPlanResponseDto
            {
                LocalPlanId = p.LocalPlanId,
                TransporterRegId = p.TransporterRegId,
                Pincodes = p.Pincodes.Select(x => x.Pincode).OrderBy(x => x).ToList(),
                DeliveryRadiusKm = p.DeliveryRadiusKm,
                BaseLatitude = p.BaseLatitude,
                BaseLongitude = p.BaseLongitude,
                VehicleType = p.VehicleType,
                VehicleRegistration = p.VehicleRegistration,
                VehicleName = p.VehicleName,
                MaxWeightKg = p.MaxWeightKg,
                PackageSize = p.PackageSize,
                NumberOfPackages = p.NumberOfPackages,
                Slots = p.Slots
                    .OrderBy(s => s.SlotDate).ThenBy(s => s.StartTime)
                    .Select(s => new TimeSlotResponseDto
                    {
                        SlotId = s.SlotId,
                        SlotDate = s.SlotDate.ToString("yyyy-MM-dd"),
                        DisplayDate = FormatDate(s.SlotDate),
                        StartTime = FormatTime(s.StartTime),
                        EndTime = FormatTime(s.EndTime),
                        Display = $"{FormatDate(s.SlotDate)} {FormatTime(s.StartTime)} – {FormatTime(s.EndTime)}"
                    })
                    .ToList(),
                CapacitySummary = $"{p.MaxWeightKg:0.##} KG ({string.Join(", ", capacityParts)})",
                VehicleSummary = string.Join(" • ", vehicleParts),
                PlanStatus = p.PlanStatus,
                IsActive = p.IsActive,
                CreatedAt = p.CreatedAt
            };
        }

        // null = no clash with a travel plan
        private async Task<string?> CheckTravelPlanAsync(int transporterRegId, DateTime date)
        {
            var travel = await _repo.GetTravelPlanOnDateAsync(transporterRegId, date);
            if (travel == null)
                return null;

            return $"You have a travel plan from {travel.StartCity} to {travel.DestinationCity} " +
                   $"({FormatDate(travel.StartDate)} – {FormatDate(travel.ArrivalDate)}), " +
                   $"so you can't add a local plan on {FormatDate(date)}.";
        }


        public async Task<ServiceResult<LocalPlanRequestResponseDto>> CreateMatchRequestAsync(LocalPlanRequestCreateDto dto)
        {
            var pin = (dto.DeliveryPincode ?? "").Trim();
            if (!PincodeRegex.IsMatch(pin))
                return ServiceResult<LocalPlanRequestResponseDto>.Fail("Enter a valid 6-digit delivery pincode.");

            if (dto.PackageWeightKg <= 0)
                return ServiceResult<LocalPlanRequestResponseDto>.Fail("Package weight must be greater than 0.");

            var slot = await _repo.GetSlotWithPlanAsync(dto.SlotId);
            if (slot == null || slot.LocalPlanId != dto.LocalPlanId || slot.LocalPlan == null)
                return ServiceResult<LocalPlanRequestResponseDto>.NotFound("Time slot not found for this plan.");

            var plan = slot.LocalPlan;

            if (!plan.IsActive || plan.PlanStatus != "Available")
                return ServiceResult<LocalPlanRequestResponseDto>.Fail("This plan is no longer available.");

            if (!plan.Pincodes.Any(p => p.Pincode == pin))
                return ServiceResult<LocalPlanRequestResponseDto>.Fail($"This plan doesn't deliver to {pin}.");

            if (dto.PackageWeightKg > plan.MaxWeightKg)
                return ServiceResult<LocalPlanRequestResponseDto>.Fail($"The package is heavier than this plan's limit of {plan.MaxWeightKg:0.##} kg.");

            if (IsPast(slot.SlotDate, slot.EndTime))
                return ServiceResult<LocalPlanRequestResponseDto>.Fail("This time slot has already ended. Pick another match.");

            if (await _repo.HasActiveRequestForStoreOrderAsync(dto.StoreOrderId, ActiveRequestStatuses))
                return ServiceResult<LocalPlanRequestResponseDto>.Fail("This store order already has an active request.");

            var request = new TransporterLocalPlanRequest
            {
                LocalPlanId = plan.LocalPlanId,
                SlotId = slot.SlotId,
                TransporterRegId = plan.TransporterRegId,
                StoreOrderId = dto.StoreOrderId,
               // PackageId = dto.PackageId,
                HubId = dto.HubId,
                DeliveryPincode = pin,
                PackageWeightKg = dto.PackageWeightKg,
                PackageSize = string.IsNullOrWhiteSpace(dto.PackageSize) ? null : dto.PackageSize.Trim(),
                Status = "Pending",
                CreatedAt = DateTime.UtcNow
            };

            var saved = await _repo.AddRequestIfSlotFreeAsync(request, MaxPackagesPerSlot, ActiveRequestStatuses);
            if (!saved)
                return ServiceResult<LocalPlanRequestResponseDto>.Fail($"This time slot already has {MaxPackagesPerSlot} packages. Pick another match.");

            return ServiceResult<LocalPlanRequestResponseDto>.Ok(new LocalPlanRequestResponseDto
            {
                RequestId = request.RequestId,
                LocalPlanId = request.LocalPlanId,
                SlotId = request.SlotId,
                TransporterRegId = request.TransporterRegId,
                TransporterName = plan.TransporterRegister?.TransporterName ?? "",
                StoreOrderId = request.StoreOrderId ?? 0,
               // PackageId = request.PackageId,
                HubId = request.HubId,
                DeliveryPincode = request.DeliveryPincode,
                PackageWeightKg = request.PackageWeightKg,
                PackageSize = request.PackageSize,
                SlotDisplay = $"{FormatDate(slot.SlotDate)} {FormatTime(slot.StartTime)} – {FormatTime(slot.EndTime)}",
                Status = request.Status,
                CreatedAt = request.CreatedAt
            });
        }

        // ILocalPlanService: Task<ServiceResult<LocalPlanRequestResponseDto>?> AutoMatchAfterVerificationAsync(int storeOrderId, int hubId, int stage);

        public async Task<ServiceResult<LocalPlanRequestResponseDto>?> AutoMatchAfterVerificationAsync(
            int storeOrderId, int hubId, int stage)
        {
            var legs = await _repo.GetLegsForStoreOrderAsync(storeOrderId);
            var last = legs.Where(l => l.LegType != "Local").OrderBy(l => l.LegNumber).LastOrDefault();

            // only when this verification was at the LAST hub of an order that ends at a hub
            if (last == null || last.IsFinalLeg || last.LegNumber != stage)
                return null;

            return await CheckLocalDeliveryAsync(storeOrderId, hubId);
        }

        public async Task<ServiceResult<LocalPlanRequestResponseDto>> CheckLocalDeliveryAsync(int storeOrderId, int hubId)
        {
            // ---- 1. the order must be at its LAST hub, verified ----
            var legs = await _repo.GetLegsForStoreOrderAsync(storeOrderId);
            var travelLegs = legs.Where(l => l.LegType != "Local").OrderBy(l => l.LegNumber).ToList();

            if (travelLegs.Count == 0)
                return ServiceResult<LocalPlanRequestResponseDto>.NotFound("No transport legs found for this order.");

            var last = travelLegs.Last();

            if (last.IsFinalLeg)
                return FailRequest("This order is delivered by its transporter directly. Local delivery does not apply.");

            if (last.LegStatus != "Delivered")
                return FailRequest("The package has not reached the last hub yet.");

            var hubPin = (await _repo.GetHubPinAsync(hubId))?.Trim();
            if (string.IsNullOrWhiteSpace(hubPin) || hubPin != last.ToPin.Trim())
                return FailRequest("This package is not at your hub.");

            var hubStatus = await _repo.GetHubStatusForStageAsync(storeOrderId, last.LegNumber);
            if (hubStatus != "Package Reached Hub")
                return FailRequest("Verify the package at your hub first.");

            // ---- 2. already matched? return it (pressing the button again is safe, and sends no email) ----
            var existing = await _repo.GetActiveRequestForStoreOrderAsync(storeOrderId, ActiveRequestStatuses);
            if (existing != null && existing.Slot != null)
                return ServiceResult<LocalPlanRequestResponseDto>.Ok(
                    ToRequestResponse(existing, existing.Slot, existing.TransporterRegister?.TransporterName ?? ""));

            // ---- 3. package details ----
            var pin = last.ToPin.Trim();
            var weight = await _repo.GetStoreOrderWeightAsync(storeOrderId);
            if (weight <= 0)
                return FailRequest("Package weight is not available for this order.");

            // ---- 4. find the earliest match and try to take it ----
            var matches = await _repo.FindMatchesAsync(
                pin, weight, TodayIst, NowIst.TimeOfDay, MaxPackagesPerSlot, ActiveRequestStatuses, take: 5);

            if (matches.Count == 0)
                return FailRequest("No local plan is available yet. Please check again after some time.");

            foreach (var m in matches)
            {
                var request = new TransporterLocalPlanRequest
                {
                    LocalPlanId = m.LocalPlanId,
                    SlotId = m.SlotId,
                    TransporterRegId = m.TransporterRegId,
                    StoreOrderId = storeOrderId,
                    HubId = hubId,
                    DeliveryPincode = pin,
                    PackageWeightKg = weight,
                    PackageSize = null,
                    Status = "Pending",
                    CreatedAt = DateTime.UtcNow
                };

                var leg = new OrderTransportLeg
                {
                    ShippingDetailId = last.ShippingDetailId,
                    OrderId = last.OrderId,
                    StoreOrderId = storeOrderId,
                    LegNumber = last.LegNumber + 1,
                    IsFinalLeg = true,
                    LegType = "Local",
                    TransporterPlanId = null,
                    TransporterRegId = m.TransporterRegId,
                    LocalPlanId = m.LocalPlanId,
                    LocalSlotId = m.SlotId,
                    FromPin = pin,
                    ToPin = pin,
                    PlannedStart = m.SlotDate.Date.Add(m.StartTime),
                    PlannedArrival = m.SlotDate.Date.Add(m.EndTime),
                    LegStatus = "Assigned",
                    HubStatus = "New order",
                    LegCost = LocalLegCost
                };

                bool saved;
                try
                {
                    saved = await _repo.AddRequestAndLegIfSlotFreeAsync(request, leg, MaxPackagesPerSlot, ActiveRequestStatuses);
                }
                catch (Microsoft.EntityFrameworkCore.DbUpdateException)
                {
                    // another press of the button created the leg first: return that one
                    var again = await _repo.GetActiveRequestForStoreOrderAsync(storeOrderId, ActiveRequestStatuses);
                    if (again != null && again.Slot != null)
                        return ServiceResult<LocalPlanRequestResponseDto>.Ok(
                            ToRequestResponse(again, again.Slot, again.TransporterRegister?.TransporterName ?? ""));
                    throw;
                }

                if (!saved)
                    continue;   // that slot just filled up: try the next match

                var slotForResponse = new TransporterLocalPlanSlot
                {
                    SlotId = m.SlotId,
                    SlotDate = m.SlotDate,
                    StartTime = m.StartTime,
                    EndTime = m.EndTime
                };

                var response = ToRequestResponse(request, slotForResponse, m.TransporterName);
               // response.IsNewMatch = true;

                // the match is saved; the email must never undo it
                bool emailed = await NotifyLocalTransporterAsync(hubId, storeOrderId, m.TransporterRegId, weight);
               // response.EmailStatus = emailed ? "Sent" : "Not sent";

                return ServiceResult<LocalPlanRequestResponseDto>.Ok(response);
            }

            return FailRequest("No local plan is available yet. Please check again after some time.");
        }
        private static ServiceResult<LocalPlanRequestResponseDto> FailRequest(string error) =>
    ServiceResult<LocalPlanRequestResponseDto>.Fail(error);
        private static LocalPlanRequestResponseDto ToRequestResponse(
            TransporterLocalPlanRequest r, TransporterLocalPlanSlot slot, string transporterName) => new()
            {
                RequestId = r.RequestId,
                LocalPlanId = r.LocalPlanId,
                SlotId = r.SlotId,
                TransporterRegId = r.TransporterRegId,
                TransporterName = transporterName,
                StoreOrderId = r.StoreOrderId ?? 0,
                HubId = r.HubId,
                DeliveryPincode = r.DeliveryPincode,
                PackageWeightKg = r.PackageWeightKg,
                PackageSize = r.PackageSize,
                SlotDisplay = $"{FormatDate(slot.SlotDate)} {FormatTime(slot.StartTime)} – {FormatTime(slot.EndTime)}",
                Status = r.Status,
                CreatedAt = r.CreatedAt
            };

        // "Package Ready for Pickup at Hub" email + in-app notification for the local transporter.
        // Returns true when the email was sent. Never throws.
        private async Task<bool> NotifyLocalTransporterAsync(int hubId, int storeOrderId, int transporterRegId, decimal weightKg)
        {
            try
            {
                var contact = await _repo.GetTransporterContactAsync(transporterRegId);
                var hub = await _repo.GetHubLoginInfoAsync(hubId);

                if (contact == null || string.IsNullOrWhiteSpace(contact.Email) || hub == null)
                {
                    _logger.LogWarning("Local match: email not sent for store order {Id}. Transporter or hub details missing.", storeOrderId);
                    return false;
                }

                await _emailService.SendTransporterHubEmailAsync(
                    contact.Email,
                    string.IsNullOrWhiteSpace(contact.Name) ? "Transporter" : contact.Name,
                    $"{weightKg:0.##} kg",
                    hub);

                try
                {
                    await _repo.AddTransporterNotificationAsync(new TransporterDBNotifications
                    {
                        TransporterRegId = transporterRegId,
                        Title = "Package Ready at Hub",
                        Message = $"Order #{storeOrderId} package is at {hub.HubName} and is ready for local delivery pickup."
                    });
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Local match: email sent but notification failed for transporter {Id}", transporterRegId);
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Local match: failed to email transporter {Id} for store order {StoreOrderId}", transporterRegId, storeOrderId);
                return false;
            }
        }

        public async Task<List<LocalDeliveryItemDto>> GetLocalDeliveriesAsync(int transporterRegId)
        {
            var rows = await _repo.GetLocalDeliveriesAsync(transporterRegId);

            return rows.Select(r => new LocalDeliveryItemDto
            {
                LocalRequestId = r.LocalRequestId,
                StoreOrderId = r.StoreOrderId,
                Status = r.LegStatus,
                HandedOverByHub = r.HubStatus == "Handed over" || r.HubName == null,
                SlotDisplay = $"{FormatDate(r.SlotDate)} {FormatTime(r.StartTime)} – {FormatTime(r.EndTime)}",
                PackageWeightKg = r.PackageWeightKg,
                DeliveryPincode = r.DeliveryPincode,
                DeliveryAddress = r.DeliveryAddress ?? "",
                PickupHubName = r.HubName ?? "",
                PickupHubAddress = string.Join(", ",
                    new[] { r.HubAddressLine, r.HubTown, r.HubCity, r.HubPin }.Where(x => !string.IsNullOrWhiteSpace(x))),
                LegCost = r.LegCost,
                IsPaid = r.IsPaid
            }).ToList();
        }

        public async Task<ServiceResult<LocalDeliveryUpdateResultDto>> UpdateLocalDeliveryStatusAsync(LocalDeliveryStatusDto dto)
        {
            var allowed = new[] { "PickedUp", "InTransit", "Delivered" };
            if (!allowed.Contains(dto.NewStatus))
                return ServiceResult<LocalDeliveryUpdateResultDto>.Fail("Status must be PickedUp, InTransit or Delivered.");

            var leg = await _repo.GetLocalLegForUpdateAsync(dto.LocalRequestId, dto.TransporterRegId);
            if (leg == null)
                return ServiceResult<LocalDeliveryUpdateResultDto>.NotFound("Local delivery not found.");

            // forward-only
            var next = new Dictionary<string, string>
    {
        { "Assigned", "PickedUp" },
        { "PickedUp", "InTransit" },
        { "InTransit", "Delivered" }
    };

            if (!next.TryGetValue(leg.LegStatus, out var expected) || expected != dto.NewStatus)
                return ServiceResult<LocalDeliveryUpdateResultDto>.Fail(
                    "Status update failed. Allowed flow: Assigned → PickedUp → InTransit → Delivered.");

            // the hub must have handed the package over first (hub status is saved on this local leg)
            // if (dto.NewStatus == "PickedUp" && leg.HubStatus != "Handed over")
            // now: leg 1 is a same-pincode order (picked up at the store), so no hub handover is needed
            if (dto.NewStatus == "PickedUp" && leg.LegNumber > 1 && leg.HubStatus != "Handed over")
                return ServiceResult<LocalDeliveryUpdateResultDto>.Fail("The hub has not handed over the package yet.");

            var shipping = await _repo.GetShippingForUpdateAsync(leg.ShippingDetailId);

            leg.LegStatus = dto.NewStatus;

            bool isFinal = dto.NewStatus == "Delivered" && leg.IsFinalLeg;

            if (dto.NewStatus == "Delivered")
            {
                leg.DeliveredAt = DateTime.UtcNow;

                // the local leg is the final stretch: the shopper sees every status (PickedUp, InTransit, Delivered)
                if (shipping != null && leg.IsFinalLeg)
                {
                    shipping.ShippingStatus = dto.NewStatus;

                    if (dto.NewStatus == "Delivered")
                        shipping.DeliveredDate = DateTime.UtcNow;
                }
            }

            // notifications (saved in the same SaveChanges)
            ShopperDBNotifications? shopperNote = null;
            var shopperInfo = await _repo.GetOrderShopperInfoAsync(leg.OrderId);
            if (shopperInfo != null && !shopperInfo.IsGuestOrder && shopperInfo.ShopperRegId.HasValue)
            {
                shopperNote = new ShopperDBNotifications
                {
                    ShopperRegId = shopperInfo.ShopperRegId.Value,
                    Title = "Delivery Update",
                    Message = dto.NewStatus == "Delivered"
                        ? $"Your order #{leg.StoreOrderId} has been delivered."
                        : $"Your order #{leg.StoreOrderId} is now: {dto.NewStatus}.",
                    IsRead = false,
                    CreatedDate = DateTime.UtcNow
                };
            }

            var transporterNote = new TransporterDBNotifications
            {
                TransporterRegId = dto.TransporterRegId,
                Title = "Delivery Status Updated",
                Message = $"Local delivery for order #{leg.StoreOrderId} changed to {dto.NewStatus}.",
                IsRead = false,
                CreatedDate = DateTime.UtcNow
            };

            _repo.QueueNotifications(shopperNote, transporterNote);
            await _repo.SaveChangesAsync();

            return ServiceResult<LocalDeliveryUpdateResultDto>.Ok(new LocalDeliveryUpdateResultDto
            {
                StoreOrderId = leg.StoreOrderId,
                Status = leg.LegStatus,
                IsFinalDelivery = isFinal
            });
        }

        public async Task<ServiceResult<LocalPlanDeactivateResultDto>> DeactivateAsync(int localPlanId, LocalPlanDeactivateDto dto)
        {
            var plan = await _repo.GetPlanForUpdateAsync(localPlanId);
            if (plan == null || plan.TransporterRegId != dto.TransporterRegId)
                return ServiceResult<LocalPlanDeactivateResultDto>.NotFound("Local plan not found.");

            if (!plan.IsActive)
                return ServiceResult<LocalPlanDeactivateResultDto>.Fail("This plan is already deactivated.");

            if (dto.Month.HasValue != dto.Year.HasValue)
                return ServiceResult<LocalPlanDeactivateResultDto>.Fail("Send both month and year, or neither.");

            var now = NowIst;

            // upcoming dates (optionally only one month)
            var candidates = plan.Slots
                .Where(s => s.SlotDate.Date.Add(s.EndTime) > now
                         && (!dto.Month.HasValue || (s.SlotDate.Month == dto.Month && s.SlotDate.Year == dto.Year)))
                .OrderBy(s => s.SlotDate).ThenBy(s => s.StartTime)
                .ToList();

            if (candidates.Count == 0)
                return ServiceResult<LocalPlanDeactivateResultDto>.Fail("There are no upcoming dates to deactivate.");

            var counts = await _repo.GetActiveRequestCountsBySlotAsync(plan.LocalPlanId, ActiveRequestStatuses);

            var blocked = candidates.Where(s => counts.ContainsKey(s.SlotId)).ToList();
            var toRemove = candidates.Where(s => !counts.ContainsKey(s.SlotId)).ToList();

            if (toRemove.Count > 0)
            {
                await _repo.RemoveInactiveRequestsForSlotsAsync(toRemove.Select(s => s.SlotId), ActiveRequestStatuses);
                _repo.RemoveSlots(toRemove);
            }

            // nothing upcoming left (blocked dates still count as upcoming): the whole plan goes inactive
            bool anyUpcomingLeft = plan.Slots.Any(s =>
                !toRemove.Contains(s) && s.SlotDate.Date.Add(s.EndTime) > now);

            if (!anyUpcomingLeft)
            {
                plan.IsActive = false;
                plan.PlanStatus = "Cancelled";
            }

            if (toRemove.Count > 0 || !anyUpcomingLeft)
            {
                plan.UpdatedAt = DateTime.UtcNow;
                await _repo.SaveChangesAsync();
            }

            var result = new LocalPlanDeactivateResultDto
            {
                LocalPlanId = plan.LocalPlanId,
                DeactivatedDates = toRemove.Select(s => FormatDate(s.SlotDate)).ToList(),
                BlockedDates = blocked.Select(s => new BlockedSlotDto
                {
                    SlotId = s.SlotId,
                    SlotDate = s.SlotDate.ToString("yyyy-MM-dd"),
                    Display = $"{FormatDate(s.SlotDate)} {FormatTime(s.StartTime)} – {FormatTime(s.EndTime)}",
                    AssignedPackages = counts[s.SlotId]
                }).ToList(),
                PlanDeactivated = !anyUpcomingLeft
            };

            result.Message =
                toRemove.Count == 0 ? "No date could be deactivated: all of them have packages assigned." :
                blocked.Count == 0 ? (result.PlanDeactivated ? "The plan is deactivated." : "The selected dates are deactivated.") :
                $"{toRemove.Count} date(s) deactivated. {blocked.Count} date(s) could not be deactivated because packages are assigned.";

            return ServiceResult<LocalPlanDeactivateResultDto>.Ok(result);
        }


    }
}