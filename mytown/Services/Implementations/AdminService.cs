using mytown.DataAccess.Interfaces;
using mytown.DataAccess.Repositories;
//using mytown.DTOs;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Services.Interfaces;
using MyTown.Models;
using System.Globalization;

namespace mytown.Services.Implementations
{
    public class AdminService : IAdminService
    {
        private readonly IAdminRepository _adminRepo;
        private readonly IEmailService _emailService;

        public AdminService(IAdminRepository adminRepo, IEmailService emailService)
        {
            _adminRepo = adminRepo;
            _emailService = emailService;
        }

        public async Task<(IEnumerable<object> Records, int TotalRecords)>
            GetBusinessRegistersPaginatedAsync(int page, int pageSize, string? search)
        {
            return await _adminRepo.GetBusinessRegistersPaginatedAsync(page, pageSize, search);
        }

        public async Task<(IEnumerable<object> Records, int TotalRecords)>
            GetBusinessesstoresByStatusPaginatedAsync(string status, int page, int pageSize, string? search)
        {
            return await _adminRepo.GetBusinessesstoresByStatusPaginatedAsync(status, page, pageSize, search);
        }

        public async Task<(IEnumerable<object> Records, int TotalRecords)>
    GetBusinessesservicesByStatusPaginatedAsync(
        string status,
        string? searchTerm,
        int page,
        int pageSize)
        {
            return await _adminRepo
                .GetBusinessesservicesByStatusPaginated(
                    status,
                    searchTerm,
                    page,
                    pageSize);
        }

        public async Task<object> BusinessprofilestatuscountsAsync()
        {
            return await _adminRepo.Businessprofilestatuscounts();
        }

        public async Task<bool> UpdateProfileStatusbyAdminAsync(int busRegId, string status, string? comment)
        {
            return await _adminRepo.UpdateProfileStatusbyAdminAsync(busRegId, status, comment);
        }

        public async Task<object> GetDashboardCountsAsync()
        {
            return await _adminRepo.GetDashboardCountsAsync();
        }

        public async Task<(int uniqueTowns, int uniqueCities, int uniqueStates, int uniqueCountries)>
            GetUniqueCountsAsync()
        {
            return await _adminRepo.GetUniqueCountsAsync();
        }

        public async Task<int> GetBusinessRegisterCountAsync()
        {
            return await _adminRepo.GetBusinessRegisterCountAsync();
        }

        public async Task<int> GetShoppersRegisterCountAsync()
        {
            return await _adminRepo.GetShoppersRegisterCountAsync();
        }

        public async Task<int> GetCourierRegisterCountAsync()
        {
            return await _adminRepo.GetCourierserviceCountAsync();
        }

        public Task<(List<ShopperRegister>, int)>
    GetShoppersByStatusAsync(string status, int page, int pageSize, string? search)
        {
            return _adminRepo.GetShoppersByStatusAsync(status, page, pageSize, search);

        }

      
        // get shopper stats on admin panel
        public async Task<ShopperStatsDto> GetActiveShopperStatsAsync()
        {
            return await _adminRepo.GetActiveShopperStatsAsync();
        }

        public async Task<bool> UpdateShopperStatusByAdminAsync(int shopperId, string status)
        {
            var updated = await _adminRepo.UpdateShopperStatusAsync(shopperId, status);

            if (!updated)
                return false;

            var shopper = await _adminRepo.GetShopperByIdAsync(shopperId);

            if (shopper == null)
                return false;

            if (status.ToLower() == "active")
            {
                await _emailService.SendShopperReactivationEmailAsync(
                    shopper.Email,
                    shopper.Username
                );
            }

            return true;
        }
        public async Task<bool> DeactivateShopperAsync(int shopperRegId)
        {
            var shopper = await _adminRepo.GetShopperByIdAsync(shopperRegId);

            if (shopper == null)
                return false;

            var result = await _adminRepo.DeactivateShopperAsync(shopperRegId);

            if (result)
            {
                await _emailService.SendShopperDeactivationEmailAsync(
                    shopper.Email,
                    shopper.Username
                );
            }

            return result;
        }

