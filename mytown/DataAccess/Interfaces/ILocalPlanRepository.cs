using mytown.DTOs;
using mytown.Models;
using mytown.Models.DTO_s;

namespace mytown.DataAccess.Interfaces
{
    //public interface ILocalPlanRepository
    //{
        public interface ILocalPlanRepository
        {
            Task<TransporterRegister?> GetTransporterAsync(int transporterRegId);
            Task<TransporterLocalPlan?> GetLatestLocalPlanAsync(int transporterRegId);
            Task<TransporterTravelPlan?> GetLatestTravelPlanAsync(int transporterRegId);

            Task<TransporterLocalPlan?> GetPlanAsync(int localPlanId);
            Task<List<TransporterLocalPlan>> GetByTransporterAsync(int transporterRegId);

            Task<bool> SlotOverlapsSavedPlanAsync(int transporterRegId, DateTime date, TimeSpan from, TimeSpan until, int? excludePlanId = null);

            Task AddPlanAsync(TransporterLocalPlan plan);

            // Edit
            Task<TransporterLocalPlan?> GetPlanForUpdateAsync(int localPlanId);
            void RemoveSlots(IEnumerable<TransporterLocalPlanSlot> slots);
            Task SaveChangesAsync();

        Task<TransporterTravelPlan?> GetTravelPlanOnDateAsync(int transporterRegId, DateTime date);


        Task<List<LocalPlanMatchRow>> FindMatchesAsync(string deliveryPincode, decimal packageWeightKg,
    DateTime today, TimeSpan nowTime, int maxPackagesPerSlot, string[] activeStatuses, int take);
        Task<List<int>> GetSlotIdsWithRequestsAsync(int localPlanId, string[] activeStatuses);

        // Requests
        Task<TransporterLocalPlanSlot?> GetSlotWithPlanAsync(int slotId);
        Task<bool> HasActiveRequestForStoreOrderAsync(int storeOrderId, string[] activeStatuses);
        Task<bool> AddRequestIfSlotFreeAsync(TransporterLocalPlanRequest request, int maxPackagesPerSlot, string[] activeStatuses);


        Task<List<OrderTransportLeg>> GetLegsForStoreOrderAsync(int storeOrderId);
        Task<string?> GetHubPinAsync(int hubId);
        Task<string?> GetHubStatusForStageAsync(int storeOrderId, int stage);
        Task<decimal> GetStoreOrderWeightAsync(int storeOrderId);
        Task<TransporterLocalPlanRequest?> GetActiveRequestForStoreOrderAsync(int storeOrderId, string[] activeStatuses);
        Task<bool> AddRequestAndLegIfSlotFreeAsync(TransporterLocalPlanRequest request, OrderTransportLeg leg, int maxPackagesPerSlot, string[] activeStatuses);


        Task<TransporterContactDto?> GetTransporterContactAsync(int transporterRegId);
        Task<HubLoginDto?> GetHubLoginInfoAsync(int hubId);
        Task AddTransporterNotificationAsync(TransporterDBNotifications notification);

        Task<List<LocalDeliveryRow>> GetLocalDeliveriesAsync(int transporterRegId);
        Task<OrderTransportLeg?> GetLocalLegForUpdateAsync(int localRequestId, int transporterRegId);
        Task<ShippingDetails?> GetShippingForUpdateAsync(int shippingDetailId);
        Task<OrderShopperInfo?> GetOrderShopperInfoAsync(int orderId);
        void QueueNotifications(ShopperDBNotifications? shopper, TransporterDBNotifications transporter);

        Task<Dictionary<int, int>> GetActiveRequestCountsBySlotAsync(int localPlanId, string[] activeStatuses);
        Task RemoveInactiveRequestsForSlotsAsync(IEnumerable<int> slotIds, string[] activeStatuses);
    }



    // Task<TransporterTravelPlan?> GetOverlappingTravelPlanAsync(int transporterRegId, DateTime slotStart, DateTime slotEnd);
}

