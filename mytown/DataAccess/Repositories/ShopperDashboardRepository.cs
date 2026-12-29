using Microsoft.EntityFrameworkCore;
using mytown.DataAccess.Interfaces;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Models.mytown.DataAccess;
using mytown.Services.Interfaces;


namespace mytown.DataAccess.Repositories
{
    public class ShopperDashboardRepository : IShopperDashboardRepository
    {
        private readonly AppDbContext _context;

        public ShopperDashboardRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<CurrentOrderDto>> GetCurrentOrdersByShopperAsync(
      int shopperRegId,
      string? search,
      int pageNumber,
      int pageSize)
        {
            var query =
                from o in _context.Orders
                join so in _context.StoreOrders on o.OrderId equals so.OrderId
                join sd in _context.ShippingDetails on so.StoreOrderId equals sd.StoreOrderId
                where o.ShopperRegId == shopperRegId
                    && o.OrderStatus == "Paid"
                    && sd.ShippingStatus != "Delivered"
                select new CurrentOrderDto
                {
                    StoreOrderId = so.StoreOrderId,
                    OrderId = o.OrderId,
                    ExpectedDeliveryDate = o.OrderDate.AddDays(sd.EstimatedDays),
                    ShippingStatus = sd.ShippingStatus,
                    TrackingId = sd.TrackingId
                };

            if (!string.IsNullOrEmpty(search))
            {
                query = query.Where(x =>
                    x.StoreOrderId.ToString().Contains(search) ||
                    x.ShippingStatus.Contains(search) ||
                    x.OrderId.ToString().Contains(search)||
                    x.TrackingId.Contains(search));


            }

            return await query
                .OrderByDescending(x => x.StoreOrderId)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
        }