        public async Task<(IEnumerable<object> Records, int TotalRecords)>
  GetCourierRegistersPaginatedAsync(int page, int pageSize, string? search)
        {
            return await _adminRepo.GetCourierRegistersPaginatedAsync(page, pageSize, search);
        }

        public async Task<(IEnumerable<object> Records, int TotalRecords)>
    GetTransporterRegistersPaginatedAsync(int page, int pageSize, string? search)
        {
            return await _adminRepo.GetTransporterRegistersPaginatedAsync(page, pageSize, search);
        }
        public async Task<IEnumerable<object>> GetLocationsWithCompletedStoresAsync()
        {
            return await _adminRepo.GetLocationsWithCompletedStoresAsync();
        }

        public async Task<List<LocationStoresDto>>
        GetLocationsWithCompletedStores_DapperAsync()
        {
            return await _adminRepo
                .GetLocationsWithCompletedStores_DapperAsync();
        }

        public async Task<List<LocationStoresDto>>
            GetLocationsWithCompletedStores_EFAsync()
        {
            return await _adminRepo
                .GetLocationsWithCompletedStores_EFAsync();
        }

        public async Task TestConnectionAsync()
        {
            await _adminRepo.TestConnectionAsync();
        }


        //courier tab
        public async Task<List<AdminCouriertabDto>> GetCouriersAsync()
        {
            var couriers = await _adminRepo.GetAllCouriersAsync();

            return couriers.Select(c => new AdminCouriertabDto
            {
                CourierId = c.CourierId,
                CourierServiceName = c.CourierServiceName,
                CourierWebsiteName = c.CourierWebsiteName,
                CourierEmail = c.CourierEmail,
                CourierPhone = c.CourierPhone
            }).ToList();
        }

        public async Task<AdminLocationCourierSummaryDto> GetLocationCourierSummaryAsync()
        {
            var summary = await _adminRepo.GetCourierLocationSummaryAsync();

            return new AdminLocationCourierSummaryDto
            {
                TotalCouriers = summary.TotalCouriers,
                TotalCountries = summary.TotalCountries,
                TotalStates = summary.TotalStates,
                TotalCities = summary.TotalCities,
                TotalTowns = summary.TotalTowns
            };
        }

        public async Task<List<BranchBasicDto>> GetBasicBranchesAsync(int courierId)
        {
            if (courierId <= 0)
            {
                throw new ArgumentException("Invalid courierId");
            }

            var branches = await _adminRepo.GetBasicBranches(courierId);

            return branches ?? new List<BranchBasicDto>();
        }

        // branches 

        public async Task<CourierBranchDto> GetBranchAsync(int branchId)
        {
            return await _adminRepo.GetBranchAsync(branchId);
        }

        public async Task<(IEnumerable<object> Records, int TotalRecords)>
GetSenderRegistersPaginatedAsync(
    int page,
    int pageSize,
    string? search)
        {
            return await _adminRepo
                .GetSenderRegistersPaginatedAsync(
                    page,
                    pageSize,
                    search);
        }

        public async Task<bool> UpdateServiceProfileStatusByAdminAsync(
    int busRegId,
    string status,
    string? comments = null)
        {
            return await _adminRepo
                .UpdateServiceProfileStatusByAdminAsync(
                    busRegId,
                    status,
                    comments);
        }

        // Orders tab — full combined order details by store order code
        public async Task<OrderFullDetailsDto?> GetOrderFullDetailsByStoreOrderCodeAsync(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return null;

            var digits = new string(code.Where(char.IsDigit).ToArray());

            if (!int.TryParse(digits, out int storeOrderId))
                return null;

            return await _adminRepo.GetOrderFullDetailsByStoreOrderIdAsync(storeOrderId);
        }

        // Orders tab — summary counts for dashboard cards
        public async Task<OrdersSummaryCountsDto> GetOrdersSummaryCountsAsync()
        {
            return await _adminRepo.GetOrdersSummaryCountsAsync();
        }
        public async Task<BusinessLocationCountsDto> GetBusinessLocationCountsAsync()
{
    return await _adminRepo.GetBusinessLocationCountsAsync();
}

