using Microsoft.EntityFrameworkCore;
using mytown.DataAccess.Interfaces;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Models.mytown.DataAccess;
using MyTown.Models;
using static BusinessDashboardRepository;


public class BusinessDashboardRepository : IBusinessDashboardRepository
{
    private readonly AppDbContext _context;

    public BusinessDashboardRepository(AppDbContext context)
    {
        _context = context;
    }







    // get order, sales, product, customer count
    //public async Task<SalesReportDTO> GetSalesReportByStoreId(
    //   int storeId,
    //   DateTime? startDate,
    //   DateTime? endDate,
    //   int? month,
    //   int? year)
    //{
    //    var query = from od in _context.OrderDetails
    //                join o in _context.Orders on od.OrderId equals o.OrderId
    //                join p in _context.Payments on o.OrderId equals p.OrderId
    //                where od.StoreId == storeId
    //                      && p.PaymentStatus == "Paid"
    //                select new
    //                {
    //                    od.Quantity,
    //                    od.Price,
    //                    od.OrderId,
    //                    o.ShopperRegId,
    //                    o.OrderDate
    //                };

    //    // Growth % (selected month vs previous month), calculated before filters are applied
    //    decimal? growthPercent = null;

    //    if (month.HasValue && year.HasValue)
    //    {
    //        var thisMonthStart = new DateTime(year.Value, month.Value, 1);
    //        var lastMonthStart = thisMonthStart.AddMonths(-1);
    //        var nextMonthStart = thisMonthStart.AddMonths(1);

    //        var thisMonthSales = await query
    //            .Where(x => x.OrderDate >= thisMonthStart && x.OrderDate < nextMonthStart)
    //            .SumAsync(x => x.Quantity * x.Price);

    //        var lastMonthSales = await query
    //            .Where(x => x.OrderDate >= lastMonthStart && x.OrderDate < thisMonthStart)
    //            .SumAsync(x => x.Quantity * x.Price);

    //        growthPercent = lastMonthSales == 0
    //            ? (thisMonthSales == 0 ? 0 : (decimal?)null)
    //            : Math.Round((thisMonthSales - lastMonthSales) / lastMonthSales * 100, 2);
    //    }


    //    // Date Range Filter
    //    if (startDate.HasValue && endDate.HasValue)
    //    {
    //        query = query.Where(x => x.OrderDate >= startDate.Value && x.OrderDate <= endDate.Value);
    //    }

    //    // Monthly Filter
    //    if (month.HasValue && year.HasValue)
    //    {
    //        query = query.Where(x => x.OrderDate.Month == month.Value && x.OrderDate.Year == year.Value);
    //    }

    //    var reportData = await query.ToListAsync();

    //    if (!reportData.Any())
    //    {
    //        return new SalesReportDTO
    //        {
    //            TotalSales = 0,
    //            TotalProductsSold = 0,
    //            UniqueOrdersCount = 0,
    //            UniqueShoppersCount = 0
    //        };
    //    }

    //    return new SalesReportDTO
    //    {
    //        TotalSales = reportData.Sum(x => x.Quantity * x.Price),
    //        TotalProductsSold = reportData.Sum(x => x.Quantity),
    //        UniqueOrdersCount = reportData.Select(x => x.OrderId).Distinct().Count(),
    //        UniqueShoppersCount = reportData.Select(x => x.ShopperRegId).Distinct().Count()
    //    };
    //}



    // get dashboard summary counts and growth % 

    public async Task<SalesReportDTO> GetSalesReportByStoreId(
    int storeId,
    DateTime? startDate,
    DateTime? endDate,
    int? month,
    int? year)
    {
        var query = from od in _context.OrderDetails
                    join o in _context.Orders on od.OrderId equals o.OrderId
                    join p in _context.Payments on o.OrderId equals p.OrderId
                    where od.StoreId == storeId
                          && p.PaymentStatus == "Paid"
                    select new
                    {
                        od.Quantity,
                        od.Price,
                        od.OrderId,
                        od.SkuId,
                        o.ShopperRegId,
                        o.OrderDate
                    };

        var baseQuery = query;   // keep an unfiltered copy for previous month / returning customers

        // Date Range Filter
        if (startDate.HasValue && endDate.HasValue)
        {
            query = query.Where(x => x.OrderDate >= startDate.Value && x.OrderDate <= endDate.Value);
        }

        // Monthly Filter
        if (month.HasValue && year.HasValue)
        {
            query = query.Where(x => x.OrderDate.Month == month.Value && x.OrderDate.Year == year.Value);
        }

        var reportData = await query.ToListAsync();

        var totalSales = reportData.Sum(x => x.Quantity * x.Price);
        var totalProducts = reportData.Sum(x => x.Quantity);
        var totalOrders = reportData.Select(x => x.OrderId).Distinct().Count();
        var customersNow = reportData.Where(x => x.ShopperRegId != null)
                                     .Select(x => x.ShopperRegId).Distinct().ToList();

        var dto = new SalesReportDTO
        {
            TotalSales = totalSales,
            TotalProductsSold = totalProducts,
            UniqueOrdersCount = totalOrders,
            UniqueShoppersCount = reportData.Select(x => x.ShopperRegId).Distinct().Count()
        };

        // ---- Top selling item ----
        var top = reportData
            .GroupBy(x => x.SkuId)
            .Select(g => new { SkuId = g.Key, Qty = g.Sum(x => x.Quantity) })
            .OrderByDescending(x => x.Qty)
            .FirstOrDefault();

        if (top != null)
        {
            dto.TopSellingSkuId = top.SkuId;
            dto.TopSellingItemName = await (
                from v in _context.ProductVariantsNew
                join pr in _context.ProductsNew on v.ProductId equals pr.ProductId
                where v.SkuId == top.SkuId
                select pr.ProductName
            ).FirstOrDefaultAsync();
        }

        // ---- Pending orders (change "Pending" to your real status) ----
        dto.PendingOrders = await (
            from so in _context.StoreOrders
            join sd in _context.ShippingDetails on so.StoreOrderId equals sd.StoreOrderId
            where so.StoreId == storeId && sd.ShippingStatus == "Pending"
            select so.StoreOrderId
        ).Distinct().CountAsync();

        // ---- Previous month comparison + retention (only when month & year are given) ----
        if (month.HasValue && year.HasValue)
        {
            var thisStart = new DateTime(year.Value, month.Value, 1);
            var lastStart = thisStart.AddMonths(-1);

            var lastMonth = await baseQuery
                .Where(x => x.OrderDate >= lastStart && x.OrderDate < thisStart)
                .ToListAsync();

            var ordersPrev = lastMonth.Select(x => x.OrderId).Distinct().Count();
            var salesPrev = lastMonth.Sum(x => x.Quantity * x.Price);
            var productsPrev = lastMonth.Sum(x => x.Quantity);
            var customersPrev = lastMonth.Where(x => x.ShopperRegId != null)
                                         .Select(x => x.ShopperRegId).Distinct().Count();

            dto.OrdersGrowthPercent = Growth(totalOrders, ordersPrev);
            dto.SalesGrowthPercent = Growth(totalSales, salesPrev);
            dto.CustomersGrowthPercent = Growth(customersNow.Count, customersPrev);
            dto.ProductsChange = totalProducts - productsPrev;

            // Returning = bought in this month AND had a paid order before this month
            dto.ReturningCustomers = await baseQuery
                .Where(x => x.OrderDate < thisStart && customersNow.Contains(x.ShopperRegId))
                .Select(x => x.ShopperRegId)
                .Distinct()
                .CountAsync();

            dto.RetentionPercent = customersNow.Count == 0
                ? 0
                : Math.Round((decimal)dto.ReturningCustomers / customersNow.Count * 100, 2);
        }

        return dto;
    }

