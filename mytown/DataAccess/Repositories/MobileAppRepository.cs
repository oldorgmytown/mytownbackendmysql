using Microsoft.EntityFrameworkCore;
using mytown.DataAccess.Interfaces;
using mytown.Models.DTO_s;
using mytown.Models.mytown.DataAccess;
using MyTown.Models;

namespace mytown.DataAccess.Repositories
{
    public class MobileAppRepository : IMobileAppRepository
    {
        private readonly AppDbContext _context;

        public MobileAppRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<PopularProductDto>> GetPopularProductsAsync()
        {
            // Step 1: Get Top 18 products by quantity sold
            var topProducts = await _context.OrderDetails
                .GroupBy(x => x.ProductId)
                .Select(g => new
                {
                    ProductId = g.Key,
                    TotalOrders = g.Sum(x => x.Quantity)
                })
                .OrderByDescending(x => x.TotalOrders)
                .Take(18)
                .ToListAsync();

            if (!topProducts.Any())
                return new List<PopularProductDto>();

            var topProductIds = topProducts
                .Select(x => x.ProductId)
                .ToList();

            // Step 2: Find best-selling variant for each product
            var bestVariants = await _context.OrderDetails
                .Where(x => topProductIds.Contains(x.ProductId))
                .GroupBy(x => new { x.ProductId, x.SkuId })
                .Select(g => new
                {
                    g.Key.ProductId,
                    g.Key.SkuId,
                    TotalSold = g.Sum(x => x.Quantity)
                })
                .ToListAsync();

            var bestVariantLookup = bestVariants
                .GroupBy(x => x.ProductId)
                .Select(g => g.OrderByDescending(x => x.TotalSold).First())
                .ToDictionary(x => x.ProductId, x => x.SkuId);

            // Step 3: Load products + store + variant data (NEW tables)
            var products = await (
                from p in _context.ProductsNew
                join b in _context.BusinessRegisters
                    on p.BusRegId equals b.BusRegId
                join v in _context.ProductVariantsNew
                    on p.ProductId equals v.ProductId
                where topProductIds.Contains((int)p.ProductId)
                select new
                {
                    Product = p,
                    Store = b,
                    Variant = v
                })
                .ToListAsync();

            // Rating and review count for the top products
            var topIdsLong = topProductIds.Select(id => (long)id).ToList();

            var reviewStats = await _context.Set<ProductReview>()
                .Where(r => topIdsLong.Contains(r.ProductId)
                            && r.Status == "Approved"
                            && r.Rating != null)
                .GroupBy(r => r.ProductId)
                .Select(g => new
                {
                    ProductId = g.Key,
                    Rating = g.Average(r => r.Rating),
                    Count = g.Count()
                })
                .ToDictionaryAsync(x => x.ProductId);

            // Step 4: Filter best variant in memory and map DTO
            var result = products
                .Where(x =>
                    bestVariantLookup.ContainsKey((int)x.Product.ProductId) &&
                    bestVariantLookup[(int)x.Product.ProductId] == (int)x.Variant.SkuId)
                .Select(x => new PopularProductDto
                {
                    ProductId = (int)x.Product.ProductId,
                    ProductName = x.Product.ProductName,

                    BusRegId = x.Store.BusRegId,
                    StoreName = x.Store.BusinessName,
                    StoreCity = $"{x.Store.BusinessCity}, {x.Store.BusinessState}",
                    StoreCountry = x.Store.BusinessCountry,

                    SkuId = (int)x.Variant.SkuId,

                    Cost = x.Variant.Price,
                    DiscountPrice = x.Variant.DiscountPrice,
                    DiscountPercent = x.Variant.Discount,

                    ImageName = _context.ProductVariantImagesNew
                        .Where(i => i.SkuId == x.Variant.SkuId)
                        .OrderBy(i => i.SortOrder)
                        .Select(i => i.FileName)
                        .FirstOrDefault(),

                    TotalOrders = topProducts
                        .First(tp => tp.ProductId == (int)x.Product.ProductId)
                        .TotalOrders,

                    Quantity = (int)x.Variant.StockQuantity,
                    VariantCount = products.Count(y => y.Product.ProductId == x.Product.ProductId)
                })
                .OrderByDescending(x => x.TotalOrders)
                .ToList();

            foreach (var item in result)
            {
                if (reviewStats.TryGetValue(item.ProductId, out var stats))
                {
                    item.Rating = Math.Round(stats.Rating ?? 0, 1);
                    item.ReviewCount = stats.Count;
                }
            }

            return result;
        }

