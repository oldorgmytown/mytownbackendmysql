using MailKit.Search;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using mytown.DataAccess.Interfaces;
using mytown.DTOs;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Models.mytown.DataAccess;
using MyTown.Models;
using System.Diagnostics.Metrics;
using System.Linq.Expressions;

namespace mytown.DataAccess.Repositories
{
    public class SearchRepository : ISearchRepository
    {
        private readonly AppDbContext _context;

        public SearchRepository(AppDbContext context)
        {
            _context = context;
        }

        // API to get list of products based on location and category, subcategory and product search
        public List<Products> SearchBusinessesWithProducts(string locationQuery, string productQuery)
        {
            if (string.IsNullOrEmpty(productQuery))
                return new List<Products>();

            List<int> filteredBusinesses = new List<int>();

            if (!string.IsNullOrEmpty(locationQuery))
            {
                filteredBusinesses = _context.BusinessRegisters
                    .Where(b =>
                        b.Town.Contains(locationQuery) ||
                        b.BusinessCity.Contains(locationQuery) ||
                        b.BusinessState.Contains(locationQuery) ||
                        b.BusinessCountry.Contains(locationQuery) ||
                        b.Address1.Contains(locationQuery) ||
                        b.Address2.Contains(locationQuery)
                    )
                    .Select(b => b.BusRegId)
                    .ToList();

                if (!filteredBusinesses.Any())
                    return new List<Products>();
            }

            var matchingCategories = _context.BusinessCategories
                .Where(c => c.BusinessCategoryName.Contains(productQuery))
                .Select(c => c.BusCatId)
                .ToList();

            var matchingSubCategories = _context.product_sub_categories
                .Where(sc => sc.ProdSubcatName.Contains(productQuery))
                .Select(sc => sc.ProdSubcatId)
                .ToList();

            var productsQuery = _context.products.AsQueryable();

            if (!string.IsNullOrEmpty(locationQuery))
            {
                productsQuery = productsQuery.Where(p => filteredBusinesses.Contains(p.BusRegId));
            }

            productsQuery = productsQuery.Where(p =>
                matchingCategories.Contains(p.BuscatId) ||
                matchingSubCategories.Contains(p.ProdSubcatId) ||
                p.ProductName.Contains(productQuery) ||
                p.ProductSubject.Contains(productQuery) ||
                p.ProductDescription.Contains(productQuery)
            );

            return productsQuery.ToList();
        }

        // Search from location and product/category and get the matching store details
        public async Task<List<BusinessProfile>> SearchBusinessesAsync(string location, string categoryProduct)
        {
            var productResults = new List<Products>();
            var busRegIds = new List<int>();
            var businessesByLocation = new List<BusinessRegister>();
            var businessesByCategoryProduct = new List<BusinessRegister>();

            if (!string.IsNullOrEmpty(categoryProduct) && categoryProduct != "null")
            {
                var subCategory = await _context.product_sub_categories
                    .Where(psc => psc.ProdSubcatName.Contains(categoryProduct))
                    .FirstOrDefaultAsync();

                if (subCategory != null)
                {
                    productResults = await _context.products
                        .Where(p => p.ProdSubcatId == subCategory.ProdSubcatId)
                        .ToListAsync();

                    busRegIds.AddRange(productResults.Select(p => p.BusRegId).Distinct());
                }
                else
                {
                    var category = await _context.BusinessCategories
                        .Where(c => c.BusinessCategoryName.Contains(categoryProduct))
                        .FirstOrDefaultAsync();

                    if (category != null)
                    {
                        productResults = await _context.products
                            .Where(p => p.BuscatId == category.BusCatId)
                            .ToListAsync();

                        busRegIds.AddRange(productResults.Select(p => p.BusRegId).Distinct());
                    }
                    else
                    {
                        productResults = await _context.products
                            .Where(p => p.ProductName.Contains(categoryProduct) ||
                                        p.ProductSubject.Contains(categoryProduct) ||
                                        p.ProductDescription.Contains(categoryProduct))
                            .ToListAsync();

                        busRegIds.AddRange(productResults.Select(p => p.BusRegId).Distinct());
                    }
                }
            }

            if (!string.IsNullOrEmpty(location) && location != "null")
            {
                businessesByLocation = await _context.BusinessRegisters
                    .Where(br => br.Town.Contains(location) ||
                                 br.BusinessCity.Contains(location) ||
                                 br.BusinessState.Contains(location) ||
                                 br.BusinessCountry.Contains(location))
                    .ToListAsync();
            }

            if (busRegIds.Any())
            {
                businessesByCategoryProduct = await _context.BusinessRegisters
                    .Where(br => busRegIds.Contains(br.BusRegId))
                    .ToListAsync();
            }

            List<BusinessRegister> combinedResults;

            if (!string.IsNullOrEmpty(location) && !string.IsNullOrEmpty(categoryProduct) && categoryProduct != "null")
            {
                combinedResults = businessesByLocation
                    .Where(loc => businessesByCategoryProduct.Any(cat => cat.BusRegId == loc.BusRegId))
                    .ToList();
            }
            else if (!string.IsNullOrEmpty(location) && (string.IsNullOrEmpty(categoryProduct) || categoryProduct == "null"))
            {
                combinedResults = businessesByLocation;
            }
            else if (string.IsNullOrEmpty(location) || location == "null")
            {
                combinedResults = businessesByCategoryProduct;
            }
            else
            {
                combinedResults = new List<BusinessRegister>();
            }

            var result = new List<BusinessProfile>();

            foreach (var business in combinedResults)
            {
                var profile = await _context.BusinessProfiles
                    .FirstOrDefaultAsync(bp => bp.BusRegId == business.BusRegId);

                if (profile != null)
                {
                    result.Add(profile);
                }
            }

            return result;
        }

        // Get profiles based on location search
        public List<BusinessProfile> GetBusinessProfilesByLocation(string location)
        {
            var query =
                from bp in _context.BusinessProfiles
                where bp.BusinessLocation.Contains(location)
                && bp.ProfileStatus == "approved"
                select new
                {
                    BusinessProfile = bp,
                    TotalPurchases = (from o in _context.OrderDetails
                                      join pr in _context.products on o.ProductId equals pr.ProductId
                                      where pr.BusRegId == bp.BusRegId
                                      select (int?)o.Quantity).Sum() ?? 0
                };

            var orderedProfiles = query
                .OrderByDescending(x => x.TotalPurchases)
                .Select(x => x.BusinessProfile)
                .ToList();

            return orderedProfiles;
        }

        // stores and profiles based on both search bars - location (optional), search term for product n store
        public SearchResultDto GetBusinessProfilesAndProductsBySearchTerm(string searchTerm, string? locationQuery = null)
        {
            var matchingBusCatIds = _context.BusinessCategories
                .Where(bc => bc.BusinessCategoryName.Contains(searchTerm))
                .Select(bc => bc.BusCatId);

            var businessIds = _context.products
                .Where(p => matchingBusCatIds.Contains(p.BuscatId))
                .Select(p => p.BusRegId)
                .Distinct();

            if (!businessIds.Any())
            {
                var matchingSubcatIds = _context.product_sub_categories
                    .Where(sc => sc.ProdSubcatName.Contains(searchTerm))
                    .Select(sc => sc.ProdSubcatId);

                businessIds = _context.products
                    .Where(p => matchingSubcatIds.Contains(p.ProdSubcatId))
                    .Select(p => p.BusRegId)
                    .Distinct();
            }

            if (!businessIds.Any())
            {
                businessIds = _context.products
                    .Where(p =>
                        p.ProductName.Contains(searchTerm) ||
                        p.ProductSubject.Contains(searchTerm) ||
                        p.ProductDescription.Contains(searchTerm))
                    .Select(p => p.BusRegId)
                    .Distinct();
            }

            var skuBusinessIds = _context.Sku_ProductVariants
                .Include(v => v.Product)
                .Where(v =>
                    v.Color.Contains(searchTerm) ||
                    (v.Size != null && v.Size.SizeName.Contains(searchTerm)))
                .Select(v => v.Product.BusRegId)
                .Distinct();

            businessIds = businessIds.Union(skuBusinessIds);

            if (!string.IsNullOrEmpty(locationQuery))
            {
                var locationBusinessIds = _context.BusinessRegisters
                    .Where(b =>
                        (b.Town != null && b.Town.Contains(locationQuery)) ||
                        (b.BusinessCity != null && b.BusinessCity.Contains(locationQuery)) ||
                        (b.BusinessState != null && b.BusinessState.Contains(locationQuery)) ||
                        (b.BusinessCountry != null && b.BusinessCountry.Contains(locationQuery)) ||
                        (b.Address1 != null && b.Address1.Contains(locationQuery)) ||
                        (b.Address2 != null && b.Address2.Contains(locationQuery)))
                    .Select(b => b.BusRegId);

                businessIds = businessIds.Intersect(locationBusinessIds);
            }

            var businessIdList = businessIds.ToList();

            var stores = _context.BusinessProfiles
                .Where(bp => businessIdList.Contains(bp.BusRegId))
                .ToList();

            var products = _context.products
                .Where(p => businessIdList.Contains(p.BusRegId) &&
                    (p.ProductName.Contains(searchTerm) ||
                     p.ProductSubject.Contains(searchTerm) ||
                     p.ProductDescription.Contains(searchTerm) ||
                     p.Sku_ProductVariants.Any(v =>
                         v.Color.Contains(searchTerm) ||
                         (v.Size != null && v.Size.SizeName.Contains(searchTerm)))))
                .Include(p => p.Sku_ProductVariants)
                    .ThenInclude(v => v.Images)
                .Select(p => new ProdcVariantforShopperDto
                {
                    ProductId = p.ProductId,
                    BusRegId = p.BusRegId,
                    BusinessName = p.BusinessRegister.BusinessName,
                    BuscatId = p.BuscatId,
                    ProdcatId = p.ProdSubcatId,
                    ProductName = p.ProductName,
                    ProductDescription = p.ProductDescription,
                    SupplierName = p.SupplierName,
                    Variants = p.Sku_ProductVariants
                        .Select(v => new Sku_ProductVariantDto
                        {
                            SkuId_Productvariant = v.SkuId,
                            ProductId = v.ProductId,
                            Color = v.Color,
                            SizeId = v.SizeId,
                            SizeName = v.Size != null ? v.Size.SizeName : null,
                            Sku_Cost = v.Sku_Cost,
                            DiscountPrice = v.DiscountPrice,
                            Quantity = v.Quantity,
                            Length = v.Length,
                            Width = v.Width,
                            Height = v.Height,
                            Weight = v.Weight,
                            Discount = v.Discount,
                            Images = v.Images
                                .OrderBy(i => i.SortOrder)
                                .Select(i => new ProductImageDto
                                {
                                    FileName = i.FileName,
                                    SortOrder = i.SortOrder
                                })
                                .ToList()
                        })
                        .ToList()
                })
                .ToList();

            var colors = products
                .SelectMany(p => p.Variants)
                .Where(v => !string.IsNullOrEmpty(v.Color))
                .Select(v => v.Color!)
                .Distinct()
                .ToList();

            return new SearchResultDto
            {
                Stores = stores,
                Products = products,
                Colors = colors,
                StoreCount = stores.Count,
                ProductCount = products.Count
            };
        }