    private static decimal? Growth(decimal current, decimal previous)
    {
        if (previous == 0)
            return current == 0 ? 0 : (decimal?)null;   // null = "New"
        return Math.Round((current - previous) / previous * 100, 2);
    }
    // to get location counts - tiwns, cities, states, country
    public async Task<LocationStatsDto> GetLocationCountsByStoreIdAsync(int storeId)
    {
        var query = from od in _context.OrderDetails
                    where od.StoreId == storeId
                    join o in _context.Orders on od.OrderId equals o.OrderId
                    join s in _context.ShopperRegisters on o.ShopperRegId equals s.ShopperRegId
                    select s;

        var uniqueShoppers = await query.Distinct().ToListAsync();

        var result = new LocationStatsDto
        {
            TownCount = uniqueShoppers.Select(x => x.Town).Where(x => !string.IsNullOrEmpty(x)).Distinct().Count(),
            CityCount = uniqueShoppers.Select(x => x.City).Where(x => !string.IsNullOrEmpty(x)).Distinct().Count(),
            StateCount = uniqueShoppers.Select(x => x.State).Where(x => !string.IsNullOrEmpty(x)).Distinct().Count(),
            CountryCount = uniqueShoppers.Select(x => x.Country).Where(x => !string.IsNullOrEmpty(x)).Distinct().Count()
        };

        return result;
    }


    // show products tab data
    //public async Task<List<ProductDto>> GetProductsWithPurchasedCountAsync(int busRegId, string searchText = null, string sortBy = "id", string sortDirection = "asc", int page = 1, int pageSize = 10)
    //{
    //    var query = from p in _context.products
    //                where p.BusRegId == busRegId
    //                // Left join orderdetails on product id and store id
    //                join od in _context.OrderDetails.Where(od => od.StoreId == busRegId)
    //                    on p.ProductId equals od.ProductId into odGroup
    //                select new
    //                {
    //                    Product = p,
    //                    PurchasedCount = odGroup.Sum(x => (int?)x.Quantity) ?? 0
    //                };

    //    // Apply search filter
    //    if (!string.IsNullOrEmpty(searchText))
    //    {
    //        query = query.Where(x =>
    //            x.Product.product_name.Contains(searchText) ||
    //            x.Product.product_subject.Contains(searchText) ||
    //            x.Product.product_id.ToString().Contains(searchText)
    //        );
    //    }

    //    // Sorting
    //    bool isAsc = sortDirection.ToLower() == "asc";
    //    query = sortBy?.ToLower() switch
    //    {
    //        "price" => isAsc ? query.OrderBy(x => x.Product.product_cost) : query.OrderByDescending(x => x.Product.product_cost),
    //        "quantity" => isAsc ? query.OrderBy(x => x.Product.product_quantity) : query.OrderByDescending(x => x.Product.product_quantity),
    //        "purchasedcount" => isAsc ? query.OrderBy(x => x.PurchasedCount) : query.OrderByDescending(x => x.PurchasedCount),
    //        "name" => isAsc ? query.OrderBy(x => x.Product.product_name) : query.OrderByDescending(x => x.Product.product_name),
    //        "id" => isAsc ? query.OrderBy(x => x.Product.product_id) : query.OrderByDescending(x => x.Product.product_id),
    //        _ => query.OrderBy(x => x.Product.product_id)
    //    };

    //    // Pagination
    //    int skip = (page - 1) * pageSize;
    //    query = query.Skip(skip).Take(pageSize);

    //    // Project to DTO
    //    var result = await query.Select(x => new ProductDto
    //    {
    //        ProductId = x.Product.product_id,
    //        ProductType = x.Product.prod_subcat_id,
    //        ProductName = x.Product.product_name,
    //        ProductAmount = x.Product.product_cost??0,
    //        Quantity = x.Product.product_quantity??0,
    //        PurchasedCount = x.PurchasedCount,
    //        ProductImage = x.Product.product_image,
    //        // You can add Rating & Review here if you have that data
    //    }).ToListAsync();

    //    return result;
    //}

    //Show customer data analtics