        public async Task<List<PopularStoresDto>> GetPopularStoresAsync()
        {
            // Total quantity sold per store (no Take limit)
            var orderTotals = await _context.OrderDetails
                .GroupBy(x => x.StoreId)
                .Select(g => new
                {
                    StoreId = g.Key,
                    TotalOrders = g.Sum(x => x.Quantity)
                })
                .ToDictionaryAsync(x => x.StoreId, x => x.TotalOrders);

            // All stores
            var stores = await (
                from br in _context.BusinessRegisters
                join bp in _context.BusinessProfiles
                    on br.BusRegId equals bp.BusRegId
                join bc in _context.BusinessCategories
                    on bp.BusCatId equals bc.BusCatId
                select new
                {
                    br.BusRegId,
                    br.BusinessName,
                    bc.BusCatId,
                    bc.BusinessCategoryName,
                    bp.LogoPath,
                    bp.BannerPath,
                    bp.BusinessLocation
                })
                .ToListAsync();

            var result = stores
                .Select(x => new PopularStoresDto
                {
                    BusRegId = x.BusRegId,
                    StoreName = x.BusinessName,

                    BuscatId = x.BusCatId,
                    CategoryName = x.BusinessCategoryName,

                    StoreLogo = x.LogoPath,
                    StoreBanner = x.BannerPath,

                    Location = x.BusinessLocation,

                    TotalOrders = orderTotals.TryGetValue(x.BusRegId, out var total)
                        ? total
                        : 0
                })
                .OrderByDescending(x => x.TotalOrders)
                .ThenBy(x => x.StoreName)   // stable ordering for ties / zero-order stores
                .ToList();

            return result;
        }

        public async Task<List<TownStoreCountDto>> GetExploreTownsAsync()
        {
            var result = await _context.BusinessRegisters
                .Where(x => !string.IsNullOrEmpty(x.Town))
                .GroupBy(x => new
                {
                    x.Town,
                    x.BusinessCountry
                })
                .Select(g => new TownStoreCountDto
                {
                    TownName = g.Key.Town,
                    CountryName = g.Key.BusinessCountry,
                    StoreCount = g.Count()
                })
                .OrderByDescending(x => x.StoreCount)
                .ToListAsync();

            return result;
        }

        public async Task<List<AvailableTransporterDto>> GetAvailableTransportersAsync(
            string startTown,
            string startCity,
            string destinationTown,
            string destinationCity)
        {
            return await (
                from tp in _context.TransporterTravelPlans
                join tr in _context.TransporterRegisters
                    on tp.TransporterRegId equals tr.TransporterRegId
                where tp.IsActive
                      && tp.PlanStatus == "Available"
                      && tp.StartTown == startTown
                      && tp.StartCity == startCity
                      && tp.DestinationTown == destinationTown
                      && tp.DestinationCity == destinationCity
                orderby tp.StartDate
                select new AvailableTransporterDto
                {
                    PlanId = tp.PlanId,
                    TransporterRegId = tp.TransporterRegId,

                    TransporterName = tr.TransporterName,

                    VehicleType = tp.VehicleType,
                    VehicleName = tp.VehicleName,

                    StartTown = tp.StartTown,
                    StartCity = tp.StartCity,
                    StartState = tp.StartState,
                    StartCountry = tp.StartCountry,

                    DestinationTown = tp.DestinationTown,
                    DestinationCity = tp.DestinationCity,
                    DestinationState = tp.DestinationState,
                    DestinationCountry = tp.DestinationCountry,
                    StartDate = tp.StartDate,
                    ArrivalDate = tp.ArrivalDate,

                    MaxWeightKg = tp.MaxWeightKg,

                    PreferredContact = tp.PreferredContact,
                    PreferredRoute = tp.PreferredRoute
                })
                .ToListAsync();
        }

        public async Task<List<TownListDto>> GetTownListByCityAsync(string city)
        {
            var stores = await _context.BusinessRegisters
                .Join(_context.BusinessProfiles,
                    br => br.BusRegId,
                    bp => bp.BusRegId,
                    (br, bp) => new { br, bp })
                .Where(x =>
                    x.br.BusinessCity.ToLower() == city.ToLower() &&
                    x.bp.ProfileStatus.ToLower() == "approved" &&
                    !string.IsNullOrWhiteSpace(x.br.Town))
                .Select(x => new
                {
                    Town = x.br.Town.Trim(),
                    BusinessName = x.br.BusinessName
                })
                .ToListAsync();

            var result = stores
                .GroupBy(x => x.Town.ToLower())
                .Select(g => new TownListDto
                {
                    TownName = g.First().Town,
                    ActiveStoreCount = g.Count(),
                    PopularStores = g
                        .Select(x => x.BusinessName)
                        .Distinct()
                        .ToList()
                })
                .OrderByDescending(x => x.ActiveStoreCount)
                .ToList();

            return result;
        }