        // Fetch Business Profiles and Products based on Product & Location Search Terms
        public SearchResultDto GetBusinessProfilesAndProductsByProductAndLocation(string productSearchTerm, string locationSearchTerm)
        {
            var matchingBusCatIds = _context.BusinessCategories
                .Where(bc => bc.BusinessCategoryName.Contains(productSearchTerm))
                .Select(bc => bc.BusCatId)
                .ToList();

            var businessIds = _context.products
                .Where(p => matchingBusCatIds.Contains(p.BuscatId))
                .Select(p => p.BusRegId)
                .Distinct()
                .ToList();

            if (!businessIds.Any())
            {
                var matchingSubcatIds = _context.product_sub_categories
                    .Where(sc => sc.ProdSubcatName.Contains(productSearchTerm))
                    .Select(sc => sc.ProdSubcatId)
                    .ToList();

                businessIds = _context.products
                    .Where(p => matchingSubcatIds.Contains(p.ProdSubcatId))
                    .Select(p => p.BusRegId)
                    .Distinct()
                    .ToList();
            }

            if (!businessIds.Any())
            {
                businessIds = _context.products
                    .Where(p =>
                        p.ProductName.Contains(productSearchTerm) ||
                        p.ProductSubject.Contains(productSearchTerm) ||
                        p.ProductDescription.Contains(productSearchTerm))
                    .Select(p => p.BusRegId)
                    .Distinct()
                    .ToList();
            }

            var finalBusinessIds = _context.BusinessProfiles
                .Where(bp => businessIds.Contains(bp.BusRegId) &&
                             bp.BusinessLocation.Contains(locationSearchTerm))
                .Select(bp => bp.BusRegId)
                .ToList();

            var stores = _context.BusinessProfiles
                .Where(bp => finalBusinessIds.Contains(bp.BusRegId) && bp.ProfileStatus == "approved")
                .ToList();

            var products = _context.products
                .Where(p => finalBusinessIds.Contains(p.BusRegId) &&
                    (p.ProductName.Contains(productSearchTerm) ||
                     p.ProductSubject.Contains(productSearchTerm) ||
                     p.ProductDescription.Contains(productSearchTerm) ||
                     p.Sku_ProductVariants.Any(v =>
                         v.Color.Contains(productSearchTerm) ||
                         (v.Size != null && v.Size.SizeName.Contains(productSearchTerm)))))
                .Include(p => p.Sku_ProductVariants)
                    .ThenInclude(v => v.Images)
                .Select(p => new ProdcVariantforShopperDto
                {
                    ProductId = p.ProductId,
                    BusRegId = p.BusRegId,
                    BusinessName = p.BusinessRegister.BusinessName,
                    BuscatId = p.BuscatId,
                    ProdcatId = p.ProdSubcatId,
                    ProductName = p.ProductName,
                    ProductDescription = p.ProductName,
                    SupplierName = p.SupplierName,
                    Variants = p.Sku_ProductVariants
                        .Select(v => new Sku_ProductVariantDto
                        {
                            SkuId_Productvariant = v.SkuId,
                            ProductId = v.ProductId,
                            Color = v.Color,
                            SizeId = v.SizeId,
                            SizeName = v.Size != null ? v.Size.SizeName : null,
                            Sku_Cost = v.Sku_Cost,
                            DiscountPrice = v.DiscountPrice,
                            Quantity = v.Quantity,
                            Length = v.Length,
                            Width = v.Width,
                            Height = v.Height,
                            Weight = v.Weight,
                            Discount = v.Discount,
                            Images = v.Images
                                .OrderBy(i => i.SortOrder)
                                .Select(i => new ProductImageDto
                                {
                                    FileName = i.FileName,
                                    SortOrder = i.SortOrder
                                })
                                .ToList()
                        })
                        .ToList()
                })
                .ToList();

            var colors = products
                .SelectMany(p => p.Variants)
                .Where(v => !string.IsNullOrEmpty(v.Color))
                .Select(v => v.Color!)
                .Distinct()
                .ToList();

            return new SearchResultDto
            {
                Stores = stores,
                Products = products,
                Colors = colors,
                StoreCount = stores.Count,
                ProductCount = products.Count
            };
        }

        public async Task<IEnumerable<ProductSubCategory>> GetProductSubCategoriesByLocationAsync(string location)
        {
            var busCatIds = await _context.BusinessProfiles
                .Where(bp => bp.BusinessLocation != null &&
                             bp.BusinessLocation.Contains(location))
                .Select(bp => bp.BusCatId)
                .Distinct()
                .ToListAsync();

            if (!busCatIds.Any())
                return new List<ProductSubCategory>();

            var subCategories = await _context.product_sub_categories
                .Where(sc => busCatIds.Contains(sc.BuscatId))
                .Select(sc => new ProductSubCategory
                {
                    ProdSubcatId = sc.ProdSubcatId,
                    ProdSubcatName = sc.ProdSubcatName,
                    ProdSubcatImage = sc.ProdSubcatImage,
                    BuscatId = sc.BuscatId
                })
                .ToListAsync();

            return subCategories;
        }

        public async Task<IEnumerable<BusinessCategory>> GetBusinessCategoriesByLocationAsync(string location)
        {
            var busCatIds = await _context.BusinessProfiles
                .Where(bp => bp.BusinessLocation != null &&
                             bp.BusinessLocation.Contains(location))
                .Select(bp => bp.BusCatId)
                .Distinct()
                .ToListAsync();

            if (!busCatIds.Any())
                return new List<BusinessCategory>();

            var categories = await _context.BusinessCategories
                .Where(bc => busCatIds.Contains(bc.BusCatId))
                .Select(bc => new BusinessCategory
                {
                    BusCatId = bc.BusCatId,
                    BusinessCategoryName = bc.BusinessCategoryName
                })
                .ToListAsync();

            return categories;
        }

        public List<BusinessProfile> GetBusinessProfilesByFilters(string? searchTerm, string? locationQuery)
        {
            IQueryable<int> businessIds = Enumerable.Empty<int>().AsQueryable();

            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                searchTerm = searchTerm.Trim();

                var storeNameIds = _context.BusinessRegisters
                    .Where(b => b.BusinessName.Contains(searchTerm))
                    .Select(b => b.BusRegId);

                var categoryIds = _context.BusinessCategories
                    .Where(c => c.BusinessCategoryName.Contains(searchTerm))
                    .Select(c => c.BusCatId);

                var categoryBusinessIds = _context.ProductsNew
                    .Where(p => categoryIds.Contains((int)p.BusCatId))
                    .Select(p => p.BusRegId);

                var subcategoryIds = _context.product_sub_categories
                    .Where(sc => sc.ProdSubcatName.Contains(searchTerm))
                    .Select(sc => sc.ProdSubcatId);

                var subcategoryBusinessIds = _context.ProductsNew
                    .Where(p => subcategoryIds.Contains((int)p.ProdSubcatId))
                    .Select(p => p.BusRegId);

                var productFieldBusinessIds = _context.ProductsNew
                    .Where(p =>
                        p.ProductName.Contains(searchTerm) ||                      
                        p.ProductDescription.Contains(searchTerm))
                    .Select(p => p.BusRegId);

                //var skuBusinessIds = _context.ProductVariantsNew
                //    .Where(v =>
                //        v.Color.Contains(searchTerm) ||
                //        (v.Size != null && v.Size.SizeName.Contains(searchTerm)))
                //    .Select(v => v.Product.BusRegId);


                var attributeBusinessIds = _context.ProductVariantAttributesNew
    .Where(a =>
        a.AttributeValue != null &&
        EF.Functions.Like(a.AttributeValue, $"%{searchTerm}%"))
    .Select(a => a.Variant.Product.BusRegId);
                businessIds = storeNameIds
                    .Union(categoryBusinessIds)
                    .Union(subcategoryBusinessIds)
                    .Union(productFieldBusinessIds)
                    .Union(attributeBusinessIds)
                    .Distinct();
            }

            if (!string.IsNullOrWhiteSpace(locationQuery))
            {
                locationQuery = locationQuery.Trim();

                var locationBusinessIds = _context.BusinessRegisters
                    .Where(b =>
                            b.Town.ToLower().Contains(locationQuery.ToLower()) ||
                            b.BusinessCity.ToLower().Contains(locationQuery.ToLower()) ||
                            b.BusinessState.ToLower().Contains(locationQuery.ToLower()) ||
                            b.BusinessCountry.ToLower().Contains(locationQuery.ToLower()) ||
                        (b.Address1 != null && b.Address1.Contains(locationQuery)) ||
                        (b.Address2 != null && b.Address2.Contains(locationQuery)))
                    .Select(b => b.BusRegId);

                if (string.IsNullOrWhiteSpace(searchTerm))
                {
                    businessIds = locationBusinessIds;
                }
                else
                {
                    businessIds = businessIds.Intersect(locationBusinessIds);
                }
            }

            var businessProfiles = _context.BusinessProfiles
      .Where(bp =>
          businessIds.Contains(bp.BusRegId) &&
          bp.ProfileStatus.ToLower() == "approved")
      .ToList();

            // =========================================================
            // RATING / REVIEW / CONNECTION STATS
            // =========================================================

            var busRegIds = businessProfiles
                .Select(b => b.BusRegId)
                .Distinct()
                .ToList();

            // Reviews: approved experiences that have a rating
            var reviewStats = _context.ShopperExperiences
                .Where(e =>
                    busRegIds.Contains(e.BusRegId) &&
                    e.Status == "Approved" &&
                    e.Rating != null)
                .GroupBy(e => e.BusRegId)
                .Select(g => new
                {
                    BusRegId = g.Key,
                    ReviewCount = g.Count(),
                    AverageRating = g.Average(x => x.Rating)
                })
                .ToDictionary(x => x.BusRegId);

            // Connections: active only
            var connectionStats = _context.BusinessConnections
                .Where(c => busRegIds.Contains(c.BusRegId) && c.Status)
                .GroupBy(c => c.BusRegId)
                .Select(g => new { BusRegId = g.Key, Count = g.Count() })
                .ToDictionary(x => x.BusRegId, x => x.Count);

            foreach (var bp in businessProfiles)
            {
                if (reviewStats.TryGetValue(bp.BusRegId, out var r))
                {
                    bp.ReviewCount = r.ReviewCount;
                    bp.AverageRating = Math.Round(r.AverageRating ?? 0, 1);
                }
                bp.ConnectionCount = connectionStats.GetValueOrDefault(bp.BusRegId);
            }

