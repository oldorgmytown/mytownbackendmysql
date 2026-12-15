using mytown.DataAccess.Interfaces;
using mytown.DTOs;
using mytown.Models;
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

        private static readonly Regex PincodeRegex = new(@"^[1-9][0-9]{5}$", RegexOptions.Compiled);
        //  private static readonly string[] TimeFormats = { "hh:mm tt", "h:mm tt", "hh:mmtt", "HH:mm", "H:mm" };

        private static readonly string[] TimeFormats =
{
    "hh:mm tt", "h:mm tt", "hh:mmtt",          // 09:00 AM
    "hh:mm:ss tt", "h:mm:ss tt",              // 09:00:00 AM
    "HH:mm", "H:mm",                          // 18:00
    "HH:mm:ss", "H:mm:ss"                     // 18:00:00  ← what your frontend sends
};

        private readonly ILocalPlanRepository _repo;

        public LocalPlanService(ILocalPlanRepository repo)
        {
            _repo = repo;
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
        // "Submit Delivery Plan": validate everything, save plan + pincodes + slots
        // =========================================================
        public async Task<ServiceResult<LocalPlanResponseDto>> CreateAsync(LocalPlanCreateDto dto)
        {
            var transporter = await _repo.GetTransporterAsync(dto.TransporterRegId);
            if (transporter == null)
                return ServiceResult<LocalPlanResponseDto>.NotFound("Transporter not found.");

            // ---- Pincodes ----
            var pincodes = (dto.Pincodes ?? new List<string>())
                .Select(p => (p ?? "").Trim())
                .Where(p => p.Length > 0)
                .Distinct()
                .ToList();

            if (pincodes.Count == 0)
                return Fail("Add at least one valid serviceable pincode.");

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
        // dto.Slots is the full list after the edit. Slots that are unchanged keep their row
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

        // null = valid
        private static bool IsPast(DateTime date, TimeSpan until) =>
            date.Date < TodayIst || (date.Date == TodayIst && until <= NowIst.TimeOfDay);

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
    }
}