    public async Task<CustomerAnalyticsDto> GetCustomerAnalyticsAsync(
    int storeId,
    string? search = null,
    string? sortBy = null,
    bool descending = false)
    {
        //  Visited and Purchased
        var purchasedCustomers = await _context.OrderDetails
            .Where(od => od.StoreId == storeId &&
                         (od.Order.Payments.Any() || od.Order.ShippingDetails.Any()))
            .Select(od => od.Order.ShopperRegId)
            .Distinct()
            .ToListAsync();

        //  Visited but Not Purchased
        var notPurchasedCustomers = await _context.OrderDetails
            .Where(od => od.StoreId == storeId &&
                         !od.Order.Payments.Any() &&
                         !od.Order.ShippingDetails.Any())
            .Select(od => od.Order.ShopperRegId)
            .Distinct()
            .ToListAsync();

        // Frequent Customers - Get ShopperRegId + count
        var frequentCustomersRaw = await _context.OrderDetails
            .Where(od => od.StoreId == storeId && od.Order.Payments.Any())
            .GroupBy(od => od.Order.ShopperRegId)
            .Where(g => g.Count() > 1)
            .Select(g => new { ShopperRegId = g.Key, PurchaseCount = g.Count() })
            .ToListAsync();

        // Join to get name/phone
        var shopperIds = frequentCustomersRaw.Select(x => x.ShopperRegId).ToList();
        var shopperDetails = await _context.ShopperRegisters
            .Where(s => shopperIds.Contains(s.ShopperRegId))
            .ToListAsync();

        var frequentCustomers = frequentCustomersRaw
            .Join(shopperDetails,
                raw => raw.ShopperRegId,
                shopper => shopper.ShopperRegId,
                (raw, shopper) => new FrequentCustomerDto
                {
                    Name = shopper.Username,
                    PhoneNumber = shopper.PhoneNumber,
                    PurchaseCount = raw.PurchaseCount
                })
            .AsQueryable();

        // Apply search and sort
        if (!string.IsNullOrEmpty(search))
            frequentCustomers = frequentCustomers.Where(fc => fc.Name.Contains(search));

        if (!string.IsNullOrEmpty(sortBy))
        {
            frequentCustomers = sortBy.ToLower() switch
            {
                "name" => descending
                    ? frequentCustomers.OrderByDescending(fc => fc.Name)
                    : frequentCustomers.OrderBy(fc => fc.Name),
                "count" => descending
                    ? frequentCustomers.OrderByDescending(fc => fc.PurchaseCount)
                    : frequentCustomers.OrderBy(fc => fc.PurchaseCount),
                _ => frequentCustomers
            };
        }

        var finalFrequentCustomers = frequentCustomers.ToList();

        //Customers Who Purchased (Names and Phones) — exclude guest orders (no ShopperRegister)
        var customersWhoPurchasedQuery = _context.OrderDetails
            .Where(od => od.StoreId == storeId &&
                         !od.Order.IsGuestOrder &&
                         od.Order.ShopperRegId != null &&
                         (od.Order.Payments.Any() || od.Order.ShippingDetails.Any()))
            .Select(od => new
            { 
                od.Order.ShopperRegister.ShopperRegId,
                od.Order.ShopperRegister.Username,
                od.Order.ShopperRegister.PhoneNumber,
                od.Order.ShopperRegister.Town,
                od.Order.ShopperRegister.City
            })
            .Distinct();

        if (!string.IsNullOrEmpty(search))
            customersWhoPurchasedQuery = customersWhoPurchasedQuery
                .Where(c => c.Username.Contains(search) || c.Town.Contains(search));

        if (!string.IsNullOrEmpty(sortBy))
        {
            customersWhoPurchasedQuery = sortBy.ToLower() switch
            {
                "name" => descending
                    ? customersWhoPurchasedQuery.OrderByDescending(c => c.Username)
                    : customersWhoPurchasedQuery.OrderBy(c => c.Username),
                _ => customersWhoPurchasedQuery
            };
        }

        var customersWhoPurchased = await customersWhoPurchasedQuery
            .Select(c => new CustomerDto
            {
                CustomerId = c.ShopperRegId,
                Name = c.Username,
                PhoneNumber = c.PhoneNumber,
                Town = c.Town,
                City = c.City
            })
            .ToListAsync();

        var totalVisits = purchasedCustomers.Count + notPurchasedCustomers.Count;
        var repeatingCustomers = finalFrequentCustomers.Count;
        var conversionRate = totalVisits == 0
            ? 0
            : (decimal)purchasedCustomers.Count / totalVisits * 100;

        return new CustomerAnalyticsDto
        {
            CustomersVisitedAndPurchased = purchasedCustomers.Count,
            CustomersVisitedButNotPurchased = notPurchasedCustomers.Count,

            TotalCustomers = totalVisits,
            TotalVisits = totalVisits,
            RepeatingCustomers = repeatingCustomers,
            ConversionRate = Math.Round(conversionRate, 2),

            FrequentCustomers = finalFrequentCustomers,
            CustomersWhoPurchased = customersWhoPurchased
        };
    }


    //latest 05-01-26 Orders - new, pending,in progress, complete

    private class StoreOrderJoin
    {
        public StoreOrder StoreOrder { get; set; }
        public Order Order { get; set; }
        public ShippingDetails Shipping { get; set; }
    }
    private IQueryable<StoreOrderJoin> BaseQuery()
    {
        return from so in _context.StoreOrders
               join o in _context.Orders on so.OrderId equals o.OrderId
               join sd in _context.ShippingDetails
                    on so.StoreOrderId equals sd.StoreOrderId
                    into shipping
               from sd in shipping.DefaultIfEmpty()
               select new StoreOrderJoin
               {
                   StoreOrder = so,
                   Order = o,
                   Shipping = sd
               };
    }

    //New Orders

    public async Task<List<BusinessOrderListDto>> GetNewOrdersAsync(
     int storeId,
     string? search,
     int pageNumber,
     int pageSize)
    {
        var today = DateTime.Today;

        var query = BaseQuery()
            .Where(x =>
                x.StoreOrder.StoreId == storeId &&
                x.Order.OrderDate >= today &&
                x.Order.OrderDate < today.AddDays(1) &&
                x.Order.OrderStatus == "Paid" &&
                x.Shipping.ShippingStatus == "Pending");

        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(x =>
                x.StoreOrder.StoreOrderId.ToString().Contains(search) ||
                x.Order.OrderId.ToString().Contains(search));
        }

