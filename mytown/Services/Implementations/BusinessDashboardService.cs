using Microsoft.EntityFrameworkCore;
using mytown.DataAccess.Interfaces;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Services.Implementations;
//using mytown.Models.DTOs;
using mytown.Services.Interfaces;
using MyTown.Models;

namespace mytown.Services.Implementations
{
    public class BusinessDashboardService : IBusinessDashboardService
    {
        private readonly IBusinessDashboardRepository _repository;
        private readonly IEmailService _emailService;
        private readonly ILogger<BusinessDashboardService> _logger;

        public BusinessDashboardService(IBusinessDashboardRepository repository,IEmailService emailService, ILogger<BusinessDashboardService> logger)
        {
            _repository = repository;
            _emailService = emailService; // Consider using DI for better testability
            _logger = logger;
        }

        public Task<List<BusinessOrderListDto>> GetNewOrdersAsync(int storeId, string? search, int pageNumber, int pageSize)
       => _repository.GetNewOrdersAsync(storeId, search, pageNumber, pageSize);

        public Task<List<BusinessOrderListDto>> GetPendingOrdersAsync(int storeId, string? search, int pageNumber, int pageSize)
            => _repository.GetPendingOrdersAsync(storeId, search, pageNumber, pageSize);

        public Task<List<BusinessOrderListDto>> GetInProgressOrdersAsync(int storeId, string? search, int pageNumber, int pageSize)
            => _repository.GetInProgressOrdersAsync(storeId, search, pageNumber, pageSize);

        public Task<List<BusinessOrderListDto>> GetCompletedOrdersAsync(int storeId, string? search, int pageNumber, int pageSize)
            => _repository.GetCompletedOrdersAsync(storeId, search, pageNumber, pageSize);

        public async Task<BusinessOrderDetailsDto> GetBusinessOrderDetailsAsync(int storeOrderId)
        {
            return await _repository.GetBusinessOrderDetailsAsync(storeOrderId);
        }

        public async Task<List<BusinessProductDashboardDto>> GetProductsAsync(
            int storeId,
            string? search,
            int pageNumber,
            int pageSize)
        {
            return await _repository.GetProductsForDashboardAsync(storeId, search, pageNumber, pageSize);
        }
        public async Task<List<Sku_ProductVariantDto>> GetVariantsByProductIdAsync(int productId)
        {
            return await _repository.GetVariantsByProductIdAsync(productId);
        }

        //get notifications to business dashboard

        public async Task<List<BusinessNotificationDto>> GetNotificationsAsync(
    int busRegId, bool onlyUnread)
        {
            var notifications = await _repository.GetNotificationsAsync(busRegId, onlyUnread);

            return notifications.Select(n => new BusinessNotificationDto
            {
                NotificationId = n.NotificationId,
                Title = n.Title,
                Message = n.Message,
                IsRead = n.IsRead,
                CreatedAt = n.CreatedDate
            }).ToList();
        }

        public async Task MarkAllAsReadAsync(int busRegId)
        {
            await _repository.MarkAllAsReadAsync(busRegId);
        }

        public async Task MarkeachNotificationAsReadAsync(int notificationId)
        {
            await _repository.MarkeachNotificationAsReadAsync(notificationId);
        }

        //Sales tab
        public async Task<List<Salestab_storeTransactionsDto>> GetStoreTransactionsAsync(
      int storeId,
      string? search,
      int pageNumber,
      int pageSize)
        {
            return await _repository.GetStoreTransactionsAsync(storeId, search, pageNumber, pageSize);
        }


        //transaction deatils
        public async Task<TransactionDetailsDto> GetTransactionDetailsAsync(int paymentId)
        {
            var transaction = await _repository.GetTransactionDetailsAsync(paymentId);

            if (transaction == null)
            {
                throw new Exception("Transaction not found");
            }

            return transaction;
        }


        //country wise sales

        public async Task<List<CountrySalesDto>> GetCountryWiseSalesAsync(int storeId)
        {
            return await _repository.GetCountryWiseSalesAsync(storeId);
        }

        //product wise sales
        public async Task<List<ProductSalesDto>> GetTopProductsAsync(int storeId, int topCount = 5)
        {
            return await _repository.GetTopProductsAsync(storeId, topCount);
        }


        //  Saving package details

        public async Task<ShippingPackageDetailsDto> SavePackageDetailsAsync(ShippingPackageDetailsDto dto)
        {
            var model = new ShippingPackageDetails
            {
                StoreOrderId = dto.StoreOrderId,

                PackageLength = dto.PackageLength,
                PackageWidth = dto.PackageWidth,
                PackageHeight = dto.PackageHeight,
                PackageWeight = dto.PackageWeight,

                DimensionUnit = dto.DimensionUnit ?? "cm",
                WeightUnit = dto.WeightUnit ?? "kg"
            };

            var result = await _repository.AddOrUpdateShippingPackageDetailsAsync(model);
            return new ShippingPackageDetailsDto
            {
                StoreOrderId = result.StoreOrderId,

                PackageLength = result.PackageLength,
                PackageWidth = result.PackageWidth,
                PackageHeight = result.PackageHeight,
                PackageWeight = result.PackageWeight,

                DimensionUnit = result.DimensionUnit,
                WeightUnit = result.WeightUnit
            };
        }