            // =========================================================
            // ORDER: highest connection count first
            // (ties -> higher rating, then more reviews, then name)
            // =========================================================

            return businessProfiles
                .OrderByDescending(bp => bp.ConnectionCount)
                .ThenByDescending(bp => bp.AverageRating)
                .ThenByDescending(bp => bp.ReviewCount)
                .ThenBy(bp => bp.BusinessName)
                .ToList();
        }

        public async Task<IEnumerable<BusinessCategory>> GetBusinessCategoriesByProductAsync(string productName)
        {
            if (string.IsNullOrWhiteSpace(productName))
                return new List<BusinessCategory>();

            var busCatIds = await _context.products
                .Where(p => p.ProductName.Contains(productName) ||
                            p.ProductSubject.Contains(productName))
                .Select(p => p.BusRegId)
                .Distinct()
                .Join(_context.BusinessProfiles,
                      productStoreId => productStoreId,
                      store => store.BusRegId,
                      (productStoreId, store) => store.BusCatId)
                .Distinct()
                .ToListAsync();

            if (!busCatIds.Any())
                return new List<BusinessCategory>();

            var categories = await _context.BusinessCategories
                .Where(bc => busCatIds.Contains(bc.BusCatId))
                .Select(bc => new BusinessCategory
                {
                    BusCatId = bc.BusCatId,
                    BusinessCategoryName = bc.BusinessCategoryName
                })
                .ToListAsync();

            return categories;
        }
        //1-12-26

        public async Task<BusinessAndServiceSearchResultsDto> GetBusinessAndServiceSearchResults(
    string? searchTerm,
    string? town,
    string? city,
    string? state,
    string? country)
        {
            // Safe empty EF query (instead of an in-memory Enumerable.Empty)
            IQueryable<int> businessIds = _context.BusinessRegisters
                .Where(b => false)
                .Select(b => b.BusRegId);

            IQueryable<int> serviceBusinessIds = _context.BusinessRegisters
                .Where(b => false)
                .Select(b => b.BusRegId);

            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                searchTerm = searchTerm.Trim();

                var storeNameIds = _context.BusinessRegisters
                    .Where(b => EF.Functions.Like(b.BusinessName, $"%{searchTerm}%"))
                    .Select(b => b.BusRegId);

                // ==============================
                // CATEGORY SEARCH
                // ==============================

                var categoryIds = _context.BusinessCategories
                    .Where(c => EF.Functions.Like(
                        c.BusinessCategoryName,
                        $"%{searchTerm}%"))
                    .Select(c => (long)c.BusCatId);

                var categoryBusinessIds = _context.ProductsNew
                    .Where(p => p.BusCatId.HasValue &&
                                categoryIds.Contains(p.BusCatId.Value))
                    .Select(p => p.BusRegId);

                // ==============================
                // SUBCATEGORY SEARCH
                // ==============================

                var subcategoryIds = _context.product_sub_categories
                    .Where(sc => EF.Functions.Like(
                        sc.ProdSubcatName,
                        $"%{searchTerm}%"))
                    .Select(sc => sc.ProdSubcatId);

                //var subcategoryBusinessIds = _context.ProductsNew
                //    .Where(p => p.ProdSubcatId.HasValue &&
                //                subcategoryIds.Contains(p.ProdSubcatId.Value))
                //    .Select(p => p.BusRegId);

                // ==============================
                // PRODUCT NAME / DESCRIPTION
                // ==============================

                var productFieldBusinessIds = _context.ProductsNew
                    .Where(p =>
                        EF.Functions.Like(
                            p.ProductName,
                            $"%{searchTerm}%")
                        ||
                        EF.Functions.Like(
                            p.ProductDescription,
                            $"%{searchTerm}%"))
                    .Select(p => p.BusRegId);

                // ==============================
                // VARIANT / BRAND SEARCH
                // ==============================

                var variantBusinessIds = _context.ProductVariantsNew
                    .Where(v =>
                        v.Brand != null &&
                        EF.Functions.Like(
                            v.Brand,
                            $"%{searchTerm}%"))
                    .Select(v => v.Product.BusRegId);

                // ==============================
                // ATTRIBUTE VALUE SEARCH
                // ==============================

                var attributeBusinessIds = _context.ProductVariantAttributesNew
                    .Where(va =>
                        va.AttributeValue != null &&
                        EF.Functions.Like(
                            va.AttributeValue,
                            $"%{searchTerm}%"))
                    .Select(va => va.Variant.Product.BusRegId);

                // ==============================
                // COMBINE PRODUCT SEARCH
                // ==============================

                businessIds = storeNameIds
                    .Union(categoryBusinessIds)
                    //.Union(subcategoryBusinessIds)
                    .Union(productFieldBusinessIds)
                    .Union(variantBusinessIds)
                    .Union(attributeBusinessIds)
                    .Distinct();

                // ==============================
                // SERVICE SEARCH
                // ==============================

                var serviceBusinessNameIds = _context.BusinessRegisters
                    .Where(b => EF.Functions.Like(
                        b.BusinessName,
                        $"%{searchTerm}%"))
                    .Select(b => b.BusRegId);

                var serviceCategoryIds = _context.BusinessServices
                    .Where(bs => EF.Functions.Like(
                        bs.BusinessServiceName,
                        $"%{searchTerm}%"))
                    .Select(bs => bs.BusServId);

                var serviceCategoryBusinessIds = _context.Service
                    .Where(s => serviceCategoryIds.Contains(s.BusServId))
                    .Select(s => s.BusRegId);

                var serviceSubcategoryIds = _context.ServiceSubCategory
                    .Where(ss => EF.Functions.Like(
                        ss.ServiceTypeName,
                        $"%{searchTerm}%"))
                    .Select(ss => ss.ServSubcatId);

                var serviceSubcategoryBusinessIds = _context.Service
                    .Where(s => serviceSubcategoryIds.Contains(s.ServSubcatId))
                    .Select(s => s.BusRegId);

                var serviceLocationBusinessIds = _context.ServiceProfiles
                    .Where(sp =>
                        sp.ServiceAvailableLocations != null &&
                        EF.Functions.Like(
                            sp.ServiceAvailableLocations,
                            $"%{searchTerm}%"))
                    .Select(sp => sp.BusRegId);

                serviceBusinessIds = serviceBusinessNameIds
                    .Union(serviceCategoryBusinessIds)
                    .Union(serviceSubcategoryBusinessIds)
                    .Union(serviceLocationBusinessIds)
                    .Distinct();
            }

            // ==============================
            // LOCATION (with fallback levels)
            // ==============================

            var hasSearch = !string.IsNullOrWhiteSpace(searchTerm);