        return await query
            .OrderByDescending(x => x.Order.OrderDate)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new BusinessOrderListDto
            {
                OrderId = x.Order.OrderId,
                StoreOrderId = x.StoreOrder.StoreOrderId,
                Status = "New",
                EstimatedDeliveryDate =
                    x.Shipping != null
                        ? x.Order.OrderDate.AddDays(x.Shipping.EstimatedDays)
                        : null
            })
            .ToListAsync();
    }
    // pending orders

    public async Task<List<BusinessOrderListDto>> GetPendingOrdersAsync(
     int storeId,
     string? search,
     int pageNumber,
     int pageSize)
    {
        var today = DateTime.Today;

        var query = BaseQuery()
            .Where(x =>
                x.StoreOrder.StoreId == storeId &&
                x.Order.OrderDate < today &&
                x.Order.OrderStatus == "Paid" &&
                x.Shipping.ShippingStatus == "Pending");

        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(x =>
                x.StoreOrder.StoreOrderId.ToString().Contains(search) ||
                x.Order.OrderId.ToString().Contains(search));
        }

        return await query
            .OrderByDescending(x => x.Order.OrderDate)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new BusinessOrderListDto
            {
                StoreOrderId = x.StoreOrder.StoreOrderId,
                OrderId = x.Order.OrderId,
                Status = "Pending",
                EstimatedDeliveryDate =
                    x.Shipping != null
                        ? x.Order.OrderDate.AddDays(x.Shipping.EstimatedDays)
                        : null,
                PayoutStatus = _context.StorePayouts
    .Where(sp => sp.StoreOrderId == x.StoreOrder.StoreOrderId)
    .OrderByDescending(sp => sp.CreatedDate)
    .Select(sp => sp.Status)
    .FirstOrDefault()
            })
            .ToListAsync();
    }


    // In progress / Shipped

    public async Task<List<BusinessOrderListDto>> GetInProgressOrdersAsync(
     int storeId,
     string? search,
     int pageNumber,
     int pageSize)
    {
        var query = BaseQuery()
            .Where(x =>
                x.StoreOrder.StoreId == storeId &&
                x.Shipping != null &&
                (x.Shipping.ShippingStatus == "In Progress" ||
                x.Shipping.ShippingStatus == "Ready to Ship" || x.Shipping.ShippingStatus == "Package Reached Hub" ||
             x.Shipping.ShippingStatus == "Handed Over"));
        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(x =>
                x.StoreOrder.StoreOrderId.ToString().Contains(search) ||
        x.Order.OrderId.ToString().Contains(search));
        }

        return await query
            .OrderByDescending(x => x.Order.OrderDate)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new BusinessOrderListDto
            {
                StoreOrderId = x.StoreOrder.StoreOrderId,
                OrderId = x.Order.OrderId,
                Status = "In Progress",
                EstimatedDeliveryDate =
                    x.Order.OrderDate.AddDays(x.Shipping.EstimatedDays),
                TrackingId = x.Shipping.TrackingId,
                PayoutStatus = _context.StorePayouts
    .Where(sp => sp.StoreOrderId == x.StoreOrder.StoreOrderId)
    .OrderByDescending(sp => sp.CreatedDate)
    .Select(sp => sp.Status)
    .FirstOrDefault()
            })
            .ToListAsync();
    }

    // Completed orders

    public async Task<List<BusinessOrderListDto>> GetCompletedOrdersAsync(
     int storeId,
     string? search,
     int pageNumber,
     int pageSize)
    {
        var query = BaseQuery()
            .Where(x =>
                x.StoreOrder.StoreId == storeId &&
                x.Shipping != null &&
                x.Shipping.ShippingStatus == "Delivered");

        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(x =>
                x.StoreOrder.StoreOrderId.ToString().Contains(search) ||
                x.Order.OrderId.ToString().Contains(search));
        }

        return await query
            .OrderByDescending(x => x.Order.OrderDate)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new BusinessOrderListDto
            {
                StoreOrderId = x.StoreOrder.StoreOrderId,
                OrderId = x.Order.OrderId,
                Status = "Delivered",
                DeliveredDate = x.Shipping.DeliveredDate,
                TrackingId = x.Shipping.TrackingId,
                PayoutStatus = _context.StorePayouts
    .Where(sp => sp.StoreOrderId == x.StoreOrder.StoreOrderId)
    .OrderByDescending(sp => sp.CreatedDate)
    .Select(sp => sp.Status)
    .FirstOrDefault()
            })
            .ToListAsync();
    }


    // Show storeorderid detailsor orders on dashboard

    public async Task<BusinessOrderDetailsDto> GetBusinessOrderDetailsAsync(int storeOrderId)
    {
        // 🔹 Get order + customer + store + shipping info
        var orderData = await (
            from so in _context.StoreOrders
            join o in _context.Orders on so.OrderId equals o.OrderId
            join sd in _context.ShippingDetails on so.StoreOrderId equals sd.StoreOrderId
            join p in _context.Payments on o.OrderId equals p.OrderId
            join s in _context.BusinessRegisters on so.StoreId equals s.BusRegId
            where so.StoreOrderId == storeOrderId
            select new
            {
                so.StoreOrderId,
                o.OrderId,
                o.OrderDate,
                p.PaymentId,

                o.ShopperRegId,
                o.GuestRegId,
                o.IsGuestOrder,

                so.StoreId,

                StoreName = s.BusinessName,

                StoreTown =
                    (s.Address1 ?? "") + ", " +
                    (s.Town ?? "") + ", " +
                    (s.BusinessCity ?? "") + ", " +
                    (s.BusinessState ?? "") + ", " +
                    (s.BusinessCountry ?? ""),

                sd.ShippingType,
                sd.DeliveryAddress,
                sd.EstimatedDays,
                sd.TrackingId,
                sd.BranchId,
                sd.TransporterRegId,
                sd.ShippingStatus
            }
        ).FirstOrDefaultAsync();

        if (orderData == null)
            return null;

        // 🔹 Customer Details (Shopper OR Guest)
        string customerName = "";
        string customerPhone = "";

        if (orderData.IsGuestOrder)
        {
            var guest = await _context.GuestRegisters
                .Where(g => g.GuestRegId == orderData.GuestRegId)
                .Select(g => new
                {
                    g.Username,
                    g.PhoneNumber
                })
                .FirstOrDefaultAsync();

            if (guest != null)
            {
                customerName = guest.Username;
                customerPhone = guest.PhoneNumber;
            }
        }
        else
        {
            var shopper = await _context.ShopperRegisters
                .Where(s => s.ShopperRegId == orderData.ShopperRegId)
                .Select(s => new
                {
                    s.Username,
                    s.PhoneNumber
                })
                .FirstOrDefaultAsync();

            if (shopper != null)
            {
                customerName = shopper.Username;
                customerPhone = shopper.PhoneNumber;
            }
        }

        // 🔹 Courier details
        string courierServiceName = null;
        string courierPhone = null;
        string courierBranchContact = null;
        string courierEmail = null;

        if (orderData.BranchId.HasValue)
        {
            var courierData = await (
                from cb in _context.CourierBranches
                join cs in _context.CourierService on cb.CourierId equals cs.CourierId
                where cb.BranchId == orderData.BranchId.Value
                select new
                {
                    cs.CourierServiceName,
                    cb.BranchPhoneNumber,
                    cb.BranchContactPerson,
                    cb.BranchEmailId
                }
            ).FirstOrDefaultAsync();

            if (courierData != null)
            {
                courierServiceName = courierData.CourierServiceName;
                courierPhone = courierData.BranchPhoneNumber;
                courierBranchContact = courierData.BranchContactPerson;
                courierEmail = courierData.BranchEmailId;
            }
        }

        // 🔹 Transporter details
        string transporterName = null;
        string transporterPhone = null;
        string transporterEmail = null;

        if (orderData.TransporterRegId.HasValue)
        {
            var transporterData = await _context.TransporterRegisters
                .Where(t => t.TransporterRegId == orderData.TransporterRegId.Value)
                .Select(t => new
                {
                    t.TransporterName,
                    t.PhoneNumber,
                    t.Email
                })
                .FirstOrDefaultAsync();

            if (transporterData != null)
            {
                transporterName = transporterData.TransporterName;
                transporterPhone = transporterData.PhoneNumber;
                transporterEmail = transporterData.Email;
            }
        }

        // 🔹 Products
        var products = await (
            from od in _context.OrderDetails

            join pr in _context.ProductsNew
                on od.ProductId equals pr.ProductId

            join sku in _context.ProductVariantsNew
                on od.SkuId equals sku.SkuId

            join skuImg in _context.ProductVariantImagesNew
                .Where(i => i.SortOrder == 1)
                on sku.SkuId equals skuImg.SkuId into skuImgJoin

            from skuImg in skuImgJoin.DefaultIfEmpty()

            where od.StoreOrderId == storeOrderId

            select new BusinessOrderProductDto
            {
                ProductId = (int)sku.SkuId,

                ProductName = pr.ProductName,

                Quantity = od.Quantity,

                UnitPrice = od.Price,

                Amount = od.Price * od.Quantity,

                Weight = sku.Weight,

                ProductImage = skuImg != null
                    ? skuImg.FileName
                    : null
            }
        ).ToListAsync();

        var productAmount = products.Sum(p => p.Amount);

        return new BusinessOrderDetailsDto
        {
            StoreOrderId = orderData.StoreOrderId,
            OrderId = orderData.OrderId,
            OrderDate = orderData.OrderDate,
            TransactionId = orderData.PaymentId,

            ShopperId = orderData.ShopperRegId,
            GuestRegId = orderData.GuestRegId,
            IsGuestOrder = orderData.IsGuestOrder,

            CustomerName = customerName,
            CustomerPhone = customerPhone,

            StoreId = orderData.StoreId,
            StoreName = orderData.StoreName,
            StoreTown = orderData.StoreTown,

            Products = products,
            ProductAmount = productAmount,

            ShippingMethod = orderData.ShippingType,
            ShippingAddress = orderData.DeliveryAddress,
            EstimatedDeliveryDate = orderData.OrderDate.AddDays(orderData.EstimatedDays),
            TrackingId = orderData.TrackingId,
            ShippingStatus = orderData.ShippingStatus,

            CourierServiceName = courierServiceName,
            CourierBranchPhone = courierPhone,
            CourierBranchContactname = courierBranchContact,
            CourierEmail = courierEmail,

            TransporterName = transporterName,
            TransporterPhone = transporterPhone,
            TransporterEmail = transporterEmail
        };
    }
    public async Task<List<BusinessProductDashboardDto>> GetProductsForDashboardAsync(
       int storeId,
       string? search,
       int pageNumber,
       int pageSize)
    {
        var query =
            from v in _context.ProductVariantsNew
            join p in _context.ProductsNew
                on v.ProductId equals p.ProductId
            join pt in _context.Product_Types
                on p.ProdTypeId equals (long?)pt.ProdTypeId into ptJoin
            from pt in ptJoin.DefaultIfEmpty()
            where p.BusRegId == storeId
            select new { v, p, pt };

        // Search
        if (!string.IsNullOrWhiteSpace(search))
        {
            search = search.Trim();

            query = query.Where(x =>
                x.p.ProductId.ToString().Contains(search) ||
                x.p.ProductName.Contains(search) ||
                (x.p.ProductDescription != null &&
                 x.p.ProductDescription.Contains(search)) ||
                (x.pt != null &&
                 x.pt.ProdTypeName.Contains(search)));
        }

        return await query
            .OrderByDescending(x => x.v.SkuId)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new BusinessProductDashboardDto
            {
                ProductId = (int)x.p.ProductId,
                ProductName = x.p.ProductName,

                SkuId = (int)x.v.SkuId,

                Supplier = null,

                CategoryName = null,

                ProductType = x.pt != null
                    ? x.pt.ProdTypeName
                    : null,

                Fabric = null,
                Design = null,

                ProductDescription = x.p.ProductDescription,

                ProductAmount = x.v.DiscountPrice ?? x.v.Price,

                Discount = x.v.Discount,

                InStock = (int)x.v.StockQuantity,

                NoOfPurchased = _context.Payments
                    .Where(payment => payment.PaymentStatus == "Paid")
                    .SelectMany(payment => payment.Order.OrderDetails)
                    .Where(od => od.SkuId == x.v.SkuId)
                    .Sum(od => (int?)od.Quantity) ?? 0,

                ProductImage = _context.ProductVariantImagesNew
    .Where(i => i.SkuId == x.v.SkuId)
    .OrderBy(i => i.SortOrder)
    .ThenBy(i => i.ImageId)
    .Select(i => i.FileName)
    .FirstOrDefault(),

                AverageRating = _context.ProductReviews
    .Where(r => r.ProductId == x.p.ProductId
                && r.Status == "Approved"
                && r.Rating != null)
    .Average(r => (decimal?)r.Rating) ?? 0,

                TotalReviews = _context.ProductReviews
    .Count(r => r.ProductId == x.p.ProductId && r.Status == "Approved")
            })
            .ToListAsync();
    }
 
    private IQueryable<StoreOrder> GetDeliveredPaidOrders(int storeId)
    {
        var query =
            from so in _context.StoreOrders
            join o in _context.Orders
                on so.OrderId equals o.OrderId
            join p in _context.Payments
                on o.OrderId equals p.OrderId
            join sd in _context.ShippingDetails
                on so.StoreOrderId equals sd.StoreOrderId
            where so.StoreId == storeId
                  && p.PaymentStatus == "Paid"
                 // && sd.ShippingStatus == "Delivered"
            select so;

        return query;
    }

    // Daily Sales
    public async Task<BusinessSalesSummaryDto> GetDailySalesAsync(
    int storeId, DateTime date, string currency)
    {
        var query = GetDeliveredPaidOrders(storeId)
            .Where(so => so.Order.OrderDate.Date == date.Date);

        return new BusinessSalesSummaryDto
        {
            TotalOrders = await query.CountAsync(),
            TotalRevenue = await query.SumAsync(x => x.StoreTotalAmount),
            Currency = currency
        };
    }

    //Monthly sales

    public async Task<BusinessSalesSummaryDto> GetMonthlySalesAsync(
        int storeId, int? year, int? month, string? currency)
    {
        int selectedYear = year ?? DateTime.Now.Year;
        int selectedMonth = month ?? DateTime.Now.Month;
        string selectedCurrency = string.IsNullOrEmpty(currency) ? "INR" : currency;

        var query = GetDeliveredPaidOrders(storeId)
            .Include(so => so.Order)
            .Where(so =>
                so.Order.OrderDate.Year == selectedYear &&
                so.Order.OrderDate.Month == selectedMonth);

        var orders = await query.ToListAsync();

        var totalOrders = orders.Count;
        var totalRevenue = orders.Sum(x => x.StoreTotalAmount);

        // Payout table row exists = paid
        var storeOrderIds = orders.Select(o => o.StoreOrderId).ToList();

        var paidStoreOrderIds = (await _context.StorePayouts
            .Where(p => storeOrderIds.Contains(p.StoreOrderId))
            .Select(p => p.StoreOrderId)
            .Distinct()
            .ToListAsync())
            .ToHashSet();

        int daysInMonth = DateTime.DaysInMonth(selectedYear, selectedMonth);

        var revenueTrend = Enumerable.Range(1, daysInMonth)
            .Select(day => new DateTime(selectedYear, selectedMonth, day))
            .Select(date =>
            {
                var dayOrders = orders.Where(o => o.Order.OrderDate.Date == date.Date).ToList();

                var paidCount = dayOrders.Count(o => paidStoreOrderIds.Contains(o.StoreOrderId));
                var pendingCount = dayOrders.Count - paidCount;

                return new SalesTrendDto
                {
                    Date = date,
                    Revenue = dayOrders.Sum(o => o.StoreTotalAmount),
                    TotalOrders = dayOrders.Count,
                    TotalCustomers = dayOrders
                        .Where(o => o.Order.ShopperRegId != null)
                        .Select(o => o.Order.ShopperRegId)
                        .Distinct()
                        .Count(),

                    PaidOrders = paidCount,
                    PendingOrders = pendingCount,
                    PayoutStatus = dayOrders.Count == 0 ? null
                                 : pendingCount == 0 ? "Paid"
                                 : paidCount == 0 ? "Pending"
                                 : "Partial"
                };
            })
            .ToList();

        return new BusinessSalesSummaryDto
        {
            TotalOrders = totalOrders,
            TotalRevenue = totalRevenue,
            Currency = selectedCurrency,
            RevenueTrend = revenueTrend
        };
    }

    //yearly sales

    public async Task<BusinessSalesSummaryDto> GetYearlySalesAsync(
    int storeId, int year, string currency)
    {
        var query = GetDeliveredPaidOrders(storeId)
            .Where(so => so.Order.OrderDate.Year == year);

        return new BusinessSalesSummaryDto
        {
            TotalOrders = await query.CountAsync(),
            TotalRevenue = await query.SumAsync(x => x.StoreTotalAmount),
            Currency = currency
        };
    }

    //custom calenederdates
    public async Task<BusinessSalesSummaryDto> GetSalesByDateRangeAsync(
    int storeId, DateTime from, DateTime to, string currency)
    {
        var query = GetDeliveredPaidOrders(storeId)
            .Where(so =>
                so.Order.OrderDate >= from &&
                so.Order.OrderDate <= to);

        return new BusinessSalesSummaryDto
        {
            TotalOrders = await query.CountAsync(),
            TotalRevenue = await query.SumAsync(x => x.StoreTotalAmount),
            Currency = currency
        };
    }

    // Salestab_ store transaction details

    public async Task<List<Salestab_storeTransactionsDto>> GetStoreTransactionsAsync(
       int storeId,
       string? search,
       int pageNumber,
       int pageSize)
    {
        var query =
            from so in _context.StoreOrders
            join o in _context.Orders on so.OrderId equals o.OrderId
            join p in _context.Payments on o.OrderId equals p.OrderId
            join s in _context.ShopperRegisters on o.ShopperRegId equals s.ShopperRegId
            where so.StoreId == storeId
                  && p.PaymentStatus == "Paid"
            select new Salestab_storeTransactionsDto
            {
                TransactionId = p.PaymentId,
                PaymentDate = p.PaymentDate,
                ShopperId = s.ShopperRegId,
                Amount = so.StoreTotalAmount,
                PaymentStatus = p.PaymentStatus
            };

        // SEARCH
        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(x =>
                x.ShopperId.ToString().Contains(search) ||
                x.TransactionId.ToString().Contains(search) ||
                x.PaymentStatus.Contains(search));
        }

        // ORDER
        query = query.OrderByDescending(x => x.PaymentDate);

        // PAGINATION
        var result = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return result;
    }

    public async Task<TransactionDetailsDto> GetTransactionDetailsAsync(int paymentId)
{
    var result = await (from p in _context.Payments
                        join o in _context.Orders on p.OrderId equals o.OrderId
                        join s in _context.ShopperRegisters on o.ShopperRegId equals s.ShopperRegId
                        where p.PaymentId == paymentId
                        select new TransactionDetailsDto
                        {
                            TransactionId = p.PaymentId,
                            OrderId = p.OrderId,
                            ShopperId = o.ShopperRegId,
                            ShopperName = s.Username,
                            TotalPayment = p.AmountPaid,
                            PaymentDate = p.PaymentDate,
                            PaymentMethod = p.PaymentMethod
                        }).FirstOrDefaultAsync();

    return result;
}

    // get product variant details

    public async Task<List<Sku_ProductVariantDto>> GetVariantsByProductIdAsync(int productId)
    {
        return await _context.Sku_ProductVariants
            .Where(v => v.ProductId == productId)
            .Select(v => new Sku_ProductVariantDto
            {
                SkuId_Productvariant = v.SkuId,
                //Color = v.Color,
                //SizeName = v.Size != null ? v.Size.SizeName : null,

                Sku_Cost = v.Sku_Cost,
                DiscountPrice = v.DiscountPrice,
                Quantity = v.Quantity,

                //Length = v.Length,
                //Width = v.Width,
                //Height = v.Height,
                //Weight = v.Weight,
                Images = v.Images
    .Where(i => i.SortOrder == 1)
    .Select(i => new ProductImageDto
    {
       // ImageId = i.ImageId,
        FileName = i.FileName,
        SortOrder = i.SortOrder
    })
    .ToList()
            })
            .ToListAsync();
    }

    //notifications to business dashboard

    public async Task<List<BusinessDBNotifications>> GetNotificationsAsync(
    int busRegId, bool onlyUnread)
    {
        var query = _context.BusinessDBNotifications
         .Where(n => n.BusRegId == busRegId);

        // Apply unread filter only when requested
        if (onlyUnread == true)
        {
            query = query.Where(n => n.IsRead == false);
        }

        return await query
            .OrderByDescending(n => n.CreatedDate)
            .Select(n => new BusinessDBNotifications
            {
                NotificationId = n.NotificationId,
                Message = n.Message,
                IsRead = n.IsRead,
                CreatedDate = n.CreatedDate
            })
            .ToListAsync();
    }

    public async Task MarkAllAsReadAsync(int busRegId)
    {
        var unreadNotifications = await _context.BusinessDBNotifications
            .Where(n => n.BusRegId == busRegId && !n.IsRead)
            .ToListAsync();

        foreach (var n in unreadNotifications)
            n.IsRead = true;

        await _context.SaveChangesAsync();
    }

    public async Task MarkeachNotificationAsReadAsync(int notificationId)
    {
        var notification = await _context.BusinessDBNotifications
            .FirstOrDefaultAsync(n => n.NotificationId == notificationId);

        if (notification != null && !notification.IsRead)
        {
            notification.IsRead = true;
            await _context.SaveChangesAsync();
        }
    }

    // country wise sales
    public async Task<List<CountrySalesDto>> GetCountryWiseSalesAsync(int storeId)
    {
        var result =
            from so in _context.StoreOrders
            join o in _context.Orders
                on so.OrderId equals o.OrderId
            join p in _context.Payments
                on o.OrderId equals p.OrderId
            join s in _context.ShopperRegisters
                on o.ShopperRegId equals s.ShopperRegId
            where so.StoreId == storeId
                  && p.PaymentStatus == "Paid"
            group new { o, p } by s.Country into g
            select new CountrySalesDto
            {
                Country = g.Key,
                TotalOrders = g
                    .Select(x => x.o.OrderId)
                    .Distinct()
                    .Count(),
                TotalSales = g.Sum(x => x.p.AmountPaid)
            };

        return await result
            .OrderByDescending(x => x.TotalSales)
            .ToListAsync();
    }

    // product wise sales - top 5

    public async Task<List<ProductSalesDto>> GetTopProductsAsync(int storeId, int topCount)
    {
        var query =
            from so in _context.StoreOrders
            join o in _context.Orders
                on so.OrderId equals o.OrderId
            join p in _context.Payments
                on o.OrderId equals p.OrderId
            join sd in _context.ShippingDetails
                on so.StoreOrderId equals sd.StoreOrderId
            join od in _context.OrderDetails
                on so.StoreOrderId equals od.StoreOrderId
            join pr in _context.ProductsNew
                on od.ProductId equals pr.ProductId
            where so.StoreId == storeId
                  && p.PaymentStatus == "Paid"
                  && sd.ShippingStatus == "Delivered"
            group new { od, pr } by new
            {
                pr.ProductId,
                pr.ProductName
            }
            into g
            select new ProductSalesDto
            {
                ProductId = (int)g.Key.ProductId,
                ProductName = g.Key.ProductName,
                TotalQuantitySold = g.Sum(x => x.od.Quantity),
                TotalRevenue = g.Sum(x => x.od.Quantity * x.od.Price)
            };

        return await query
            .OrderByDescending(x => x.TotalQuantitySold)
            .Take(topCount)
            .ToListAsync();
    }


    // send notification to courier - Ready to ship

    public async Task<ShippingDetails?> GetShippingByStoreOrderIdAsync(int storeOrderId)
    {
        return await _context.ShippingDetails
            .Include(sd => sd.CourierBranch)
            .Include(sd => sd.TransporterRegister)
            .FirstOrDefaultAsync(sd => sd.StoreOrderId == storeOrderId);
    }

    public async Task UpdateShippingStatusAsync(int storeOrderId, string status)
    {
        var shipping = await GetShippingByStoreOrderIdAsync(storeOrderId);
        if (shipping == null)
            throw new Exception("Shipping details not found");

        shipping.ShippingStatus = status;
    }

    public async Task UpdateStoreOrderStatusAsync(int storeOrderId, string status)
    {
        var storeOrder = await _context.StoreOrders
            .FirstOrDefaultAsync(so => so.StoreOrderId == storeOrderId);

        if (storeOrder != null)
            storeOrder.Storeorder_Status = status;
    }
    // update notification sent status to courier

    public async Task MarkPackageNotifiedByOrderIdAsync(int storeOrderId)
    {
        var package = await _context.ShippingPackageDetails
            .FirstOrDefaultAsync(x => x.StoreOrderId == storeOrderId);

        if (package != null)
        {
            package.Notified = true;
        }
    }

    public async Task AddCourierNotificationAsync(CourierDBNotifications notification)
    {
        await _context.CourierDBNotifications.AddAsync(notification);
    }

    public async Task AddTransporterNotificationAsync(TransporterDBNotifications notification)
    {
        await _context.TransporterDBNotifications.AddAsync(notification);
    }
    public async Task SaveChangesAsync()
    {
        await _context.SaveChangesAsync();
    }

    //sales history 

    public async Task<StoreSalesHistoryDto> GetSalesHistoryByStoreIdAsync(int storeId)
    {
        var query = from od in _context.OrderDetails
                    join o in _context.Orders on od.OrderId equals o.OrderId
                    join p in _context.Payments on o.OrderId equals p.OrderId
                    join so in _context.StoreOrders on od.StoreOrderId equals so.StoreOrderId
                    join sd in _context.ShippingDetails on so.StoreOrderId equals sd.StoreOrderId
                    where od.StoreId == storeId
                          && p.PaymentStatus == "Paid"
                          && sd.ShippingStatus == "Delivered"
                    select new
                    {
                        od.Quantity,
                        od.Price,
                        od.OrderId,
                        o.ShopperRegId
                    };

        var data = await query.ToListAsync();

        if (!data.Any())
        {
            return new StoreSalesHistoryDto
            {
                TotalSales = 0,
                TotalOrders = 0,
                AvgOrderValue = 0,
                TotalActiveCustomers = 0
            };
        }

        var totalSales = data.Sum(x => x.Quantity * x.Price);
        var totalOrders = data.Select(x => x.OrderId).Distinct().Count();
        var totalCustomers = data.Select(x => x.ShopperRegId).Distinct().Count();

        return new StoreSalesHistoryDto
        {
            TotalSales = totalSales,
            TotalOrders = totalOrders,
            AvgOrderValue = totalOrders > 0 ? totalSales / totalOrders : 0,
            TotalActiveCustomers = totalCustomers
        };
    }

        // sales trend graph

        public async Task<List<SalesTrendDto>> GetSalesTrendAsync(int storeId, DateTime? fromDate, DateTime? toDate)
    {
        var endDate = toDate ?? DateTime.UtcNow.Date;
        var startDate = fromDate ?? endDate.AddDays(-6);

        var salesData = await (
            from od in _context.OrderDetails
            join o in _context.Orders on od.OrderId equals o.OrderId
            join p in _context.Payments on o.OrderId equals p.OrderId
            where od.StoreId == storeId
                  && p.PaymentStatus == "Paid"
                  && o.OrderDate.Date >= startDate
                  && o.OrderDate.Date <= endDate
            group od by o.OrderDate.Date into g
            select new
            {
                Date = g.Key,
                Revenue = g.Sum(x => x.Quantity * x.Price)
            }
        ).ToListAsync();

        var result = Enumerable.Range(0, (endDate - startDate).Days + 1)
            .Select(i => startDate.AddDays(i))
            .Select(date => new SalesTrendDto
            {
                Date = date,
                Revenue = salesData
                    .Where(x => x.Date == date)
                    .Select(x => x.Revenue)
                    .FirstOrDefault()
            })
            .OrderBy(x => x.Date)
            .ToList();

        return result;
    }

    // store package dimensions and weight details for courier
    // Repository

    public async Task<ShippingPackageDetails> AddOrUpdateShippingPackageDetailsAsync(ShippingPackageDetails model)
    {
        var existing = await _context.ShippingPackageDetails
            .FirstOrDefaultAsync(x => x.StoreOrderId == model.StoreOrderId);

        if (existing != null)
        {
            existing.PackageLength = model.PackageLength;
            existing.PackageWidth = model.PackageWidth;
            existing.PackageHeight = model.PackageHeight;
            existing.PackageWeight = model.PackageWeight;
            existing.DimensionUnit = model.DimensionUnit;
            existing.WeightUnit = model.WeightUnit;

            // optional: reset notification
            existing.Notified = false;
        }
        else
        {
            await _context.ShippingPackageDetails.AddAsync(model);
            existing = model;
        }

        await _context.SaveChangesAsync();
        return existing;
    }

    public async Task<ShippingPackageDetails?> GetShippingPackageDetailsByStoreOrderIdAsync(int storeOrderId)
        {
            return await _context.ShippingPackageDetails
                .FirstOrDefaultAsync(x => x.StoreOrderId == storeOrderId);
        }

    public async Task<bool> UpdateBusinessAccountDetailsAsync(
     int busRegId,
     UpdateBusinessAccountDetailDto dto)
    {
        var account = await _context.BusinessAccountDetails
            .FirstOrDefaultAsync(x => x.BusRegId == busRegId);

        if (account == null)
        {
            account = new BusinessAccountDetail
            {
                BusRegId = busRegId,
                CreatedDate = DateTime.UtcNow
            };

            _context.BusinessAccountDetails.Add(account);
        }

        account.AccountHolderName = dto.AccountHolderName;
        account.BankName = dto.BankName;
        account.AccountNumber = dto.AccountNumber;
        account.IFSCCode = dto.IFSCCode;
        account.UpdatedDate = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        return true;
    }

    public async Task<UpdateBusinessAccountDetailDto?> GetBusinessAccountDetailsByBusRegIdAsync(int busRegId)
    {
        return await _context.BusinessAccountDetails
            .Where(x => x.BusRegId == busRegId)
            .Select(x => new UpdateBusinessAccountDetailDto
            {
                AccountHolderName = x.AccountHolderName,
                BankName = x.BankName,
                AccountNumber = x.AccountNumber,
                IFSCCode = x.IFSCCode
            })
            .FirstOrDefaultAsync();
    }

    public async Task<List<StorePayoutDashboardDto>> GetStorePayoutsByBusRegIdAsync(int busRegId)
    {
        return await (
            from so in _context.StoreOrders
            join sp in _context.StorePayouts on so.StoreOrderId equals sp.StoreOrderId
            join bad in _context.BusinessAccountDetails on so.StoreId equals bad.BusRegId
            where so.StoreId == busRegId
            select new StorePayoutDashboardDto
            {
                StoreOrderId = so.StoreOrderId,
                Amount = sp.Amount,
                Status = sp.Status,
                Bankname = bad.BankName,
                AccountNumber = bad.AccountNumber,
                CF_TransferId = sp.CfTransferId ?? "",
                TransferUtr = sp.TransferUtr,
                CreatedDate = sp.CreatedDate,
                UpdatedDate = sp.UpdatedDate
            }
        )
        .OrderByDescending(x => x.CreatedDate)
        .ToListAsync();
    }

    //recent orders
    public async Task<List<RecentOrderDTO>> GetPendingStoreOrders(int busRegId)
    {
        return await (
            from so in _context.StoreOrders
            join o in _context.Orders on so.OrderId equals o.OrderId
            join sd in _context.ShippingDetails on so.StoreOrderId equals sd.StoreOrderId
            where so.StoreId == busRegId
                  && sd.ShippingStatus == "Pending" &&
                   o.OrderStatus == "Paid" 
            orderby o.OrderDate descending
            select new RecentOrderDTO
            {
                StoreOrderId = so.StoreOrderId,

                ShopperName = o.IsGuestOrder
                    ? o.GuestRegister.Username
                    : o.ShopperRegister.Username,

                ProductName = (
                    from d in _context.OrderDetails
                    join v in _context.ProductVariantsNew on d.SkuId equals v.SkuId
                    join p in _context.ProductsNew on v.ProductId equals p.ProductId
                    where d.StoreOrderId == so.StoreOrderId
                    select p.ProductName
                ).FirstOrDefault(),

                OrderDate = o.OrderDate,
                Amount = so.StoreTotalAmount,

                //Amount = _context.OrderDetails
                //    .Where(d => d.StoreOrderId == so.StoreOrderId)
                //    .Sum(d => d.Quantity * d.Price),

                Status = sd.ShippingStatus
            })
            .ToListAsync();
    }

    // Update business address
    public async Task<bool> UpdateDefaultAddressAsync(UpdateDefaultAddressDto dto)
    {
        var register = await _context.BusinessRegisters
            .FirstOrDefaultAsync(r => r.BusRegId == dto.BusRegId);
        if (register == null) return false;

        // ---- register table ----
        if (!string.IsNullOrWhiteSpace(dto.Town)) register.Town = dto.Town.Trim();
        if (!string.IsNullOrWhiteSpace(dto.Address1)) register.Address1 = dto.Address1.Trim();
        if (!string.IsNullOrWhiteSpace(dto.BusinessCity)) register.BusinessCity = dto.BusinessCity.Trim();
        if (!string.IsNullOrWhiteSpace(dto.BusinessState)) register.BusinessState = dto.BusinessState.Trim();
        if (!string.IsNullOrWhiteSpace(dto.BusinessCountry)) register.BusinessCountry = dto.BusinessCountry.Trim();
        if (dto.PostalCode != null) register.PostalCode = dto.PostalCode.Trim();

        // ---- profile table: location = "Town, City, State, Country" ----
        var profile = await _context.BusinessProfiles
            .FirstOrDefaultAsync(p => p.BusRegId == dto.BusRegId);

        if (profile != null)
        {
            var parts = new[]
            {
            register.Town,
            register.BusinessCity,
            register.BusinessState,
            register.BusinessCountry
        }.Where(s => !string.IsNullOrWhiteSpace(s));

            var location = string.Join(", ", parts);

            // column is StringLength(255)
            profile.BusinessLocation = location.Length > 255 ? location[..255] : location;
        }

        // one save = both tables in one transaction
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<PickupNotificationInfo?> GetPickupNotificationInfoAsync(int storeOrderId)
    {
        var so = await _context.StoreOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.StoreOrderId == storeOrderId);
        if (so == null) return null;

        var order = await _context.Orders
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.OrderId == so.OrderId);
        if (order == null) return null;

        var store = await _context.BusinessRegisters
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.BusRegId == so.StoreId);
        if (store == null) return null;

        string? email, name;

        if (!order.IsGuestOrder)
        {
            var shopper = await _context.ShopperRegisters
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.ShopperRegId == order.ShopperRegId);
            email = shopper?.Email;
            name = shopper?.Username;
        }
        else
        {
            var guest = await _context.GuestRegisters
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.GuestRegId == order.GuestRegId);
            email = guest?.Email;
            name = guest?.Username;
        }

        var parts = new[]
        {
        store.Address1, store.Address2, store.Town,
        store.BusinessCity, store.BusinessState, store.BusinessCountry
    }.Where(p => !string.IsNullOrWhiteSpace(p));

        string storeAddress = string.Join(", ", parts);
        if (!string.IsNullOrWhiteSpace(store.PostalCode))
            storeAddress += " - " + store.PostalCode;

        return new PickupNotificationInfo
        {
            OrderId = order.OrderId,
            StoreOrderId = storeOrderId,
            ShopperRegId = order.IsGuestOrder ? null : order.ShopperRegId,
            Email = email,
            CustomerName = name,
            StoreName = store.BusinessName,
            StoreAddress = storeAddress,
            StorePhone = store.BusMobileNo
        };
    }

    public async Task AddShopperNotificationAsync(ShopperDBNotifications notification)
    {
        await _context.ShopperDBNotifications.AddAsync(notification);
    }

    public async Task MarkShippingDeliveredAsync(int storeOrderId)
    {
        var shipping = await _context.ShippingDetails
            .FirstOrDefaultAsync(s => s.StoreOrderId == storeOrderId);

        if (shipping == null)
            throw new Exception("Shipping details not found.");

        shipping.ShippingStatus = "Delivered";
        shipping.DeliveredDate = DateTime.UtcNow;  
    }

    public async Task<TransporterContactDto?> GetSamePincodeLocalTransporterAsync(int storeOrderId)
    {
        return await (
            from l in _context.OrderTransportLegs
            join t in _context.TransporterRegisters on l.TransporterRegId equals t.TransporterRegId
            where l.StoreOrderId == storeOrderId && l.LegType == "Local" && l.LegNumber == 1
            select new TransporterContactDto
            {
                TransporterRegId = t.TransporterRegId,
                Name = t.TransporterName,
                Email = t.Email                       
            })
            .AsNoTracking()
            .FirstOrDefaultAsync();
    }
}