        public async Task<ShippingPackageDetailsDto?> GetPackageDetailsAsync(int storeOrderId)
        {
            var result = await _repository.GetShippingPackageDetailsByStoreOrderIdAsync(storeOrderId);

            if (result == null)
                return null;

            return new ShippingPackageDetailsDto
            {
                StoreOrderId = result.StoreOrderId,

                PackageLength = result.PackageLength,
                PackageWidth = result.PackageWidth,
                PackageHeight = result.PackageHeight,
                PackageWeight = result.PackageWeight,

                DimensionUnit = result.DimensionUnit,
                WeightUnit = result.WeightUnit,
                Notified = result.Notified
            };
        }

        //Notification and email  to coueir and transporter - Reday to ship 

        // Service
        public async Task MarkReadyToShipAsync(ReadyToShipDto dto)
        {
            int storeOrderId = dto.StoreOrderId;

            // 1️⃣ Update shipping status
            await _repository.UpdateShippingStatusAsync(
                storeOrderId,
                "Ready to Ship"
            );

            // 2️⃣ Update store order status
            await _repository.UpdateStoreOrderStatusAsync(
                storeOrderId,
                "Ready to Ship"
            );

            // 3️⃣ Get shipping details
            var shipping = await _repository.GetShippingByStoreOrderIdAsync(storeOrderId);
            if (shipping == null)
                return;

            bool isPickup = string.Equals(shipping.ShippingType, "Pickup", StringComparison.OrdinalIgnoreCase);

            // ✅ NEW: same-pincode order = local leg 1, the local transporter picks up from the store (null for every other order)
            var localTransporter = await _repository.GetSamePincodeLocalTransporterAsync(storeOrderId);


            // 4️⃣ NEW: Shopper in-app notification for pickup
            PickupNotificationInfo? pickupInfo = null;
            if (isPickup)
            {
                pickupInfo = await _repository.GetPickupNotificationInfoAsync(storeOrderId);

                if (pickupInfo != null && pickupInfo.ShopperRegId.HasValue)
                {
                    var shopperNotification = new ShopperDBNotifications   // 
                    {
                        ShopperRegId = pickupInfo.ShopperRegId.Value,
                        Title = "Your order is ready for pickup",
                        Message = $"Order #{pickupInfo.OrderId} is ready for pickup at " +
                                  $"{pickupInfo.StoreName}. Address: {pickupInfo.StoreAddress}",
                        IsRead = false,
                        CreatedDate = DateTime.UtcNow
                    };

                    await _repository.AddShopperNotificationAsync(shopperNotification); // 
                }
            }

            // 5️⃣ Courier notification
            if (shipping.BranchId.HasValue && shipping.CourierBranch != null)
            {
                var notification = new CourierDBNotifications
                {
                    CourierId = shipping.CourierBranch.CourierId,
                    BranchId = shipping.BranchId.Value,
                    Title = "Order Ready to Ship",
                    Message = $"StoreOrder #{storeOrderId} is ready for pickup."
                };

                await _repository.AddCourierNotificationAsync(notification);
            }

            // 6️⃣ Transporter notification
            // ✅ NEW: only for a same-pincode order (travel transporters are told by the hub flow)
            if (localTransporter != null)
            {
                await _repository.AddTransporterNotificationAsync(new TransporterDBNotifications
                {
                    TransporterRegId = localTransporter.TransporterRegId,
                    Title = "Order Ready to Ship",
                    Message = $"StoreOrder #{storeOrderId} is ready for pickup at the store.",
                    IsRead = false,
                    CreatedDate = DateTime.UtcNow
                });
            }


            //  mark notified for thia package 
            await _repository.MarkPackageNotifiedByOrderIdAsync(storeOrderId);
            // 7️⃣ Save all DB changes once
            await _repository.SaveChangesAsync();

            // 8️⃣ Send emails
            var orderDetails = await _repository.GetBusinessOrderDetailsAsync(storeOrderId);
            string packageSummary =
                $"{dto.PackageLength} × {dto.PackageWidth} × {dto.PackageHeight} {dto.DimensionUnit}, " +
                $"{dto.PackageWeight} {dto.WeightUnit}";

            if (orderDetails != null &&
                shipping.BranchId.HasValue &&
                shipping.CourierBranch != null)
            {
                await _emailService.SendPackagerdyEmailToCourierAsync(
                    orderDetails.CourierEmail,
                    orderDetails.CourierServiceName,
                    orderDetails, packageSummary
                );
            }

            // Shopper / guest email for pickup
            if (isPickup && orderDetails != null && pickupInfo != null &&
                !string.IsNullOrWhiteSpace(pickupInfo.Email))
            {
                await _emailService.SendReadyForPickupEmailToShopperAsync(
                    pickupInfo.Email,
                    pickupInfo.CustomerName ?? "Customer",
                    orderDetails,
                    packageSummary
                );
            }

            // ✅ NEW: same-pincode order: the "package ready" email goes to the local transporter (pickup at the store).
            // Other orders keep the hub flow, so nothing is sent to a transporter from here.
            if (orderDetails != null && localTransporter != null &&
                !string.IsNullOrWhiteSpace(localTransporter.Email))
            {
                try
                {
                    await _emailService.SendPackagerdyEmailToTransporterAsync(
                        localTransporter.Email,
                        string.IsNullOrWhiteSpace(localTransporter.Name) ? "Transporter" : localTransporter.Name,
                        orderDetails,
                        packageSummary
                    );
                }
                catch
                {
                    // the status and notifications are already saved: an email problem must not fail ready-to-ship
                }
            }
        }