            // City/town values entered by the user (either can be matched in either column)
            var locTerms = new[] { town, city }
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!.Trim())
                .Distinct()
                .ToList();

            var stateFilter = string.IsNullOrWhiteSpace(state) ? null : state.Trim();
            var countryFilter = string.IsNullOrWhiteSpace(country) ? null : country.Trim();

            var hasLocation = locTerms.Any() || stateFilter != null || countryFilter != null;

            // Each entry = one attempt. null means "no location filtering".
            var levels = new List<Expression<Func<BusinessRegister, bool>>?>();

            if (!hasLocation)
            {
                levels.Add(null);
            }
            else
            {
                // LEVEL 1: city/town term in Town OR BusinessCity (+ optional state/country filters)
                levels.Add(b =>
                    (locTerms.Count == 0 ||
                        locTerms.Contains(b.Town) ||
                        locTerms.Contains(b.BusinessCity)) &&
                    (stateFilter == null || b.BusinessState == stateFilter) &&
                    (countryFilter == null || b.BusinessCountry == countryFilter));

                // LEVEL 2: fallback - city/town term matched against State
                if (locTerms.Any())
                {
                    levels.Add(b =>
                        locTerms.Contains(b.BusinessState) &&
                        (countryFilter == null || b.BusinessCountry == countryFilter));
                }
            }

            List<BusinessProfile> businessProfiles = new();
            List<ServiceProfile> serviceProfiles = new();

            foreach (var level in levels)
            {
                IQueryable<int>? locationBusinessIds = level == null
                    ? null
                    : _context.BusinessRegisters.Where(level).Select(b => b.BusRegId);

                var bIds = locationBusinessIds == null
                    ? businessIds
                    : (hasSearch ? businessIds.Intersect(locationBusinessIds) : locationBusinessIds);

                var sIds = locationBusinessIds == null
                    ? serviceBusinessIds
                    : (hasSearch ? serviceBusinessIds.Intersect(locationBusinessIds) : locationBusinessIds);

                businessProfiles = await _context.BusinessProfiles
                    .Where(bp => bIds.Contains(bp.BusRegId) && bp.ProfileStatus == "Approved")
                    .ToListAsync();

                serviceProfiles = await (
                    from sp in _context.ServiceProfiles
                    join br in _context.BusinessRegisters on sp.BusRegId equals br.BusRegId
                    where sIds.Contains(sp.BusRegId) && sp.Status == "Approved"
                    select new ServiceProfile
                    {
                        ServiceProfileId = sp.ServiceProfileId,
                        BusRegId = sp.BusRegId,
                        BusServId = sp.BusServId,
                        YearsOfExperience = sp.YearsOfExperience,
                        GovtIdDocument = sp.GovtIdDocument,
                        ProfessionalLicense = sp.ProfessionalLicense,
                        ServiceAvailableLocations = sp.ServiceAvailableLocations,
                        WorkingDays = sp.WorkingDays,
                        WorkingStartTime = sp.WorkingStartTime,
                        WorkingEndTime = sp.WorkingEndTime,
                        CreatedDate = sp.CreatedDate,
                        ServiceLogo = sp.ServiceLogo,
                        ServiceBanner = sp.ServiceBanner,
                        Status = sp.Status,
                        BusinessName = br.BusinessName,
                        BusinessLocation =
                            (br.Address1 ?? "") +
                            (!string.IsNullOrEmpty(br.Address2) ? ", " + br.Address2 : "") +
                            (!string.IsNullOrEmpty(br.Town) ? ", " + br.Town : "") +
                            (!string.IsNullOrEmpty(br.BusinessCity) ? ", " + br.BusinessCity : "") +
                            (!string.IsNullOrEmpty(br.BusinessState) ? ", " + br.BusinessState : "") +
                            (!string.IsNullOrEmpty(br.BusinessCountry) ? ", " + br.BusinessCountry : "")
                    })
                    .ToListAsync();

                // Stop at the first level that returns anything
                if (businessProfiles.Any() || serviceProfiles.Any())
                    break;
            }

            // ==============================
            // RATING / REVIEW / CONNECTION STATS
            // ==============================

            var allBusRegIds = businessProfiles.Select(b => b.BusRegId)
                .Union(serviceProfiles.Select(s => s.BusRegId))
                .Distinct()
                .ToList();

            // Reviews: approved experiences that have a rating
            var reviewStats = await _context.ShopperExperiences
                .Where(e =>
                    allBusRegIds.Contains(e.BusRegId) &&
                    e.Status == "Approved" &&
                    e.Rating != null)
                .GroupBy(e => e.BusRegId)
                .Select(g => new
                {
                    BusRegId = g.Key,
                    ReviewCount = g.Count(),
                    AverageRating = g.Average(x => x.Rating)
                })
                .ToDictionaryAsync(x => x.BusRegId);

            // Connections: active only
            var connectionStats = await _context.BusinessConnections
                .Where(c => allBusRegIds.Contains(c.BusRegId) && c.Status)
                .GroupBy(c => c.BusRegId)
                .Select(g => new { BusRegId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.BusRegId, x => x.Count);

            foreach (var bp in businessProfiles)
            {
                if (reviewStats.TryGetValue(bp.BusRegId, out var r))
                {
                    bp.ReviewCount = r.ReviewCount;
                    bp.AverageRating = Math.Round(r.AverageRating ?? 0, 1);
                }
                bp.ConnectionCount = connectionStats.GetValueOrDefault(bp.BusRegId);
            }

            foreach (var sp in serviceProfiles)
            {
                if (reviewStats.TryGetValue(sp.BusRegId, out var r))
                {
                    sp.ReviewCount = r.ReviewCount;
                    sp.AverageRating = Math.Round(r.AverageRating ?? 0, 1);
                }
                sp.ConnectionCount = connectionStats.GetValueOrDefault(sp.BusRegId);
            }

            // ==============================
            // ORDER: highest connection count first
            // (ties -> higher rating, then more reviews, then name)
            // ==============================

            businessProfiles = businessProfiles
                .OrderByDescending(bp => bp.ConnectionCount)
                .ThenByDescending(bp => bp.AverageRating)
                .ThenByDescending(bp => bp.ReviewCount)
                .ThenBy(bp => bp.BusinessName)
                .ToList();

            serviceProfiles = serviceProfiles
                .OrderByDescending(sp => sp.ConnectionCount)
                .ThenByDescending(sp => sp.AverageRating)
                .ThenByDescending(sp => sp.ReviewCount)
                .ThenBy(sp => sp.BusinessName)
                .ToList();

            return new BusinessAndServiceSearchResultsDto
            {
                BusinessProfiles = businessProfiles,
                ServiceProfiles = serviceProfiles
            };
        }
        // 27-05-26
        // get both business profiles and service profiles
        //       public async Task<BusinessAndServiceSearchResultsDto>
        //GetBusinessAndServiceSearchResults(
        //    string? searchTerm,
        //    string? town,
        //    string? city,
        //    string? state,
        //    string? country)
        //       {
        //           IQueryable<int> businessIds = Enumerable.Empty<int>().AsQueryable();
        //           IQueryable<int> serviceBusinessIds = Enumerable.Empty<int>().AsQueryable();

        //           if (!string.IsNullOrWhiteSpace(searchTerm))
        //           {
        //               searchTerm = searchTerm.Trim();

        //               var storeNameIds = _context.BusinessRegisters
        //                   .Where(b => EF.Functions.Like(b.BusinessName, $"%{searchTerm}%"))
        //                   .Select(b => b.BusRegId);

        //               // ==============================
        //               // CATEGORY SEARCH
        //               // ==============================

        //               var categoryIds = _context.BusinessCategories
        //    .Where(c => EF.Functions.Like(
        //        c.BusinessCategoryName,
        //        $"%{searchTerm}%"))
        //    .Select(c => (long)c.BusCatId);

        //               var categoryBusinessIds = _context.ProductsNew
        //                   .Where(p => p.BusCatId.HasValue &&
        //                               categoryIds.Contains(p.BusCatId.Value))
        //                   .Select(p => p.BusRegId);
        //               // ==============================
        //               // SUBCATEGORY SEARCH
        //               // ==============================

        //               var subcategoryIds = _context.product_sub_categories
        //                   .Where(sc => EF.Functions.Like(
        //                       sc.ProdSubcatName,
        //                       $"%{searchTerm}%"))
        //                   .Select(sc => sc.ProdSubcatId);

        //    //           var subcategoryBusinessIds = _context.ProductsNew
        //    //.Where(p => p.ProdSubcatId.HasValue &&
        //    //            subcategoryIds.Contains(p.ProdSubcatId.Value))
        //    //.Select(p => p.BusRegId);

        //               // ==============================
        //               // PRODUCT NAME / DESCRIPTION
        //               // ==============================

        //               var productFieldBusinessIds = _context.ProductsNew
        //                   .Where(p =>
        //                       EF.Functions.Like(
        //                           p.ProductName,
        //                           $"%{searchTerm}%")
        //                       ||
        //                       EF.Functions.Like(
        //                           p.ProductDescription,
        //                           $"%{searchTerm}%"))
        //                   .Select(p => p.BusRegId);

        //               // ==============================
        //               // VARIANT / BRAND SEARCH
        //               // ==============================

        //               var variantBusinessIds = _context.ProductVariantsNew
        //                   .Where(v =>
        //                       v.Brand != null &&
        //                       EF.Functions.Like(
        //                           v.Brand,
        //                           $"%{searchTerm}%"))
        //                   .Select(v => v.Product.BusRegId);

        //               // ==============================
        //               // ATTRIBUTE VALUE SEARCH
        //               // ==============================

        //               var attributeBusinessIds = _context.ProductVariantAttributesNew
        //                   .Where(va =>
        //                       va.AttributeValue != null &&
        //                       EF.Functions.Like(
        //                           va.AttributeValue,
        //                           $"%{searchTerm}%"))
        //                   .Select(va => va.Variant.Product.BusRegId);

        //               // ==============================
        //               // COMBINE PRODUCT SEARCH
        //               // ==============================

        //               businessIds = storeNameIds
        //                   .Union(categoryBusinessIds)
        //                   //.Union(subcategoryBusinessIds)
        //                   .Union(productFieldBusinessIds)
        //                   .Union(variantBusinessIds)
        //                   .Union(attributeBusinessIds)
        //                   .Distinct();

        //               // ==============================
        //               // SERVICE SEARCH
        //               // ==============================

        //               var serviceBusinessNameIds = _context.BusinessRegisters
        //                   .Where(b => EF.Functions.Like(
        //                       b.BusinessName,
        //                       $"%{searchTerm}%"))
        //                   .Select(b => b.BusRegId);

        //               var serviceCategoryIds = _context.BusinessServices
        //                   .Where(bs => EF.Functions.Like(
        //                       bs.BusinessServiceName,
        //                       $"%{searchTerm}%"))
        //                   .Select(bs => bs.BusServId);

        //               var serviceCategoryBusinessIds = _context.Service
        //                   .Where(s => serviceCategoryIds.Contains(s.BusServId))
        //                   .Select(s => s.BusRegId);

        //               var serviceSubcategoryIds = _context.ServiceSubCategory
        //     .Where(ss => EF.Functions.Like(
        //         ss.ServiceTypeName,
        //         $"%{searchTerm}%"))
        //     .Select(ss => ss.ServSubcatId);

        //               var serviceSubcategoryBusinessIds = _context.Service
        //                   .Where(s => serviceSubcategoryIds.Contains(s.ServSubcatId))
        //                   .Select(s => s.BusRegId);

        //               var serviceLocationBusinessIds = _context.ServiceProfiles
        //                   .Where(sp =>
        //                       sp.ServiceAvailableLocations != null &&
        //                       EF.Functions.Like(
        //                           sp.ServiceAvailableLocations,
        //                           $"%{searchTerm}%"))
        //                   .Select(sp => sp.BusRegId);

        //               serviceBusinessIds = serviceBusinessNameIds
        //                   .Union(serviceCategoryBusinessIds)
        //                   .Union(serviceSubcategoryBusinessIds)
        //                   .Union(serviceLocationBusinessIds)
        //                   .Distinct();
        //           }

        //           if (!string.IsNullOrWhiteSpace(town) ||
        //               !string.IsNullOrWhiteSpace(city) ||
        //               !string.IsNullOrWhiteSpace(state) ||
        //               !string.IsNullOrWhiteSpace(country))
        //           {
        //               var locationBusinessIds = _context.BusinessRegisters
        //                   .Where(b =>
        //                       (string.IsNullOrWhiteSpace(town) || b.Town == town) &&
        //                       (string.IsNullOrWhiteSpace(city) || b.BusinessCity == city) &&
        //                       (string.IsNullOrWhiteSpace(state) || b.BusinessState == state) &&
        //                       (string.IsNullOrWhiteSpace(country) || b.BusinessCountry == country))
        //                   .Select(b => b.BusRegId);

        //               businessIds = string.IsNullOrWhiteSpace(searchTerm)
        //                   ? locationBusinessIds
        //                   : businessIds.Intersect(locationBusinessIds);

        //               serviceBusinessIds = string.IsNullOrWhiteSpace(searchTerm)
        //                   ? locationBusinessIds
        //                   : serviceBusinessIds.Intersect(locationBusinessIds);
        //           }

        //           var businessProfiles = await _context.BusinessProfiles
        //               .Where(bp => businessIds.Contains(bp.BusRegId) && bp.ProfileStatus == "Approved")
        //               .ToListAsync();

        //           var serviceProfiles = await (
        //               from sp in _context.ServiceProfiles
        //               join br in _context.BusinessRegisters on sp.BusRegId equals br.BusRegId
        //               where serviceBusinessIds.Contains(sp.BusRegId) && sp.Status == "Approved"
        //               select new ServiceProfile
        //               {
        //                   ServiceProfileId = sp.ServiceProfileId,
        //                   BusRegId = sp.BusRegId,
        //                   BusServId = sp.BusServId,
        //                   YearsOfExperience = sp.YearsOfExperience,
        //                   GovtIdDocument = sp.GovtIdDocument,
        //                   ProfessionalLicense = sp.ProfessionalLicense,
        //                   ServiceAvailableLocations = sp.ServiceAvailableLocations,
        //                   WorkingDays = sp.WorkingDays,
        //                   WorkingStartTime = sp.WorkingStartTime,
        //                   WorkingEndTime = sp.WorkingEndTime,
        //                   CreatedDate = sp.CreatedDate,
        //                   ServiceLogo = sp.ServiceLogo,
        //                   ServiceBanner = sp.ServiceBanner,
        //                   Status = sp.Status,
        //                   BusinessName = br.BusinessName,
        //                   BusinessLocation =
        //                       (br.Address1 ?? "") +
        //                       (!string.IsNullOrEmpty(br.Address2) ? ", " + br.Address2 : "") +
        //                       (!string.IsNullOrEmpty(br.Town) ? ", " + br.Town : "") +
        //                       (!string.IsNullOrEmpty(br.BusinessCity) ? ", " + br.BusinessCity : "") +
        //                       (!string.IsNullOrEmpty(br.BusinessState) ? ", " + br.BusinessState : "") +
        //                       (!string.IsNullOrEmpty(br.BusinessCountry) ? ", " + br.BusinessCountry : "")
        //               })
        //               .ToListAsync();

        //           // ==============================
        //           // RATING / REVIEW / CONNECTION STATS
        //           // ==============================

        //           var allBusRegIds = businessProfiles.Select(b => b.BusRegId)
        //               .Union(serviceProfiles.Select(s => s.BusRegId))
        //               .Distinct()
        //               .ToList();

        //           // Reviews: approved experiences that have a rating
        //           var reviewStats = await _context.ShopperExperiences
        //               .Where(e =>
        //                   allBusRegIds.Contains(e.BusRegId) &&
        //                   e.Status == "Approved" &&
        //                   e.Rating != null)
        //               .GroupBy(e => e.BusRegId)
        //               .Select(g => new
        //               {
        //                   BusRegId = g.Key,
        //                   ReviewCount = g.Count(),
        //                   AverageRating = g.Average(x => x.Rating)
        //               })
        //               .ToDictionaryAsync(x => x.BusRegId);

        //           // Connections: active only
        //           var connectionStats = await _context.BusinessConnections
        //               .Where(c => allBusRegIds.Contains(c.BusRegId) && c.Status)
        //               .GroupBy(c => c.BusRegId)
        //               .Select(g => new { BusRegId = g.Key, Count = g.Count() })
        //               .ToDictionaryAsync(x => x.BusRegId, x => x.Count);

        //           foreach (var bp in businessProfiles)
        //           {
        //               if (reviewStats.TryGetValue(bp.BusRegId, out var r))
        //               {
        //                   bp.ReviewCount = r.ReviewCount;
        //                   bp.AverageRating = Math.Round(r.AverageRating ?? 0, 1);
        //               }
        //               bp.ConnectionCount = connectionStats.GetValueOrDefault(bp.BusRegId);
        //           }

        //           foreach (var sp in serviceProfiles)
        //           {
        //               if (reviewStats.TryGetValue(sp.BusRegId, out var r))
        //               {
        //                   sp.ReviewCount = r.ReviewCount;
        //                   sp.AverageRating = Math.Round(r.AverageRating ?? 0, 1);
        //               }
        //               sp.ConnectionCount = connectionStats.GetValueOrDefault(sp.BusRegId);
        //           }

        //           // ==============================
        //           // ORDER: highest connection count first
        //           // (ties -> higher rating, then more reviews, then name)
        //           // ==============================

        //           businessProfiles = businessProfiles
        //               .OrderByDescending(bp => bp.ConnectionCount)
        //               .ThenByDescending(bp => bp.AverageRating)
        //               .ThenByDescending(bp => bp.ReviewCount)
        //               .ThenBy(bp => bp.BusinessName)
        //               .ToList();

        //           serviceProfiles = serviceProfiles
        //               .OrderByDescending(sp => sp.ConnectionCount)
        //               .ThenByDescending(sp => sp.AverageRating)
        //               .ThenByDescending(sp => sp.ReviewCount)
        //               .ThenBy(sp => sp.BusinessName)
        //               .ToList();

        //           return new BusinessAndServiceSearchResultsDto
        //           {
        //               BusinessProfiles = businessProfiles,
        //               ServiceProfiles = serviceProfiles
        //           };
        //       }

        // Track order by tracking ID but not working on QA
        public async Task<TrackingResultDto> TrackOrderByTrackingIdAsync(string trackingId)
{
    var shipping = await _context.ShippingDetails
        .Include(s => s.Order)
            .ThenInclude(o => o.ShopperRegister)
        .Include(s => s.Order)
            .ThenInclude(o => o.GuestRegister)
        .FirstOrDefaultAsync(s => s.TrackingId == trackingId);

    if (shipping == null)
        return null;

    var order = shipping.Order;
    string customerName, customerEmail, customerPhone;

    if (order.IsGuestOrder && order.GuestRegister != null)
    {
        customerName = order.GuestRegister.Username;
        customerEmail = order.GuestRegister.Email;
        customerPhone = order.GuestRegister.PhoneNumber;
    }
    else if (order.ShopperRegister != null)
    {
        customerName = order.ShopperRegister.Username;
        customerEmail = order.ShopperRegister.Email;
        customerPhone = order.ShopperRegister.PhoneNumber;
    }
    else
    {
        customerName = "Unknown";
        customerEmail = "Unknown";
        customerPhone = "Unknown";
    }

    var products = await (
        from od in _context.OrderDetails
        join p in _context.ProductsNew on od.ProductId equals p.ProductId

        join sku in _context.ProductVariantsNew
            on od.SkuId equals sku.SkuId into skuGroup
        from sku in skuGroup.DefaultIfEmpty()

        join img in _context.ProductVariantImagesNew
            on sku.SkuId equals img.SkuId into imgGroup
        from img in imgGroup
            .OrderBy(i => i.SortOrder)
            .Take(1)
            .DefaultIfEmpty()

        where od.OrderId == order.OrderId

        select new TrackingProductDto
        {
            ProductId = (int)p.ProductId,
            SkuId = od.SkuId,
            ProductName = p.ProductName,
            Quantity = od.Quantity,
            ProductCost = od.Price,
            ProductImage = _context.ProductVariantImagesNew
            .Where(i => i.SkuId == od.SkuId)
            .OrderBy(i => i.SortOrder)
            .Select(i => i.FileName)
            .FirstOrDefault()
        }
    ).ToListAsync();

    // Store Details
    var firstOrderDetail = await _context.OrderDetails
        .FirstOrDefaultAsync(x => x.OrderId == order.OrderId);

    BusinessRegister? store = null;
    BusinessProfile? storeProfile = null;

    if (firstOrderDetail != null)
    {
        store = await _context.BusinessRegisters
            .FirstOrDefaultAsync(x => x.BusRegId == firstOrderDetail.StoreId);

        if (store != null)
        {
            storeProfile = await _context.BusinessProfiles
                .FirstOrDefaultAsync(x => x.BusRegId == store.BusRegId);
        }
    }

    // Transporter Details
    TransporterRegister? transporter = null;

    if (shipping.TransporterRegId.HasValue)
    {
        transporter = await _context.TransporterRegisters
            .FirstOrDefaultAsync(x =>
                x.TransporterRegId == shipping.TransporterRegId.Value);
    }

    // Courier Branch Details
    CourierBranch? courierBranch = null;

    if (shipping.BranchId.HasValue)
    {
        courierBranch = await _context.CourierBranches
            .FirstOrDefaultAsync(x => x.BranchId == shipping.BranchId.Value);
    }

        // Travel Plan Details
        TransporterTravelPlan? transporterPlan = null;

        if (shipping.TransporterPlanId.HasValue)
        {
            transporterPlan = await _context.TransporterTravelPlans
                .FirstOrDefaultAsync(x => x.PlanId == shipping.TransporterPlanId.Value);
        }

    return new TrackingResultDto
    {
        TrackingId = shipping.TrackingId,
        ShippingStatus = shipping.ShippingStatus,
        ShippingType = shipping.ShippingType,
        EstimatedDays = shipping.EstimatedDays,
        DeliveredDate = shipping.DeliveredDate,
        DeliveryAddress = shipping.DeliveryAddress,

        OrderId = order.OrderId,
        OrderStatus = order.OrderStatus,
        TotalAmount = order.TotalAmount,
        OrderDate = order.OrderDate,
        IsGuestOrder = order.IsGuestOrder,

        CustomerName = customerName,
        CustomerEmail = customerEmail,
        CustomerPhone = customerPhone,

        // Store Details
        StoreId = store?.BusRegId,
        StoreName = store?.BusinessName,
        StorePhone = store?.BusMobileNo,
        StoreEmail = store?.BusEmail,
        StoreAddress = storeProfile?.BusinessLocation,
        StoreLogo = storeProfile?.LogoPath,
        StoreBanner = storeProfile?.BannerPath,
        StoreDescription = storeProfile?.BusinessAbout,


    TransporterAddress = transporter != null
    ? $"{transporter.Address}, {transporter.Town}, {transporter.City}, {transporter.State}, {transporter.Country}"
    : null,

    // Courier Details added new
    CourierName = courierBranch?.CourierServiceName,
    BranchContactPerson = courierBranch?.BranchContactPerson,
    BranchEmail = courierBranch?.BranchEmailId,
    BranchPhoneNumber = courierBranch?.BranchPhoneNumber,

    // Travel Plan Details
    VehicleType = transporterPlan?.VehicleType,
    VehicleName = transporterPlan?.VehicleName,
    PreferredRoute = transporterPlan?.PreferredRoute,

    Products = products
    };
}

        //  New method - Get popular cities from different countries
        public async Task<IEnumerable<PopularCityDto>> GetPopularCitiesAsync()
        {
            return await _context.BusinessRegisters
                .Where(br => br.BusinessCity != null
                          && br.BusinessCountry != null)
                .GroupBy(br => new { br.BusinessCity, br.BusinessCountry })
                .Select(g => new PopularCityDto
                {
                    City = g.Key.BusinessCity,
                    Country = g.Key.BusinessCountry,
                    StoreCount = g.Count()
                })
                .OrderByDescending(x => x.StoreCount)
                .ToListAsync();
        }

                public async Task<TownListingDto> GetTownListingAsync(string? town, string? type, string? category, string? area)
        {
            town = town?.Trim();
            type = type?.Trim().ToLower();

            var hasTown = !string.IsNullOrEmpty(town);
            var like = $"%{town}%";

            var townIds = _context.BusinessRegisters
                .Where(b => EF.Functions.Like(b.Town, like) ||
                            EF.Functions.Like(b.BusinessCity, like) ||
                            EF.Functions.Like(b.BusinessState, like))
                .Select(b => b.BusRegId);

            var stores = new List<BusinessProfile>();
            if (type != "service")
            {
                stores = await _context.BusinessProfiles.AsNoTracking()
                    .Where(bp => bp.ProfileStatus == "Approved" &&
                                 (!hasTown || townIds.Contains(bp.BusRegId)))
                    .ToListAsync();
            }

            var services = new List<ServiceProfile>();
            if (type != "product")
            {
                services = await _context.ServiceProfiles.AsNoTracking()
                    .Where(sp => sp.Status == "Approved" &&
                                 (!hasTown ||
                                  townIds.Contains(sp.BusRegId) ||
                                  (sp.ServiceAvailableLocations != null &&
                                   EF.Functions.Like(sp.ServiceAvailableLocations, like))))
                    .ToListAsync();
            }

            var storeIds = stores.Select(s => s.BusRegId).Distinct().ToList();
            var serviceIds = services.Select(s => s.BusRegId).Distinct().ToList();
            var allIds = storeIds.Union(serviceIds).ToList();

            var registers = await _context.BusinessRegisters.AsNoTracking()
                .Where(b => allIds.Contains(b.BusRegId))
                .ToDictionaryAsync(b => b.BusRegId);

            var storeCategories = await _context.BusinessCategories.AsNoTracking()
                .ToDictionaryAsync(c => c.BusCatId, c => c.BusinessCategoryName);

            var serviceCategories = await _context.BusinessServices.AsNoTracking()
                .ToDictionaryAsync(s => s.BusServId, s => s.BusinessServiceName);

            var storeSubs = await (
                from p in _context.ProductsNew
                join sc in _context.product_sub_categories
                    on (int)p.ProdSubcatId.Value equals sc.ProdSubcatId
                where storeIds.Contains(p.BusRegId)
                select new { p.BusRegId, Name = sc.ProdSubcatName })
                .Distinct()
                .ToListAsync();

            var serviceSubs = await (
                from s in _context.Service
                join sc in _context.ServiceSubCategory on s.ServSubcatId equals sc.ServSubcatId
                where serviceIds.Contains(s.BusRegId)
                select new { s.BusRegId, Name = sc.ServiceTypeName })
                .Distinct()
                .ToListAsync();

            var reviews = await _context.ShopperExperiences
                .Where(e => allIds.Contains(e.BusRegId) && e.Status == "Approved" && e.Rating != null)
                .GroupBy(e => e.BusRegId)
                .Select(g => new { BusRegId = g.Key, Count = g.Count(), Average = g.Average(x => x.Rating) })
                .ToDictionaryAsync(x => x.BusRegId);

            var connections = await _context.BusinessConnections
                .Where(c => allIds.Contains(c.BusRegId) && c.Status)
                .GroupBy(c => c.BusRegId)
                .Select(g => new { BusRegId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.BusRegId, x => x.Count);

            var items = new List<TownListingItemDto>();

            foreach (var id in allIds)
            {
                if (!registers.TryGetValue(id, out var br)) continue;

                var store = stores.FirstOrDefault(s => s.BusRegId == id);
                var service = services.FirstOrDefault(s => s.BusRegId == id);

                var rawLocation = !string.IsNullOrWhiteSpace(store?.BusinessLocation)
                    ? store!.BusinessLocation!
                    : string.Join(", ", br.Address1, br.Address2, br.Town, br.BusinessCity, br.BusinessState, br.BusinessCountry);

                var parts = rawLocation
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var areaName = parts.FirstOrDefault() ?? "";
                if (string.Equals(areaName, br.BusinessCity?.Trim(), StringComparison.OrdinalIgnoreCase))
                    areaName = "";

                var pin = br.PostalCode?.Trim() ?? "";

                var item = new TownListingItemDto
                {
                    BusRegId = id,
                    BusinessName = br.BusinessName?.Trim(),
                    Description = store?.BusinessAbout ?? service?.ServiceDescription,
                    Logo = store?.LogoPath ?? service?.ServiceLogo,
                    Banner = store?.BannerPath ?? service?.ServiceBanner,
                    Location = string.Join(", ", parts),
                    Area = areaName != "" && pin != "" ? $"{areaName} ({pin})" : areaName + pin,
                    PostalCode = pin,
                    ConnectionCount = connections.GetValueOrDefault(id)
                };

                if (store != null)
                {
                    item.Types.Add("Product");
                    var catId = store.BusCatId > 0 ? store.BusCatId : br.BusCatId;
                    if (storeCategories.TryGetValue(catId, out var name)) item.Categories.Add(name);
                    item.SubCategories.AddRange(storeSubs.Where(x => x.BusRegId == id).Select(x => x.Name));
                }

                if (service != null)
                {
                    item.Types.Add("Service");
                    if (serviceCategories.TryGetValue(service.BusServId, out var name)) item.Categories.Add(name);
                    item.SubCategories.AddRange(serviceSubs.Where(x => x.BusRegId == id).Select(x => x.Name));
                }

                if (reviews.TryGetValue(id, out var r))
                {
                    item.ReviewCount = r.Count;
                    item.AverageRating = Math.Round(r.Average ?? 0, 1);
                }

                items.Add(item);
            }

            // filter lists are built before category/area filtering
            var categoryList = items.SelectMany(i => i.Categories).Distinct().OrderBy(x => x).ToList();
            var subCategoryList = items.SelectMany(i => i.SubCategories).Distinct().OrderBy(x => x).ToList();
            var areaList = items.Select(i => i.Area!).Where(a => a != "")
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();

            if (!string.IsNullOrWhiteSpace(category))
                items = items.Where(i => i.Categories.Contains(category.Trim(), StringComparer.OrdinalIgnoreCase)).ToList();

            if (!string.IsNullOrWhiteSpace(area))
                items = items.Where(i => i.Area!.Contains(area.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

            items = items
                .OrderByDescending(i => i.ConnectionCount)
                .ThenByDescending(i => i.AverageRating)
                .ThenByDescending(i => i.ReviewCount)
                .ThenBy(i => i.BusinessName)
                .ToList();

            return new TownListingDto
            {
                Items = items,
                Categories = categoryList,
                SubCategories = subCategoryList,
                Areas = areaList,
                StoreCount = items.Count(i => i.Types.Contains("Product")),
                ServiceCount = items.Count(i => i.Types.Contains("Service")),
                TotalCount = items.Count
            };
        }

        public async Task<SenderOrderTrackingDto?> GetSenderOrderTrackingAsync(string trackingId)
{
    var order = await _context.SenderOrders
        .FirstOrDefaultAsync(x => x.TrackingId == trackingId);

    if (order == null)
        return null;

    TransporterRegister? transporter = null;

    if (order.TransporterRegId.HasValue)
    {
        transporter = await _context.TransporterRegisters
            .FirstOrDefaultAsync(x =>
                x.TransporterRegId == order.TransporterRegId.Value);
    }

    TransporterTravelPlan? plan = null;

    if (order.TransporterPlanId.HasValue)
    {
        plan = await _context.TransporterTravelPlans
            .FirstOrDefaultAsync(x =>
                x.PlanId == order.TransporterPlanId.Value);
    }

    return new SenderOrderTrackingDto
    {
        SenderOrderId = order.SenderOrderId,
        TrackingId = order.TrackingId,

        ProductName = order.ProductName,
        ProductCost = order.ProductCost,

        PackageLength = order.PackageLength,
        PackageWidth = order.PackageWidth,
        PackageHeight = order.PackageHeight,
        PackageWeight = order.PackageWeight,

        IsFragile = order.IsFragile,
        IsPerishable = order.IsPerishable,
        SpecialInstructions = order.SpecialInstructions,

        PickupAddress = order.PickupAddress,
        PickupTown = order.PickupTown,
        PickupCity = order.PickupCity,
        PickupState = order.PickupState,
        PickupCountry = order.PickupCountry,
        PickupPincode = order.PickupPincode,

        PickupDate = order.PickupDate,
        PickupTime = order.PickupTime,

        ReceiverName = order.ReceiverName,
        ReceiverPhone = order.ReceiverPhone,
        ReceiverAddress = order.ReceiverAddress,
        ReceiverTown = order.ReceiverTown,
        ReceiverCity = order.ReceiverCity,
        ReceiverState = order.ReceiverState,
        ReceiverCountry = order.ReceiverCountry,
        ReceiverPincode = order.ReceiverPincode,

        OrderStatus = order.OrderStatus,
        DeliveryStatus = order.DeliveryStatus,

        TransporterName = transporter?.TransporterName,
        TransporterPhone = transporter?.PhoneNumber,
        TransporterEmail = transporter?.Email,

        VehicleType = plan?.VehicleType,
        VehicleName = plan?.VehicleName,
        PreferredRoute = plan?.PreferredRoute
    };
}


        //get stores and services by location and product term
        public async Task<BusinessAndServiceSearchResultsDto>
            GetBusinessAndServiceProfilesBylocationandproductterm(
                string? searchTerm,
                string? locationQuery)
        {
            IQueryable<int> businessIds =
                Enumerable.Empty<int>().AsQueryable();

            IQueryable<int> serviceBusinessIds =
                Enumerable.Empty<int>().AsQueryable();

            // =========================================================
            // BUSINESS + SERVICE SEARCH (by search term)
            // =========================================================

            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                searchTerm = searchTerm.Trim();

                // Business name (shared by business and service search)
                var storeNameIds = _context.BusinessRegisters
                    .Where(b =>
                        b.BusinessName != null &&
                        EF.Functions.Like(b.BusinessName, $"%{searchTerm}%"))
                    .Select(b => b.BusRegId);

                // ---------- Products ----------

                // Category
                var categoryIds = _context.BusinessCategories
                    .Where(c =>
                        c.BusinessCategoryName != null &&
                        EF.Functions.Like(c.BusinessCategoryName, $"%{searchTerm}%"))
                    .Select(c => c.BusCatId);

                var categoryBusinessIds = _context.ProductsNew
                    .Where(p =>
                        p.BusCatId.HasValue &&
                        categoryIds.Contains((int)p.BusCatId.Value))
                    .Select(p => p.BusRegId);

                // Subcategory
                var subcategoryIds = _context.product_sub_categories
                    .Where(sc =>
                        sc.ProdSubcatName != null &&
                        EF.Functions.Like(sc.ProdSubcatName, $"%{searchTerm}%"))
                    .Select(sc => sc.ProdSubcatId);

                var subcategoryBusinessIds = _context.ProductsNew
                    .Where(p =>
                        p.ProdSubcatId.HasValue &&
                        subcategoryIds.Contains((int)p.ProdSubcatId.Value))
                    .Select(p => p.BusRegId);

                // Product name / description
                var productFieldBusinessIds = _context.ProductsNew
                    .Where(p =>
                        (p.ProductName != null &&
                         EF.Functions.Like(p.ProductName, $"%{searchTerm}%"))
                        ||
                        (p.ProductDescription != null &&
                         EF.Functions.Like(p.ProductDescription, $"%{searchTerm}%")))
                    .Select(p => p.BusRegId);

                // Brand
                var variantBusinessIds = _context.ProductVariantsNew
                    .Where(v =>
                        v.Brand != null &&
                        EF.Functions.Like(v.Brand, $"%{searchTerm}%"))
                    .Select(v => v.Product.BusRegId);

                // Attribute value
                var attributeBusinessIds = _context.ProductVariantAttributesNew
                    .Where(a =>
                        a.AttributeValue != null &&
                        EF.Functions.Like(a.AttributeValue, $"%{searchTerm}%"))
                    .Select(a => a.Variant.Product.BusRegId);

                businessIds = storeNameIds
                    .Union(categoryBusinessIds)
                    .Union(subcategoryBusinessIds)
                    .Union(productFieldBusinessIds)
                    .Union(variantBusinessIds)
                    .Union(attributeBusinessIds)
                    .Distinct();

                // ---------- Services ----------

                // Service category
                var serviceCategoryIds = _context.BusinessServices
                    .Where(bs =>
                        bs.BusinessServiceName != null &&
                        EF.Functions.Like(bs.BusinessServiceName, $"%{searchTerm}%"))
                    .Select(bs => bs.BusServId);

                var serviceCategoryBusinessIds = _context.Service
                    .Where(s => serviceCategoryIds.Contains(s.BusServId))
                    .Select(s => s.BusRegId);

                // Service subcategory
                var serviceSubcategoryIds = _context.ServiceSubCategory
                    .Where(ss =>
                        ss.ServiceTypeName != null &&
                        EF.Functions.Like(ss.ServiceTypeName, $"%{searchTerm}%"))
                    .Select(ss => ss.ServSubcatId);

                var serviceSubcategoryBusinessIds = _context.Service
                    .Where(s => serviceSubcategoryIds.Contains(s.ServSubcatId))
                    .Select(s => s.BusRegId);

                // Service available locations
                var serviceLocationBusinessIds = _context.ServiceProfiles
                    .Where(sp =>
                        sp.ServiceAvailableLocations != null &&
                        EF.Functions.Like(sp.ServiceAvailableLocations, $"%{searchTerm}%"))
                    .Select(sp => sp.BusRegId);

                serviceBusinessIds = storeNameIds
                    .Union(serviceCategoryBusinessIds)
                    .Union(serviceSubcategoryBusinessIds)
                    .Union(serviceLocationBusinessIds)
                    .Distinct();
            }

            // =========================================================
            // LOCATION SEARCH
            // =========================================================

            if (!string.IsNullOrWhiteSpace(locationQuery))
            {
                locationQuery = locationQuery.Trim();

                var locationBusinessIds = _context.BusinessRegisters
                    .Where(b =>
                        (b.Town != null &&
                         EF.Functions.Like(b.Town, $"%{locationQuery}%"))
                        ||
                        (b.BusinessCity != null &&
                         EF.Functions.Like(b.BusinessCity, $"%{locationQuery}%"))
                        ||
                        (b.BusinessState != null &&
                         EF.Functions.Like(b.BusinessState, $"%{locationQuery}%"))
                        ||
                        (b.BusinessCountry != null &&
                         EF.Functions.Like(b.BusinessCountry, $"%{locationQuery}%"))
                    )
                    .Select(b => b.BusRegId);

                if (string.IsNullOrWhiteSpace(searchTerm))
                {
                    // Location only
                    businessIds = locationBusinessIds;
                    serviceBusinessIds = locationBusinessIds;
                }
                else
                {
                    // Search term + location
                    businessIds = businessIds.Intersect(locationBusinessIds);
                    serviceBusinessIds = serviceBusinessIds.Intersect(locationBusinessIds);
                }
            }

            // =========================================================
            // GET PROFILES
            // =========================================================

            var businessProfiles = await _context.BusinessProfiles
                .Where(bp =>
                    businessIds.Contains(bp.BusRegId) &&
                    bp.ProfileStatus != null &&
                    bp.ProfileStatus.ToLower() == "approved")
                .ToListAsync();

            // No approval filter on services
// Only approved services
var serviceProfiles = await _context.ServiceProfiles
    .Where(sp =>
        serviceBusinessIds.Contains(sp.BusRegId) &&
        sp.Status != null &&
        sp.Status.ToLower() == "approved")
    .ToListAsync();

            // =========================================================
            // RATING / REVIEW / CONNECTION STATS
            // =========================================================

            var allBusRegIds = businessProfiles.Select(b => b.BusRegId)
                .Union(serviceProfiles.Select(s => s.BusRegId))
                .Distinct()
                .ToList();

            // Reviews: approved experiences that have a rating
            var reviewStats = await _context.ShopperExperiences
                .Where(e =>
                    allBusRegIds.Contains(e.BusRegId) &&
                    e.Status == "Approved" &&
                    e.Rating != null)
                .GroupBy(e => e.BusRegId)
                .Select(g => new
                {
                    BusRegId = g.Key,
                    ReviewCount = g.Count(),
                    AverageRating = g.Average(x => x.Rating)
                })
                .ToDictionaryAsync(x => x.BusRegId);

            // Connections: active only
            var connectionStats = await _context.BusinessConnections
                .Where(c => allBusRegIds.Contains(c.BusRegId) && c.Status)
                .GroupBy(c => c.BusRegId)
                .Select(g => new { BusRegId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.BusRegId, x => x.Count);

            foreach (var bp in businessProfiles)
            {
                if (reviewStats.TryGetValue(bp.BusRegId, out var r))
                {
                    bp.ReviewCount = r.ReviewCount;
                    bp.AverageRating = Math.Round(r.AverageRating ?? 0, 1);
                }
                bp.ConnectionCount = connectionStats.GetValueOrDefault(bp.BusRegId);
            }

            foreach (var sp in serviceProfiles)
            {
                if (reviewStats.TryGetValue(sp.BusRegId, out var r))
                {
                    sp.ReviewCount = r.ReviewCount;
                    sp.AverageRating = Math.Round(r.AverageRating ?? 0, 1);
                }
                sp.ConnectionCount = connectionStats.GetValueOrDefault(sp.BusRegId);
            }

            // =========================================================
            // ORDER: highest connection count first
            // (ties -> higher rating, then more reviews, then name)
            // =========================================================

            businessProfiles = businessProfiles
                .OrderByDescending(bp => bp.ConnectionCount)
                .ThenByDescending(bp => bp.AverageRating)
                .ThenByDescending(bp => bp.ReviewCount)
                .ThenBy(bp => bp.BusinessName)
                .ToList();

            serviceProfiles = serviceProfiles
                .OrderByDescending(sp => sp.ConnectionCount)
                .ThenByDescending(sp => sp.AverageRating)
                .ThenByDescending(sp => sp.ReviewCount)
                .ThenBy(sp => sp.BusinessName)
                .ToList();

            // =========================================================
            // RETURN
            // =========================================================

            return new BusinessAndServiceSearchResultsDto
            {
                BusinessProfiles = businessProfiles,
                ServiceProfiles = serviceProfiles
            };
        }

        //    //get stores and services by location and product term 
        //    public async Task<BusinessAndServiceSearchResultsDto>
        //GetBusinessAndServiceProfilesBylocationandproductterm(
        //    string? searchTerm,
        //    string? locationQuery)
        //    {
        //        IQueryable<int> businessIds =
        //            Enumerable.Empty<int>().AsQueryable();

        //        IQueryable<int> serviceBusinessIds =
        //            Enumerable.Empty<int>().AsQueryable();

        //        // =========================================================
        //        // BUSINESS SEARCH
        //        // =========================================================

        //        if (!string.IsNullOrWhiteSpace(searchTerm))
        //        {
        //            searchTerm = searchTerm.Trim();

        //            // Business name
        //            var storeNameIds = _context.BusinessRegisters
        //                .Where(b =>
        //                    b.BusinessName != null &&
        //                    EF.Functions.Like(
        //                        b.BusinessName,
        //                        $"%{searchTerm}%"))
        //                .Select(b => b.BusRegId);

        //            // Category
        //            var categoryIds = _context.BusinessCategories
        //                .Where(c =>
        //                    c.BusinessCategoryName != null &&
        //                    EF.Functions.Like(
        //                        c.BusinessCategoryName,
        //                        $"%{searchTerm}%"))
        //                .Select(c => c.BusCatId);

        //            var categoryBusinessIds = _context.ProductsNew
        //                .Where(p =>
        //                    p.BusCatId.HasValue &&
        //                    categoryIds.Contains((int)p.BusCatId.Value))
        //                .Select(p => p.BusRegId);

        //            // Subcategory
        //            var subcategoryIds = _context.product_sub_categories
        //                .Where(sc =>
        //                    sc.ProdSubcatName != null &&
        //                    EF.Functions.Like(
        //                        sc.ProdSubcatName,
        //                        $"%{searchTerm}%"))
        //                .Select(sc => sc.ProdSubcatId);

        //            var subcategoryBusinessIds = _context.ProductsNew
        //                .Where(p =>
        //                    p.ProdSubcatId.HasValue &&
        //                    subcategoryIds.Contains((int)p.ProdSubcatId.Value))
        //                .Select(p => p.BusRegId);

        //            // Product name / description
        //            var productFieldBusinessIds = _context.ProductsNew
        //                .Where(p =>
        //                    (p.ProductName != null &&
        //                     EF.Functions.Like(
        //                         p.ProductName,
        //                         $"%{searchTerm}%"))
        //                    ||
        //                    (p.ProductDescription != null &&
        //                     EF.Functions.Like(
        //                         p.ProductDescription,
        //                         $"%{searchTerm}%")))
        //                .Select(p => p.BusRegId);

        //            // Brand
        //            var variantBusinessIds = _context.ProductVariantsNew
        //                .Where(v =>
        //                    v.Brand != null &&
        //                    EF.Functions.Like(
        //                        v.Brand,
        //                        $"%{searchTerm}%"))
        //                .Select(v => v.Product.BusRegId);

        //            // Attribute value
        //            var attributeBusinessIds =
        //                _context.ProductVariantAttributesNew
        //                    .Where(a =>
        //                        a.AttributeValue != null &&
        //                        EF.Functions.Like(
        //                            a.AttributeValue,
        //                            $"%{searchTerm}%"))
        //                    .Select(a => a.Variant.Product.BusRegId);

        //            businessIds = storeNameIds
        //                .Union(categoryBusinessIds)
        //                .Union(subcategoryBusinessIds)
        //                .Union(productFieldBusinessIds)
        //                .Union(variantBusinessIds)
        //                .Union(attributeBusinessIds)
        //                .Distinct();


        //            // =====================================================
        //            // SERVICE SEARCH
        //            // =====================================================

        //            // Service business name
        //            var serviceBusinessNameIds = _context.BusinessRegisters
        //                .Where(b =>
        //                    b.BusinessName != null &&
        //                    EF.Functions.Like(
        //                        b.BusinessName,
        //                        $"%{searchTerm}%"))
        //                .Select(b => b.BusRegId);

        //            // Service category
        //            var serviceCategoryIds = _context.BusinessServices
        //                .Where(bs =>
        //                    bs.BusinessServiceName != null &&
        //                    EF.Functions.Like(
        //                        bs.BusinessServiceName,
        //                        $"%{searchTerm}%"))
        //                .Select(bs => bs.BusServId);

        //            var serviceCategoryBusinessIds = _context.Service
        //                .Where(s =>
        //                    serviceCategoryIds.Contains(s.BusServId))
        //                .Select(s => s.BusRegId);

        //            // Service subcategory
        //            var serviceSubcategoryIds = _context.ServiceSubCategory
        //                .Where(ss =>
        //                    ss.ServiceTypeName != null &&
        //                    EF.Functions.Like(
        //                        ss.ServiceTypeName,
        //                        $"%{searchTerm}%"))
        //                .Select(ss => ss.ServSubcatId);

        //            var serviceSubcategoryBusinessIds = _context.Service
        //                .Where(s =>
        //                    serviceSubcategoryIds.Contains(s.ServSubcatId))
        //                .Select(s => s.BusRegId);

        //            // Service available locations
        //            var serviceLocationBusinessIds =
        //                _context.ServiceProfiles
        //                    .Where(sp =>
        //                        sp.ServiceAvailableLocations != null &&
        //                        EF.Functions.Like(
        //                            sp.ServiceAvailableLocations,
        //                            $"%{searchTerm}%"))
        //                    .Select(sp => sp.BusRegId);

        //            serviceBusinessIds = serviceBusinessNameIds
        //                .Union(serviceCategoryBusinessIds)
        //                .Union(serviceSubcategoryBusinessIds)
        //                .Union(serviceLocationBusinessIds)
        //                .Distinct();
        //        }


        //        // =========================================================
        //        // LOCATION SEARCH
        //        // =========================================================

        //        if (!string.IsNullOrWhiteSpace(locationQuery))
        //        {
        //            locationQuery = locationQuery.Trim();

        //            var locationBusinessIds = _context.BusinessRegisters
        //                .Where(b =>
        //                    (b.Town != null &&
        //                     EF.Functions.Like(
        //                         b.Town,
        //                         $"%{locationQuery}%"))

        //                    ||

        //                    (b.BusinessCity != null &&
        //                     EF.Functions.Like(
        //                         b.BusinessCity,
        //                         $"%{locationQuery}%"))

        //                    ||

        //                    (b.BusinessState != null &&
        //                     EF.Functions.Like(
        //                         b.BusinessState,
        //                         $"%{locationQuery}%"))

        //                    ||

        //                    (b.BusinessCountry != null &&
        //                     EF.Functions.Like(
        //                         b.BusinessCountry,
        //                         $"%{locationQuery}%"))

        //                    //||

        //                    //(b.Address1 != null &&
        //                    // EF.Functions.Like(
        //                    //     b.Address1,
        //                    //     $"%{locationQuery}%"))

        //                    //||

        //                    //(b.Address2 != null &&
        //                    // EF.Functions.Like(
        //                    //     b.Address2,
        //                    //     $"%{locationQuery}%"))
        //                )
        //                .Select(b => b.BusRegId);


        //            // If there is no search term,
        //            // location alone determines both results.
        //            if (string.IsNullOrWhiteSpace(searchTerm))
        //            {
        //                businessIds = locationBusinessIds;
        //                serviceBusinessIds = locationBusinessIds;
        //            }
        //            else
        //            {
        //                // Search term + location
        //                businessIds =
        //                    businessIds.Intersect(locationBusinessIds);

        //                serviceBusinessIds =
        //                    serviceBusinessIds.Intersect(locationBusinessIds);
        //            }
        //        }


        //        // =========================================================
        //        // GET BUSINESS PROFILES
        //        // =========================================================

        //        var businessProfiles = await _context.BusinessProfiles
        //            .Where(bp =>
        //                businessIds.Contains(bp.BusRegId) &&
        //                bp.ProfileStatus != null &&
        //                bp.ProfileStatus.ToLower() == "approved")
        //            .ToListAsync();


        //        // =========================================================
        //        // GET SERVICE PROFILES
        //        // NO APPROVAL FILTER
        //        // =========================================================

        //        var serviceProfiles = await _context.ServiceProfiles
        //            .Where(sp =>
        //                serviceBusinessIds.Contains(sp.BusRegId))
        //            .ToListAsync();


        //        // =========================================================
        //        // RETURN
        //        // =========================================================

        //        return new BusinessAndServiceSearchResultsDto
        //        {
        //            BusinessProfiles = businessProfiles,
        //            ServiceProfiles = serviceProfiles
        //        };
        //    }


        public async Task<TownListingDto> GetTownListingAsync(string? town, string? type, string? category, string? area)
        {
            town = town?.Trim();
            type = type?.Trim().ToLower();

            var hasTown = !string.IsNullOrEmpty(town);
            var like = $"%{town}%";

            var townIds = _context.BusinessRegisters
                .Where(b => EF.Functions.Like(b.Town, like) ||
                            EF.Functions.Like(b.BusinessCity, like) ||
                            EF.Functions.Like(b.BusinessState, like))
                .Select(b => b.BusRegId);

            var stores = new List<BusinessProfile>();
            if (type != "service")
            {
                stores = await _context.BusinessProfiles.AsNoTracking()
                    .Where(bp => bp.ProfileStatus == "Approved" &&
                                 (!hasTown || townIds.Contains(bp.BusRegId)))
                    .ToListAsync();
            }

            var services = new List<ServiceProfile>();
            if (type != "product")
            {
                services = await _context.ServiceProfiles.AsNoTracking()
                    .Where(sp => sp.Status == "Approved" &&
                                 (!hasTown ||
                                  townIds.Contains(sp.BusRegId) ||
                                  (sp.ServiceAvailableLocations != null &&
                                   EF.Functions.Like(sp.ServiceAvailableLocations, like))))
                    .ToListAsync();
            }

            var storeIds = stores.Select(s => s.BusRegId).Distinct().ToList();
            var serviceIds = services.Select(s => s.BusRegId).Distinct().ToList();
            var allIds = storeIds.Union(serviceIds).ToList();

            var registers = await _context.BusinessRegisters.AsNoTracking()
                .Where(b => allIds.Contains(b.BusRegId))
                .ToDictionaryAsync(b => b.BusRegId);

            var storeCategories = await _context.BusinessCategories.AsNoTracking()
                .ToDictionaryAsync(c => c.BusCatId, c => c.BusinessCategoryName);

            var serviceCategories = await _context.BusinessServices.AsNoTracking()
                .ToDictionaryAsync(s => s.BusServId, s => s.BusinessServiceName);

            var storeSubs = await (
                from p in _context.ProductsNew
                join sc in _context.product_sub_categories
                    on (int)p.ProdSubcatId.Value equals sc.ProdSubcatId
                where storeIds.Contains(p.BusRegId)
                select new { p.BusRegId, Name = sc.ProdSubcatName })
                .Distinct()
                .ToListAsync();

            var serviceSubs = await (
                from s in _context.Service
                join sc in _context.ServiceSubCategory on s.ServSubcatId equals sc.ServSubcatId
                where serviceIds.Contains(s.BusRegId)
                select new { s.BusRegId, Name = sc.ServiceTypeName })
                .Distinct()
                .ToListAsync();

            var reviews = await _context.ShopperExperiences
                .Where(e => allIds.Contains(e.BusRegId) && e.Status == "Approved" && e.Rating != null)
                .GroupBy(e => e.BusRegId)
                .Select(g => new { BusRegId = g.Key, Count = g.Count(), Average = g.Average(x => x.Rating) })
                .ToDictionaryAsync(x => x.BusRegId);

            var connections = await _context.BusinessConnections
                .Where(c => allIds.Contains(c.BusRegId) && c.Status)
                .GroupBy(c => c.BusRegId)
                .Select(g => new { BusRegId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.BusRegId, x => x.Count);

            var items = new List<TownListingItemDto>();

            foreach (var id in allIds)
            {
                if (!registers.TryGetValue(id, out var br)) continue;

                var store = stores.FirstOrDefault(s => s.BusRegId == id);
                var service = services.FirstOrDefault(s => s.BusRegId == id);

                var rawLocation = !string.IsNullOrWhiteSpace(store?.BusinessLocation)
                    ? store!.BusinessLocation!
                    : string.Join(", ", br.Address1, br.Address2, br.Town, br.BusinessCity, br.BusinessState, br.BusinessCountry);

                var parts = rawLocation
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var areaName = parts.FirstOrDefault() ?? "";
                if (string.Equals(areaName, br.BusinessCity?.Trim(), StringComparison.OrdinalIgnoreCase))
                    areaName = "";

                var pin = br.PostalCode?.Trim() ?? "";

                var item = new TownListingItemDto
                {
                    BusRegId = id,
                    BusinessName = br.BusinessName?.Trim(),
                    Description = store?.BusinessAbout ?? service?.ServiceDescription,
                    Logo = store?.LogoPath ?? service?.ServiceLogo,
                    Banner = store?.BannerPath ?? service?.ServiceBanner,
                    Location = string.Join(", ", parts),
                    Area = areaName != "" && pin != "" ? $"{areaName} ({pin})" : areaName + pin,
                    PostalCode = pin,
                    ConnectionCount = connections.GetValueOrDefault(id)
                };

                if (store != null)
                {
                    item.Types.Add("Product");
                    var catId = store.BusCatId > 0 ? store.BusCatId : br.BusCatId;
                    if (storeCategories.TryGetValue(catId, out var name)) item.Categories.Add(name);
                    item.SubCategories.AddRange(storeSubs.Where(x => x.BusRegId == id).Select(x => x.Name));
                }

                if (service != null)
                {
                    item.Types.Add("Service");
                    if (serviceCategories.TryGetValue(service.BusServId, out var name)) item.Categories.Add(name);
                    item.SubCategories.AddRange(serviceSubs.Where(x => x.BusRegId == id).Select(x => x.Name));
                }

                if (reviews.TryGetValue(id, out var r))
                {
                    item.ReviewCount = r.Count;
                    item.AverageRating = Math.Round(r.Average ?? 0, 1);
                }

                items.Add(item);
            }

            // filter lists are built before category/area filtering
            var categoryList = items.SelectMany(i => i.Categories).Distinct().OrderBy(x => x).ToList();
            var subCategoryList = items.SelectMany(i => i.SubCategories).Distinct().OrderBy(x => x).ToList();
            var areaList = items.Select(i => i.Area!).Where(a => a != "")
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();

            if (!string.IsNullOrWhiteSpace(category))
                items = items.Where(i => i.Categories.Contains(category.Trim(), StringComparer.OrdinalIgnoreCase)).ToList();

            if (!string.IsNullOrWhiteSpace(area))
                items = items.Where(i => i.Area!.Contains(area.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

            items = items
                .OrderByDescending(i => i.ConnectionCount)
                .ThenByDescending(i => i.AverageRating)
                .ThenByDescending(i => i.ReviewCount)
                .ThenBy(i => i.BusinessName)
                .ToList();

            return new TownListingDto
            {
                Items = items,
                Categories = categoryList,
                SubCategories = subCategoryList,
                Areas = areaList,
                StoreCount = items.Count(i => i.Types.Contains("Product")),
                ServiceCount = items.Count(i => i.Types.Contains("Service")),
                TotalCount = items.Count
            };
        }


    }
}