        public async Task<List<AllProductsDto>> GetAllProductsAsync()
        {
            var result = await (
                from p in _context.ProductsNew
                join b in _context.BusinessRegisters
                    on p.BusRegId equals b.BusRegId
                join v in _context.ProductVariantsNew
                    on p.ProductId equals v.ProductId
                where p.IsActive
                      && p.ProductStatus == "ACTIVE"
                select new AllProductsDto
                {
                    ProductId = (int)p.ProductId,
                    ProductName = p.ProductName,

                    BusRegId = b.BusRegId,
                    StoreName = b.BusinessName,
                    StoreCity = $"{b.BusinessCity}, {b.BusinessState}",
                    StoreCountry = b.BusinessCountry,

                    SkuId = (int)v.SkuId,

                    Cost = v.Price,
                    DiscountPrice = v.DiscountPrice,
                    DiscountPercent = v.Discount,

                    ImageName = _context.ProductVariantImagesNew
                        .Where(i => i.SkuId == v.SkuId)
                        .OrderBy(i => i.SortOrder)
                        .Select(i => i.FileName)
                        .FirstOrDefault(),

                    ProductDescription = p.ProductDescription,
                    AvailableQuantity = (int)v.StockQuantity
                })
                .ToListAsync();

            return result;
        }

        public async Task<List<AllProductsDto>> GetProductsBySubCategoryAsync(int subCategoryId)
        {
            var result = await (
                from p in _context.ProductsNew
                join b in _context.BusinessRegisters
                    on p.BusRegId equals b.BusRegId
                join v in _context.ProductVariantsNew
                    on p.ProductId equals v.ProductId
                where p.ProdSubcatId == subCategoryId
                      && p.IsActive
                      && p.ProductStatus == "ACTIVE"
                select new AllProductsDto
                {
                    ProductId = (int)p.ProductId,
                    ProductName = p.ProductName,

                    BusRegId = b.BusRegId,
                    StoreName = b.BusinessName,
                    StoreCity = $"{b.BusinessCity}, {b.BusinessState}",
                    StoreCountry = b.BusinessCountry,

                    SkuId = (int)v.SkuId,

                    Cost = v.Price,
                    DiscountPrice = v.DiscountPrice,
                    DiscountPercent = v.Discount,

                    ImageName = _context.ProductVariantImagesNew
                        .Where(i => i.SkuId == v.SkuId)
                        .OrderBy(i => i.SortOrder)
                        .Select(i => i.FileName)
                        .FirstOrDefault(),

                    ProductDescription = p.ProductDescription,

                    AvailableQuantity = (int)v.StockQuantity
                })
                .ToListAsync();

            return result;
        }

        public async Task<List<StoreBySubCategoryDto>> GetStoresBySubCategoryAsync(int prodSubcatId)
        {
            var result = await (
                from p in _context.ProductsNew
                join br in _context.BusinessRegisters
                    on p.BusRegId equals br.BusRegId
                join bp in _context.BusinessProfiles
                    on br.BusRegId equals bp.BusRegId
                where p.ProdSubcatId == prodSubcatId
                      && p.IsActive
                select new StoreBySubCategoryDto
                {
                    BusRegId = br.BusRegId,

                    StoreName = br.BusinessName,
                    StoreCity = br.BusinessCity,
                    StoreState = br.BusinessState,
                    StoreCountry = br.BusinessCountry,

                    StorePhone = br.BusMobileNo,
                    StoreEmail = br.BusEmail,

                    StoreLogo = bp.LogoPath,
                    StoreBanner = bp.BannerPath,

                    StoreDescription = bp.BusinessAbout,
                    StoreLocation = bp.BusinessLocation
                })
                .Distinct()
                .ToListAsync();

            return result;
        }