        //------------------------Uncomment again --------------------------------//
        public async Task<ShopperOrderDetailsDto?> GetShopperOrderDetailsAsync(
       int storeOrderId,
       string? search,
       int pageNumber,
       int pageSize)
        {
            var orderData = await (
     from so in _context.StoreOrders
     join o in _context.Orders on so.OrderId equals o.OrderId
     join sd in _context.ShippingDetails on so.StoreOrderId equals sd.StoreOrderId

     // LEFT JOIN Courier
     join cb in _context.CourierBranches
         on sd.CourierBranch.BranchId equals cb.BranchId into cbGroup
     from cb in cbGroup.DefaultIfEmpty()

     join cs in _context.CourierService
         on cb.CourierId equals cs.CourierId into csGroup
     from cs in csGroup.DefaultIfEmpty()

         // LEFT JOIN Transporter
     join tp in _context.TransporterRegisters
         on sd.TransporterRegId equals tp.TransporterRegId into tpGroup
     from tp in tpGroup.DefaultIfEmpty()

     join p in _context.Payments on o.OrderId equals p.OrderId
     join s in _context.BusinessRegisters on so.StoreId equals s.BusRegId

     where so.StoreOrderId == storeOrderId

     select new
     {
         so.StoreOrderId,
         o.OrderId,
         p.PaymentId,
         o.OrderDate,
         o.ShopperRegId,
         so.StoreId,

         StoreName = s.BusinessName,
         StoreTown = (s.Address1 ?? "") + ", " +
                     (s.Town ?? "") + ", " +
                     (s.BusinessCity ?? "") + ", " +
                     (s.BusinessState ?? "") + ", " +
                     (s.BusinessCountry ?? ""),

         sd.ShippingType,
         sd.Cost,
         sd.EstimatedDays,
         sd.TrackingId,
         sd.ShippingStatus,
         sd.DeliveryAddress,

         CourierServiceName = cs != null ? cs.CourierServiceName : null,

         TransporterName = tp != null ? tp.TransporterName : null,
         TransporterPhone = tp != null ? tp.PhoneNumber : null
     }
 ).FirstOrDefaultAsync();
            if (orderData == null)
                return null;


            // ===============================
            // PRODUCTS QUERY
            // ===============================
            var productQuery =
                from od in _context.OrderDetails
                join pr in _context.ProductsNew on od.ProductId equals pr.ProductId

                // Variant
                join v in _context.ProductVariantsNew
                    on od.SkuId equals v.SkuId

                // SKU image
                join skuImg in _context.ProductVariantImagesNew
                    .Where(i => i.SortOrder == 1)
                    on od.SkuId equals skuImg.SkuId into skuImages
                from skuImg in skuImages.DefaultIfEmpty()



                    //    // Product image fallback
                    //join prodImg in _context.ProductImages
                    //    .Where(i => i.SortOrder == 1)
                    //    on pr.ProductId equals prodImg.ProductId into prodImages
                    //from prodImg in prodImages.DefaultIfEmpty()

                where od.StoreOrderId == storeOrderId

                select new OrderProductItemDto
                {
                    ProductId = (int)pr.ProductId,
                    ProductName = pr.ProductName!,
                    SkuId = (int)od.SkuId,

                    UnitPrice = od.Price,
                    Quantity = od.Quantity,

                    //Length = v.Length,
                    //Width = v.Width,
                    //Height = v.Height,
                    Weight = v.Weight,

                    ProductImage = skuImg != null
                    ? skuImg.FileName
                    : null
                };


            // 🔎 SEARCH (Product Name)
            if (!string.IsNullOrEmpty(search))
            {
                productQuery = productQuery.Where(p =>
                    p.ProductName.Contains(search));
            }


            // 📄 PAGINATION (Products only)
            var products = await productQuery
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();


            // ===============================
            // RETURN DTO
            // ===============================
            return new ShopperOrderDetailsDto
            {
                StoreOrderId = orderData.StoreOrderId,
                OrderId = orderData.OrderId,
                TransactionId = orderData.PaymentId,
                OrderDate = orderData.OrderDate,
                ShopperId = orderData.ShopperRegId,

                StoreId = orderData.StoreId,
                StoreName = orderData.StoreName,
                StoreTown = orderData.StoreTown,

                Products = products,

                ProductAmount = products.Sum(p => p.UnitPrice * p.Quantity),
                CourierAmount = orderData.Cost,

                ShippingMethod = orderData.ShippingType,
                ExpectedDeliveryDate = orderData.OrderDate.AddDays(orderData.EstimatedDays),

                CourierService = orderData.CourierServiceName,
                TrackingId = orderData.TrackingId,

                ShippingAddress = orderData.DeliveryAddress,
                ShippingStatus = orderData.ShippingStatus,
                TransporterName = orderData.TransporterName,
                TransporterPhone = orderData.TransporterPhone
            };
        }
        public async Task<List<BuyAgainProductDto>> GetBuyAgainProductsAsync(
      int shopperRegId,
      string? search,
      int pageNumber,
      int pageSize)
        {
            var query =
                from o in _context.Orders
                join pay in _context.Payments
                    on o.OrderId equals pay.OrderId

                join od in _context.OrderDetails
                    on o.OrderId equals od.OrderId

                join pr in _context.ProductsNew
                    on od.ProductId equals pr.ProductId

                join sku in _context.ProductVariantsNew
                    on od.SkuId equals sku.SkuId

                join s in _context.BusinessRegisters
                    on od.StoreId equals s.BusRegId

                where o.ShopperRegId == shopperRegId
                      && pay.PaymentStatus == "Paid"
                      && pr.ProductStatus == "ACTIVE"
                      && pr.IsActive

                group new { o, od, pr, sku, s } by new
                {
                    od.ProductId,
                    od.SkuId,
                    od.StoreId,
                    pr.ProductName,
                    s.BusinessName
                }
                into g

                select new BuyAgainProductDto
                {
                    ProductId = g.Key.ProductId,
                    SkuId = g.Key.SkuId,
                    ProductName = g.Key.ProductName,

                    VariantImage = _context.ProductVariantImagesNew
                        .Where(i => i.SkuId == g.Key.SkuId)
                        .OrderBy(i => i.SortOrder)
                        .ThenBy(i => i.ImageId)
                        .Select(i => i.FileName)
                        .FirstOrDefault(),

                    StoreId = g.Key.StoreId,
                    StoreName = g.Key.BusinessName,

                    LastOrderedOn = g.Max(x => x.o.OrderDate),

                    Price = g
                        .OrderByDescending(x => x.o.OrderDate)
                        .Select(x => x.od.Price)
                        .First(),

                    Quantity = g
                        .OrderByDescending(x => x.o.OrderDate)
                        .Select(x => x.od.Quantity)
                        .First()
                };

            //  SEARCH
            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();

                query = query.Where(x =>
                    x.ProductName.Contains(search) ||
                    x.StoreName.Contains(search));
            }