        // Orders tab — full order list, paginated
        public async Task<(List<OrderFullDetailsDto> Records, int TotalRecords)>
            GetAllOrdersFullDetailsPaginatedAsync(int page, int pageSize, string? status, string? search)
        {
            return await _adminRepo.GetAllOrdersFullDetailsPaginatedAsync(page, pageSize, status, search);
        }

        //payouts
        public async Task<AdminPayoutsSummaryDto> GetAdminSummaryAsync(int month, int year)
        {
            return await _adminRepo.GetAdminSummaryAsync(month, year);
        }

        public async Task<PagedResultDto<AdminOrderRowDto>> GetAdminOrderDetailsAsync(
    int month, int year, int? storeOrderId, int? orderId, string? shippingStatus,
    int pageNumber, int pageSize)
        {
            return await _adminRepo.GetAdminOrderDetailsAsync(
                month, year, storeOrderId, orderId, shippingStatus, pageNumber, pageSize);
        }

        public async Task<AdminOrderDetailDto?> GetAdminOrderDetailAsync(int storeOrderId)
        {
            return await _adminRepo.GetAdminOrderDetailAsync(storeOrderId);
        }

        public async Task<PagedResultDto<AdminSenderOrderRowDto>> GetAdminSenderOrdersAsync(
    int month, int year, int? senderOrderId, DateTime? pickupDate, string? deliveryStatus,
    int pageNumber, int pageSize)
        {
            return await _adminRepo.GetAdminSenderOrdersAsync(
                month, year, senderOrderId, pickupDate, deliveryStatus, pageNumber, pageSize);
        }

        public async Task<AdminSenderOrderDetailDto?> GetAdminSenderOrderDetailAsync(int senderOrderId)
        {
            return await _adminRepo.GetAdminSenderOrderDetailAsync(senderOrderId);
        }

        public async Task<List<AdminServiceEnquiryDto>> GetAllServiceEnquiriesAsync()
        {
            return await _adminRepo.GetAllServiceEnquiriesAsync();
        }

       
        public async Task<TransporterLocalPlanPageDto> GetLocalPlansAsync(int? transporterRegId, string? planStatus, int page, int pageSize)
        {
            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 50 : Math.Min(pageSize, 200);

            var (items, total) = await _adminRepo.GetLocalPlansAsync(
                transporterRegId, planStatus, page, pageSize, new[] { "Pending", "Assigned" });

            return new TransporterLocalPlanPageDto
            {
                Page = page,
                PageSize = pageSize,
                TotalCount = total,
                Items = items
            };
        }


        //public async Task<ServiceResult<AdminLocalPlanDetailsDto>> GetLocalPlanDetailsAsync(int localPlanId)
        //{
        //    var plan = await _adminRepo.GetPlanWithDetailsAsync(localPlanId);
        //    if (plan == null)
        //        return ServiceResult<AdminLocalPlanDetailsDto>.NotFound("Local plan not found.");

        //    var transporter = await _adminRepo.GetTransporterSummaryAsync(plan.TransporterRegId);
        //    var usage = await _adminRepo.GetSlotUsageAsync(localPlanId, new[] { "Pending", "Assigned" });

        //    static string Clock(TimeSpan t) =>
        //        DateTime.Today.Add(t).ToString("hh:mm tt", CultureInfo.InvariantCulture);   // "09:00 AM"

        //    var slots = plan.Slots
        //        .OrderBy(s => s.SlotDate).ThenBy(s => s.StartTime)
        //        .Select(s =>
        //        {
        //            var display = s.SlotDate.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
        //            return new TimeSlotResponseDto
        //            {
        //                SlotId = s.SlotId,
        //                SlotDate = s.SlotDate.ToString("yyyy-MM-dd"),
        //                DisplayDate = display,
        //                StartTime = Clock(s.StartTime),
        //                EndTime = Clock(s.EndTime),
        //                Display = $"{display} {Clock(s.StartTime)} – {Clock(s.EndTime)}"
        //            };
        //        }).ToList();