        public async Task<List<PopularCityDto>> GetPopularCitiesAsync()
        {
            var storeIds = await _context.BusinessProfiles
                .Where(p => p.ProfileStatus == "Approved")
                .Select(p => p.BusRegId)
                .ToListAsync();

            var services = await _context.ServiceProfiles
                .Where(s => s.Status == "Approved")
                .Select(s => new { s.BusRegId, s.ServiceAvailableLocations })
                .ToListAsync();

            var approvedIds = storeIds.Union(services.Select(s => s.BusRegId)).ToList();

            var businesses = await _context.BusinessRegisters
                .Where(b => approvedIds.Contains(b.BusRegId))
                .Select(b => new { b.BusRegId, b.Town, b.BusinessCity, b.BusinessState, b.BusinessCountry })
                .ToListAsync();

            static bool Has(string? value, string text) =>
                value != null && value.Contains(text, StringComparison.OrdinalIgnoreCase);

            var cities = businesses
                .Where(b => !string.IsNullOrWhiteSpace(b.BusinessCity))
                .GroupBy(b => new
                {
                    City = b.BusinessCity.Trim().ToLower(),
                    Country = (b.BusinessCountry ?? "").Trim().ToLower()
                })
                .Select(g =>
                {
                    var city = g.First().BusinessCity.Trim();

                    // same rule as /search/town-listing
                    var count = businesses.Count(b =>
                        Has(b.Town, city) ||
                        Has(b.BusinessCity, city) ||
                        Has(b.BusinessState, city) ||
                        services.Any(s => s.BusRegId == b.BusRegId && Has(s.ServiceAvailableLocations, city)));

                    return new PopularCityDto
                    {
                        City = city,
                        Country = g.First().BusinessCountry?.Trim(),
                        StoreCount = count,
                        TownCount = g.Select(x => x.Town?.Trim().ToLower()).Distinct().Count()
                    };
                })
                .OrderByDescending(x => x.StoreCount)
                .Take(12)
                .ToList();

            // Add the image file name to each city
            var images = await _context.CityImages.ToListAsync();

            foreach (var c in cities)
            {
                c.ImageFileName = images
                    .FirstOrDefault(i =>
                        string.Equals(i.City?.Trim(), c.City?.Trim(), StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(i.Country?.Trim(), c.Country?.Trim(), StringComparison.OrdinalIgnoreCase))
                    ?.ImageFileName;
            }

            return cities;
        }

        public async Task<List<LocationImageDto>> GetLocationImagesAsync()
        {
            return await _context.LocationImages
                .Where(x => x.IsActive)
                .Select(x => new LocationImageDto
                {
                    Id = x.Id,
                    Country = x.Country,
                    StateName = x.StateName,
                    City = x.City,
                    Image = x.Image
                })
                .ToListAsync();
        }

        public async Task<List<LocationImageDto>> GetLocationImageCountriesAsync()
        {
            return await _context.LocationImages
                .Where(x => x.IsActive)
                .GroupBy(x => x.Country)
                .Select(g => new LocationImageDto
                {
                    Id = g.FirstOrDefault().Id,
                    Country = g.Key,
                    Image = g.FirstOrDefault().Image
                })
                .ToListAsync();
        }

        public async Task<List<LocationImageDto>> GetLocationImageCitiesAsync()
        {
            return await _context.LocationImages
                .Where(x => x.IsActive)
                .GroupBy(x => x.City)
                .Select(g => new LocationImageDto
                {
                    Id = g.FirstOrDefault().Id,
                    City = g.Key,
                    Country = g.FirstOrDefault().Country,
                    Image = g.FirstOrDefault().Image
                })
                .ToListAsync();
        }

        public async Task<List<MainCategoryDto>> GetMainCategoriesAsync()
        {
            return await _context.BusinessCategories
                .OrderBy(x => x.BusCatId)
                .Select(x => new MainCategoryDto
                {
                    BusCatId = x.BusCatId,
                    CategoryName = x.BusinessCategoryName,
                    ImageFileName = x.BusinessCategoryImage
                })
                .ToListAsync();
        }

        public async Task<List<CountryDto>> GetAllCountriesAsync()
        {
            var result = await (
                from li in _context.LocationImages
                join br in _context.BusinessRegisters
                    on li.Country equals br.BusinessCountry into stores
                group new { li, stores } by li.Country into g
                select new CountryDto
                {
                    Country = g.Key,
                    ImageUrl = g.First().li.Image,
                    StoreCount = g.SelectMany(x => x.stores)
                                  .Select(x => x.BusRegId)
                                  .Distinct()
                                  .Count()
                })
                .ToListAsync();

            return result;
        }
    }
}