            //  PAGINATION
            return await query
                .OrderByDescending(x => x.LastOrderedOn)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
        }
        public async Task<List<WishlistItemDto>> GetWishlistAsync(
     int shopperId,
     string? search,
     int pageNumber,
     int pageSize)
        {
            var query =
                from w in _context.Wishlist

                join p in _context.ProductsNew
                    on w.ProductId equals p.ProductId

                join s in _context.BusinessRegisters
                    on w.BusRegId equals s.BusRegId

                join sku in _context.ProductVariantsNew
                    on w.SkuId equals sku.SkuId

                join skuImg in _context.ProductVariantImagesNew
                    .Where(i => i.SortOrder == 1)
                    on w.SkuId equals skuImg.SkuId into skuImgJoin
                from skuImg in skuImgJoin.DefaultIfEmpty()

                join prodImg in _context.ProductVariantImagesNew
                     .Where(i => i.SortOrder == 1)
                     on w.SkuId equals prodImg.SkuId into prodImgJoin
                                from prodImg in prodImgJoin.DefaultIfEmpty()

                where w.ShopperRegId == shopperId

                select new WishlistItemDto
                {
                    WishlistId = w.WishlistId,
                    ProductId = (int)p.ProductId,
                    ProductName = p.ProductName,
                    SkuId = w.SkuId,
                    Buscatid = (int)p.BusCatId,
                    prod_sub_catid = (int)p.ProdSubcatId,

                    VariantImageUrl = skuImg.FileName ?? prodImg.FileName,

                    Price = sku.DiscountPrice ?? sku.Price,

                    StoreId = s.BusRegId,
                    StoreName = s.BusinessName,

                    IsProductAvailable =
                        p.ProductStatus == "ACTIVE"
                        && p.IsActive == true
                };


            // 🔎 SEARCH
            if (!string.IsNullOrEmpty(search))
            {
                query = query.Where(x =>
                    x.ProductName.Contains(search) ||
                    x.StoreName.Contains(search));
            }


            return await query
                .OrderByDescending(x => x.WishlistId)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
        }

        //Remove from wishlist


        public async Task<bool> RemoveFromWishlistAsync(int shopperId, int productId, int skuId)
        {
            var item = await _context.Wishlist
        .FirstOrDefaultAsync(w =>
            w.ShopperRegId == shopperId &&
            w.ProductId == productId &&
            w.SkuId == skuId);

            if (item == null)
                return false;

            _context.Wishlist.Remove(item);
            await _context.SaveChangesAsync();

            return true;
        }

        // 1️⃣ Wishlist (Saved items) count
        public async Task<int> GetWishlistCountAsync(int shopperRegId)
        {
            return await _context.Wishlist
                .Where(w => w.ShopperRegId == shopperRegId)
                .CountAsync();
        }