        //    var size = string.IsNullOrWhiteSpace(plan.PackageSize) ? "" : plan.PackageSize + " cm, ";
        //    var vehicleParts = new[] { plan.VehicleType, plan.VehicleRegistration, plan.VehicleName }
        //        .Where(x => !string.IsNullOrWhiteSpace(x));

        //    var dto = new AdminLocalPlanDetailsDto
        //    {
        //        Plan = new LocalPlanResponseDto
        //        {
        //            LocalPlanId = plan.LocalPlanId,
        //            TransporterRegId = plan.TransporterRegId,
        //            Pincodes = plan.Pincodes.Select(x => x.Pincode).ToList(),
        //            DeliveryRadiusKm = plan.DeliveryRadiusKm,
        //            BaseLatitude = plan.BaseLatitude,
        //            BaseLongitude = plan.BaseLongitude,
        //            VehicleType = plan.VehicleType,
        //            VehicleRegistration = plan.VehicleRegistration,
        //            VehicleName = plan.VehicleName,
        //            MaxWeightKg = plan.MaxWeightKg,
        //            PackageSize = plan.PackageSize,
        //            NumberOfPackages = plan.NumberOfPackages,
        //            Slots = slots,
        //            CapacitySummary = $"{plan.MaxWeightKg:0.##} KG ({size}{plan.NumberOfPackages} package{(plan.NumberOfPackages == 1 ? "" : "s")})",
        //            VehicleSummary = string.Join(" • ", vehicleParts),
        //            PlanStatus = plan.PlanStatus,
        //            IsActive = plan.IsActive,
        //            CreatedAt = plan.CreatedAt
        //        },
        //        Transporter = transporter ?? new LocalPlanTransporterDto { TransporterRegId = plan.TransporterRegId },
        //        SlotUsage = usage,
        //        AssignedPackages = usage.Values.Sum()
        //    };

        //    return ServiceResult<AdminLocalPlanDetailsDto>.Ok(dto);
        //}

        public Task<mytown.Models.DTO_s.AdminLocalPlanDetailsDto?> GetLocalPlanDetailsAsync(int localPlanId) =>
    _adminRepo.GetLocalPlanDetailsAsync(localPlanId, new[] { "Pending", "Assigned" });

        public async Task<mytown.Models.DTO_s.AdminTravelPlanPageDto> GetTravelPlansAsync(
    int? transporterRegId, int? planId, string? planStatus, int page, int pageSize)
        {
            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 50 : Math.Min(pageSize, 200);

            var (items, total) = await _adminRepo.GetTravelPlansAsync(
                transporterRegId, planId, planStatus, page, pageSize);

            return new mytown.Models.DTO_s.AdminTravelPlanPageDto
            {
                Page = page,
                PageSize = pageSize,
                TotalCount = total,
                Items = items
            };
        }

        public async Task<mytown.Models.DTO_s.AdminTravelPlanDetailsDto?> GetTravelPlanDetailsAsync(int planId)
        {
            // plan header: the same row the list returns, filtered to this one plan
            var (plans, _) = await _adminRepo.GetTravelPlansAsync(null, planId, null, 1, 1);
            var plan = plans.FirstOrDefault();

            if (plan == null)
                return null;

            var transporter = await _adminRepo.GetTransporterSummaryAsync(plan.TransporterRegId);
            var orders = await _adminRepo.GetTravelPlanOrdersAsync(planId);

            // every order on a plan travels the plan's route
            var route = $"{plan.StartTown} → {plan.DestinationTown}";
            foreach (var o in orders)
                o.Route = route;

            return new mytown.Models.DTO_s.AdminTravelPlanDetailsDto
            {
                Plan = plan,
                Transporter = transporter ?? new mytown.Models.DTO_s.LocalPlanTransporterDto { TransporterRegId = plan.TransporterRegId },
                TotalAssignedOrders = orders.Count,
                Orders = orders
            };
        }

    }
}