        // Get monthly Revenue for summary page

        public async Task<BusinessSalesSummaryDto> GetMonthlySalesAsync(
        int storeId, int? year, int? month, string? currency)
        {
            return await _repository.GetMonthlySalesAsync(storeId, year, month, currency);
        }

        // sales history

        public async Task<StoreSalesHistoryDto> GetSalesHistoryByStoreIdAsync(int storeId)
        {
            return await _repository.GetSalesHistoryByStoreIdAsync(storeId);
        }

        //sales trend graph

        public async Task<List<SalesTrendDto>> GetSalesTrendAsync(int storeId, DateTime? fromDate, DateTime? toDate)
        {
            return await _repository.GetSalesTrendAsync(storeId, fromDate, toDate);
        }

        //bankdetails
        public async Task<bool> UpdateBusinessAccountDetailsAsync(
    int busRegId,
    UpdateBusinessAccountDetailDto dto)
        {
            return await _repository.UpdateBusinessAccountDetailsAsync(busRegId, dto);
        }

        public async Task<UpdateBusinessAccountDetailDto?> GetBusinessAccountDetailsByBusRegIdAsync(int busRegId)
        {
            return await _repository.GetBusinessAccountDetailsByBusRegIdAsync(busRegId);
        }
        public async Task<List<StorePayoutDashboardDto>> GetStorePayoutsByBusRegIdAsync(int busRegId)
        {
            return await _repository.GetStorePayoutsByBusRegIdAsync(busRegId);
        }

        public async Task<List<RecentOrderDTO>> GetPendingStoreOrders(int busRegId)
        {
            return await _repository.GetPendingStoreOrders(busRegId);
        }

        public async Task<bool> UpdateDefaultAddressAsync(UpdateDefaultAddressDto dto)
        {
            if (dto == null) throw new ArgumentNullException(nameof(dto));

            // normalize input before it reaches the repo
            dto.Town = dto.Town?.Trim();
            dto.Address1 = dto.Address1?.Trim();
            dto.BusinessCity = dto.BusinessCity?.Trim();
            dto.BusinessState = dto.BusinessState?.Trim();
            dto.BusinessCountry = dto.BusinessCountry?.Trim();
            dto.PostalCode = string.IsNullOrWhiteSpace(dto.PostalCode)
                                    ? null
                                    : dto.PostalCode.Trim();

            var updated = await _repository.UpdateDefaultAddressAsync(dto);

            if (!updated)
                _logger.LogWarning("Default address update failed: business {BusRegId} not found", dto.BusRegId);

            return updated;
        }

        public async Task MarkPickupDeliveredAsync(int storeOrderId, int busRegId)
        {
           
            // 2️⃣ Load shipping
            var shipping = await _repository.GetShippingByStoreOrderIdAsync(storeOrderId);
            if (shipping == null)
                throw new Exception("Shipping details not found.");

            // 3️⃣ Pickup orders only (courier/P2P are marked delivered by their own flow)
            if (!string.Equals(shipping.ShippingType, "Pickup", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Only pickup orders can be marked as delivered here.");

            // 4️⃣ Idempotent: already delivered, do nothing
            if (shipping.ShippingStatus == "Delivered")
                return;

            // 5️⃣ Must be "Ready to Ship" first
            if (shipping.ShippingStatus != "Ready to Ship")
                throw new Exception("Order must be marked Ready to Ship before it can be delivered.");

            // 6️⃣ Update both tables
            await _repository.MarkShippingDeliveredAsync(storeOrderId);
            await _repository.UpdateStoreOrderStatusAsync(storeOrderId, "Delivered");

            // 7️⃣ Optional: in-app notification to the shopper (skipped for guests)
            var info = await _repository.GetPickupNotificationInfoAsync(storeOrderId);
            if (info != null && info.ShopperRegId.HasValue)
            {
                await _repository.AddShopperNotificationAsync(new ShopperDBNotifications
                {
                    ShopperRegId = info.ShopperRegId.Value,
                    Title = "Order collected",
                    Message = $"Order #{info.OrderId} was collected from {info.StoreName}. Thank you!",
                    IsRead = false,
                    CreatedDate = DateTime.UtcNow
                });
            }

            await _repository.SaveChangesAsync();
        }
    }

    }