        // 2️⃣ Current orders count (distinct orders)
        public async Task<int> GetCurrentOrdersCountAsync(int shopperRegId)
        {
            return await (
                from o in _context.Orders
                join so in _context.StoreOrders
                    on o.OrderId equals so.OrderId
                join sd in _context.ShippingDetails
                    on so.StoreOrderId equals sd.StoreOrderId
                where o.ShopperRegId == shopperRegId
                      && sd.ShippingStatus != "Pending"
                select o.OrderId
            )
            .Distinct()
            .CountAsync();
        }

        // 3️⃣ Total orders till date (excluding wishlist)
        public async Task<int> GetTotalOrdersCountAsync(int shopperRegId)
        {
            return await _context.Orders
                .Where(o =>
                    o.ShopperRegId == shopperRegId &&
                    o.OrderStatus != "Pending")
                .CountAsync();
        }


        public async Task<List<ShopperDBOrderHistoryDto>> GetOrderHistoryByShopperAsync(int shopperRegId)
        {
            var result = await _context.ShippingDetails
                .Where(sd => sd.Order.ShopperRegId == shopperRegId)
                .GroupBy(sd => sd.OrderId)
                .Where(g => g.All(x => x.ShippingStatus == "Delivered" && x.DeliveredDate != null))
                .Select(g => new ShopperDBOrderHistoryDto
                {
                    OrderId = g.Key,
                    DeliveredDate = g.Max(x => x.DeliveredDate),
                    ShippingStatus = "Delivered"
                })
                .OrderByDescending(x => x.DeliveredDate)
                .ToListAsync();

            return result;
        }

