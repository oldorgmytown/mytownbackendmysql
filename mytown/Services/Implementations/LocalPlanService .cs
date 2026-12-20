using mytown.DataAccess.Interfaces;
using mytown.DTOs;
using mytown.Models;
using mytown.Services.Interfaces;
using System.Globalization;
using System.Text.RegularExpressions;

namespace mytown.Services.Implementations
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
        private static readonly string[] TimeFormats = { "hh:mm tt", "h:mm tt", "hh:mmtt", "HH:mm", "H:mm" };

        private readonly ILocalPlanRepository _repo;

        public LocalPlanService(ILocalPlanRepository repo)
        {
            _repo = repo;
        }

        // India time; avoids time-zone-id differences between Windows and Linux hosts
        private static DateTime TodayIst => DateTime.UtcNow.AddHours(5.5).Date;

        // =========================================================
        // FORM DATA (options + prefill)
        // =========================================================
        public async Task<ServiceResult<LocalPlanFormDataDto>> GetFormDataAsync(int transporterRegId)
        {
            var transporter = await _repo.GetTransporterAsync(transporterRegId);
            if (transporter == null)
                return ServiceResult<LocalPlanFormDataDto>.Fail("Transporter not found.");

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
        // CREATE
        // =========================================================
        public async Task<ServiceResult<LocalPlanResponseDto>> CreateAsync(LocalPlanCreateDto dto)
        {
            var transporter = await _repo.GetTransporterAsync(dto.TransporterRegId);
            if (transporter == null)
                return ServiceResult<LocalPlanResponseDto>.Fail("Transporter not found.");

            // ---- Date ----
            var planDate = dto.PlanDate.Date;
            if (planDate < TodayIst)
                return ServiceResult<LocalPlanResponseDto>.Fail("Plan date cannot be in the past.");

            // ---- Times ----
            if (!TryParseTime(dto.AvailableFrom, out var from))
                return ServiceResult<LocalPlanResponseDto>.Fail("Invalid 'Available From' time.");
            if (!TryParseTime(dto.AvailableUntil, out var until))
                return ServiceResult<LocalPlanResponseDto>.Fail("Invalid 'Available Until' time.");
            if (until <= from)
                return ServiceResult<LocalPlanResponseDto>.Fail("'Available Until' must be later than 'Available From'.");

            // Today: the window must not already be over
            if (planDate == TodayIst && until <= DateTime.UtcNow.AddHours(5.5).TimeOfDay)
                return ServiceResult<LocalPlanResponseDto>.Fail("This time window has already passed today.");

            // ---- Pincodes ----
            var pincodes = (dto.Pincodes ?? new List<string>())
                .Select(p => (p ?? "").Trim())
                .Where(p => p.Length > 0)
                .Distinct()
                .ToList();

            if (pincodes.Count == 0)
                return ServiceResult<LocalPlanResponseDto>.Fail("Add at least one valid serviceable pincode.");

            var badPin = pincodes.FirstOrDefault(p => !PincodeRegex.IsMatch(p));
            if (badPin != null)
                return ServiceResult<LocalPlanResponseDto>.Fail($"Invalid pincode: {badPin}. Enter a 6-digit pincode.");

            // ---- Radius ----
            if (dto.DeliveryRadiusKm < MinRadiusKm || dto.DeliveryRadiusKm > MaxRadiusKm)
                return ServiceResult<LocalPlanResponseDto>.Fail($"Delivery radius must be between {MinRadiusKm} and {MaxRadiusKm} km.");

            // ---- Vehicle ----
            var vehicleType = VehicleTypes.FirstOrDefault(v => v.Equals(dto.VehicleType?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (vehicleType == null)
                return ServiceResult<LocalPlanResponseDto>.Fail("Select a valid vehicle type.");

            // ---- Capacity ----
            if (dto.MaxWeightKg <= 0 || dto.MaxWeightKg > MaxWeightLimitKg)
                return ServiceResult<LocalPlanResponseDto>.Fail($"Maximum weight must be between 0 and {MaxWeightLimitKg} kg.");

            var packageSize = string.IsNullOrWhiteSpace(dto.PackageSize) ? null : dto.PackageSize.Trim();
            if (packageSize != null && packageSize.Length > 50)
                return ServiceResult<LocalPlanResponseDto>.Fail("Package size can be at most 50 characters.");

            if (dto.NumberOfPackages < 1)
                return ServiceResult<LocalPlanResponseDto>.Fail("Number of packages must be at least 1.");

            // ---- Overlap with an existing plan on the same day ----
            if (await _repo.HasOverlappingPlanAsync(dto.TransporterRegId, planDate, from, until))
                return ServiceResult<LocalPlanResponseDto>.Fail("You already have a local plan that overlaps this date and time.");

            // ---- Save ----
            var plan = new TransporterLocalPlan
            {
                TransporterRegId = dto.TransporterRegId,
                PlanDate = planDate,
                AvailableFrom = from,
                AvailableUntil = until,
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
                Pincodes = pincodes.Select(p => new TransporterLocalPlanPincode { Pincode = p }).ToList()
            };

            await _repo.AddAsync(plan);

            return ServiceResult<LocalPlanResponseDto>.Ok(ToDto(plan));
        }

        // =========================================================
        // READ
        // =========================================================
        public async Task<LocalPlanResponseDto?> GetByIdAsync(int localPlanId)
        {
            var plan = await _repo.GetByIdAsync(localPlanId);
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

        private static LocalPlanResponseDto ToDto(TransporterLocalPlan p) => new()
        {
            LocalPlanId = p.LocalPlanId,
            TransporterRegId = p.TransporterRegId,
            PlanDate = p.PlanDate.ToString("yyyy-MM-dd"),
            AvailableFrom = FormatTime(p.AvailableFrom),
            AvailableUntil = FormatTime(p.AvailableUntil),
            Pincodes = p.Pincodes.Select(x => x.Pincode).ToList(),
            DeliveryRadiusKm = p.DeliveryRadiusKm,
            BaseLatitude = p.BaseLatitude,
            BaseLongitude = p.BaseLongitude,
            VehicleType = p.VehicleType,
            VehicleRegistration = p.VehicleRegistration,
            VehicleName = p.VehicleName,
            MaxWeightKg = p.MaxWeightKg,
            PackageSize = p.PackageSize,
            NumberOfPackages = p.NumberOfPackages,
            PlanStatus = p.PlanStatus,
            IsActive = p.IsActive,
            CreatedAt = p.CreatedAt
        };
    }
}
// need latets from QA-- now-- again