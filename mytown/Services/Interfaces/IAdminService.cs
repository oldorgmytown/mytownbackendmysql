using mytown.Models;
using mytown.Models.DTO_s;
using MyTown.Models;

namespace mytown.Services.Interfaces
{
    public interface IAdminService
    {
        Task<(IEnumerable<object> Records, int TotalRecords)> GetBusinessRegistersPaginatedAsync(int page, int pageSize, string? search);
        Task<(IEnumerable<object> Records, int TotalRecords)> GetBusinessesstoresByStatusPaginatedAsync(string status, int page, int pageSize, string? search);
        Task<(IEnumerable<object> Records, int TotalRecords)>
    GetBusinessesservicesByStatusPaginatedAsync(
        string status,
        string? searchTerm,
        int page,
        int pageSize);
        Task<object> BusinessprofilestatuscountsAsync();
        Task<bool> UpdateProfileStatusbyAdminAsync(int busRegId, string status, string? comment);
        Task<object> GetDashboardCountsAsync();
        Task<(int uniqueTowns, int uniqueCities, int uniqueStates, int uniqueCountries)> GetUniqueCountsAsync();
        Task<int> GetBusinessRegisterCountAsync();
        Task<int> GetShoppersRegisterCountAsync();
        Task<(List<ShopperRegister> records, int totalCount)>
    GetShoppersByStatusAsync(string status, int page, int pageSize, string? search);
        Task<bool> DeactivateShopperAsync(int shopperRegId);

        // Shopper Summary on Admin panel
        Task<ShopperStatsDto> GetActiveShopperStatsAsync();



        Task<int> GetCourierRegisterCountAsync();
        Task<bool> UpdateShopperStatusByAdminAsync(int shopperId, string status);
        Task<(IEnumerable<object> Records, int TotalRecords)>
  GetCourierRegistersPaginatedAsync(int page, int pageSize, string? search);

        Task<(IEnumerable<object> Records, int TotalRecords)>
   GetTransporterRegistersPaginatedAsync(int page, int pageSize, string? search);
        Task<IEnumerable<object>> GetLocationsWithCompletedStoresAsync();
        Task<List<LocationStoresDto>> GetLocationsWithCompletedStores_DapperAsync();
        Task<List<LocationStoresDto>> GetLocationsWithCompletedStores_EFAsync();
        Task TestConnectionAsync();

        // courier tab
        Task<List<AdminCouriertabDto>> GetCouriersAsync();
        Task<AdminLocationCourierSummaryDto> GetLocationCourierSummaryAsync();
        Task<List<BranchBasicDto>> GetBasicBranchesAsync(int courierId);

        //for branches 
        Task<CourierBranchDto> GetBranchAsync(int branchId);

        Task<(IEnumerable<object> Records, int TotalRecords)>
    GetSenderRegistersPaginatedAsync(
        int page,
        int pageSize,
        string? search);

        Task<bool> UpdateServiceProfileStatusByAdminAsync(
        int busRegId,
        string status,
        string? comments = null);

        // Orders tab — full combined order details by store order code
        Task<OrderFullDetailsDto?> GetOrderFullDetailsByStoreOrderCodeAsync(string code);


        Task<OrdersSummaryCountsDto> GetOrdersSummaryCountsAsync();
        Task<BusinessLocationCountsDto> GetBusinessLocationCountsAsync();

        // Orders tab — full order list, paginated
        Task<(List<OrderFullDetailsDto> Records, int TotalRecords)>
            GetAllOrdersFullDetailsPaginatedAsync(int page, int pageSize, string? status, string? search);

        //payouts
        Task<AdminPayoutsSummaryDto> GetAdminSummaryAsync(int month, int year);
        Task<PagedResultDto<AdminOrderRowDto>> GetAdminOrderDetailsAsync(
    int month, int year, int? storeOrderId, int? orderId, string? shippingStatus,
    int pageNumber, int pageSize);

        Task<AdminOrderDetailDto?> GetAdminOrderDetailAsync(int storeOrderId);

        Task<PagedResultDto<AdminSenderOrderRowDto>> GetAdminSenderOrdersAsync(
    int month, int year, int? senderOrderId, DateTime? pickupDate, string? deliveryStatus,
    int pageNumber, int pageSize);

        Task<AdminSenderOrderDetailDto?> GetAdminSenderOrderDetailAsync(int senderOrderId);

        Task<List<AdminServiceEnquiryDto>> GetAllServiceEnquiriesAsync();
        Task<TransporterLocalPlanPageDto> GetLocalPlansAsync(int? transporterRegId, string? planStatus, int page, int pageSize);

        Task<mytown.Models.DTO_s.AdminLocalPlanDetailsDto?> GetLocalPlanDetailsAsync(int localPlanId);

        Task<mytown.Models.DTO_s.AdminTravelPlanPageDto> GetTravelPlansAsync(
    int? transporterRegId, int? planId, string? planStatus, int page, int pageSize);

        Task<mytown.Models.DTO_s.AdminTravelPlanDetailsDto?> GetTravelPlanDetailsAsync(int planId);


    }
}