        // Recommended stores: bought stores, then bought categories, then rating, then reviews
        public async Task<List<RecommendedStoreDto>> GetRecommendedStoresAsync(
            int shopperRegId, int pageNumber, int pageSize)
        {
            pageNumber = Math.Max(pageNumber, 1);
            pageSize = Math.Clamp(pageSize, 1, 50);

            // paid orders of this shopper, per store
            var myStoreOrders =
                from so in _context.StoreOrders
                join o in _context.Orders on so.OrderId equals o.OrderId
                where o.ShopperRegId == shopperRegId && o.OrderStatus == "Paid"
                select so;

            var myStores = await myStoreOrders
                .GroupBy(so => so.StoreId)
                .Select(g => new { StoreId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.StoreId, x => x.Count);

            var myCategories = await (
                    from so in myStoreOrders
                    join s in _context.BusinessRegisters on so.StoreId equals s.BusRegId
                    group so by s.BusServId into g
                    select new { BusServId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.BusServId, x => x.Count);

            // store rating = average of its approved product reviews
            var ratings = await (
                    from r in _context.ProductReviews
                    join p in _context.ProductsNew on r.ProductId equals p.ProductId
                    where r.Status == "Approved" && r.Rating != null
                    group r by p.BusRegId into g
                    select new { StoreId = g.Key, Rating = g.Average(x => x.Rating), Count = g.Count() })
                .ToDictionaryAsync(x => x.StoreId);

            var connections = await _context.BusinessConnections
                .Where(c => c.Status)
                .GroupBy(c => c.BusRegId)
                .Select(g => new { StoreId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.StoreId, x => x.Count);

            // product stores that have a profile
            var stores = await (
                    from s in _context.BusinessRegisters
                    join bp in _context.BusinessProfiles on s.BusRegId equals bp.BusRegId
                    join bs in _context.BusinessServices on s.BusServId equals bs.BusServId into bsGroup
                    from bs in bsGroup.DefaultIfEmpty()
                    where s.BusCatId == 1
                    select new RecommendedStoreDto
                    {
                        BusRegId = s.BusRegId,
                        StoreName = s.BusinessName,
                        Tagline = bp.BusinessTagline,
                        BusServId = s.BusServId,
                        CategoryName = bs != null ? bs.BusinessServiceName : null,
                        StoreLogo = bp.LogoPath,
                        StoreBanner = bp.BannerPath,
                        Town = s.Town,
                        City = s.BusinessCity,
                        State = s.BusinessState,
                        Country = s.BusinessCountry
                    })
                .ToListAsync();

            foreach (var store in stores)
            {
                store.MyOrderCount = myStores.GetValueOrDefault(store.BusRegId);
                store.ConnectionCount = connections.GetValueOrDefault(store.BusRegId);

                if (ratings.TryGetValue(store.BusRegId, out var r))
                {
                    store.Rating = Math.Round(r.Rating ?? 0, 1);
                    store.ReviewCount = r.Count;
                }
            }

            // a new shopper has 0 orders, so rating and reviews decide
            return stores
                .GroupBy(x => x.BusRegId)
                .Select(g => g.First())
                .OrderByDescending(x => x.MyOrderCount)
                .ThenByDescending(x => myCategories.GetValueOrDefault(x.BusServId))
                .ThenByDescending(x => x.Rating)
                .ThenByDescending(x => x.ReviewCount)
                .ThenBy(x => x.BusRegId)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToList();
        }

        //Get shopper profile details
        public async Task<ShopperDetailsDto?> GetShopperDetailsAsync(int shopperRegId)
        {
            return await _context.ShopperRegisters
                .Where(s => s.ShopperRegId == shopperRegId)
                .Select(s => new ShopperDetailsDto
                {
                    ShopperRegId = s.ShopperRegId,
                    Username = s.Username,
                    Email = s.Email,
                    PhoneNumber = s.PhoneNumber,

                    Address = s.Address,
                    Town = s.Town,
                    City = s.City,
                    State = s.State,
                    Country = s.Country,
                    PostalCode = s.PostalCode,

                    Status = s.Status,
                    ShopperRegDate = s.ShopperRegDate
                })
                .FirstOrDefaultAsync();
        }

        public async Task<bool> UpdateShopperDetailsAsync(UpdateShopperDetailsDto dto)
        {
            var shopper = await _context.ShopperRegisters
                .FirstOrDefaultAsync(s => s.ShopperRegId == dto.ShopperRegId);

            if (shopper == null)
                return false;

            // ✅ Update ONLY edited fields
            if (!string.IsNullOrWhiteSpace(dto.Username))
                shopper.Username = dto.Username;

            if (!string.IsNullOrWhiteSpace(dto.PhoneNumber))
                shopper.PhoneNumber = dto.PhoneNumber;

            if (dto.Address != null)
                shopper.Address = dto.Address;

            if (dto.Town != null)
                shopper.Town = dto.Town;

            if (dto.City != null)
                shopper.City = dto.City;

            if (dto.State != null)
                shopper.State = dto.State;

            if (dto.Country != null)
                shopper.Country = dto.Country;

            if (dto.PostalCode != null)
                shopper.PostalCode = dto.PostalCode;

            await _context.SaveChangesAsync();
            return true;
        }

        // Get notifications
        public async Task<List<ShopperDBNotifications>> GetShopperNotificationsAsync(
            int shopperId, bool onlyUnread)
        {
            var query = _context.ShopperDBNotifications
                .Where(n => n.ShopperRegId == shopperId);

            if (onlyUnread)
            {
                query = query.Where(n => !n.IsRead);
            }

            return await query
                .OrderByDescending(n => n.CreatedDate)
                .ToListAsync();
        }

        // Mark all as read
        public async Task MarkAllShopperAsReadAsync(int shopperId)
        {
            var unreadNotifications = await _context.ShopperDBNotifications
                .Where(n => n.ShopperRegId == shopperId && !n.IsRead)
                .ToListAsync();

            foreach (var n in unreadNotifications)
                n.IsRead = true;

            await _context.SaveChangesAsync();
        }

        // Mark single as read
        public async Task MarkEachShopperNotificationAsReadAsync(int notificationId)
        {
            var notification = await _context.ShopperDBNotifications
                .FirstOrDefaultAsync(n => n.NotificationId == notificationId);

            if (notification != null && !notification.IsRead)
            {
                notification.IsRead = true;
                await _context.SaveChangesAsync();
            }
        }
    }
}
