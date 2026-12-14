using Azure.Storage.Blobs;
using Microsoft.EntityFrameworkCore;
using mytown.DataAccess.Interfaces;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Models.mytown.DataAccess;
using MyTown.Models;
using System.Globalization;
using static mytown.Models.busprofilepreview;

namespace mytown.DataAccess.Repositories
{
    public class BusinessProfileRepository : IBusinessProfileRepository
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;

        public BusinessProfileRepository(AppDbContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

public async Task<IEnumerable<BusinessProfile>> GetAllBusinessProfilesAsync()
{
    var profiles = await _context.BusinessProfiles
        .Where(bp => bp.ProfileStatus != null &&
                     bp.ProfileStatus.ToLower() == "approved")
        .Include(bp => bp.BusinessRegister)
        .ToListAsync();

    var busRegIds = profiles
        .Select(p => p.BusRegId)
        .Distinct()
        .ToList();

    // Reviews: approved experiences that have a rating
    var reviewStats = await _context.ShopperExperiences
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
        .ToDictionaryAsync(x => x.BusRegId);

    // Connections: active only
    var connectionStats = await _context.BusinessConnections
        .Where(c => busRegIds.Contains(c.BusRegId) && c.Status)
        .GroupBy(c => c.BusRegId)
        .Select(g => new { BusRegId = g.Key, Count = g.Count() })
        .ToDictionaryAsync(x => x.BusRegId, x => x.Count);

    foreach (var bp in profiles)
    {
        if (reviewStats.TryGetValue(bp.BusRegId, out var r))
        {
            bp.ReviewCount = r.ReviewCount;
            bp.AverageRating = Math.Round(r.AverageRating ?? 0, 1);
        }

        bp.ConnectionCount = connectionStats.GetValueOrDefault(bp.BusRegId);
    }

        //public async Task<List<busprofilepreview>> GetBusinessProfilesByBusRegIdAsync(int busRegId)
        //{
        //    var result = await (
        //        from bp in _context.BusinessProfiles

        //        join br in _context.BusinessRegisters
        //            on bp.BusRegId equals br.BusRegId

        //        // Category from BusinessProfile.BusCatId
        //        join bc in _context.BusinessCategories
        //            on bp.BusCatId equals bc.BusCatId into bcGroup
        //        from bc in bcGroup.DefaultIfEmpty()

        //            // ServiceProfile for this business
        //        join sp in _context.ServiceProfiles
        //            on bp.BusRegId equals sp.BusRegId into spGroup
        //        from sp in spGroup.DefaultIfEmpty()

        //            // Service name from ServiceProfile.BusServId
        //        join bs in _context.BusinessServices
        //            on sp.BusServId equals bs.BusServId into bsGroup
        //        from bs in bsGroup.DefaultIfEmpty()

        //        where bp.BusRegId == busRegId

        //        select new busprofilepreview
        //        {
        //            businessprofile_id = bp.BusinessProfileId,
        //            BusRegId = bp.BusRegId,

        //            Businessname = br.BusinessName,
        //            Businessusername = br.BusinessUsername,

        //            business_location = bp.BusinessLocation,
        //            BusinessAddress = br.Address1,
        //            PinCode = br.PostalCode,
        //            business_tagline = bp.BusinessTagline,
        //            business_about = bp.BusinessAbout,

        //            banner_path = bp.BannerPath,
        //            logo_path = bp.LogoPath,
        //            profile_status = bp.ProfileStatus,

        //            // Category from BusinessProfile
        //            BusCatId = bp.BusCatId,

        //            // Service from ServiceProfile
        //            BusServId = sp != null ? sp.BusServId : 0,

        //            Businesscategory_name = bc != null
        //                ? bc.BusinessCategoryName
        //                : "",

        //            Businessservice_name = bs != null
        //                ? bs.BusinessServiceName
        //                : "",

        //            // Service profile details
        //            ServiceBanner = sp != null
        //                ? sp.ServiceBanner
        //                : "",

        //            ServiceLogo = sp != null
        //                ? sp.ServiceLogo
        //                : "",

        //            bus_time = sp != null &&
        //                       sp.WorkingStartTime.HasValue &&
        //                       sp.WorkingEndTime.HasValue
        //                ? sp.WorkingStartTime.Value.ToString() + " - " +
        //                  sp.WorkingEndTime.Value.ToString()
        //                : "",

        //            Currency = br.Currency,
        //            BusEmail = br.BusEmail,
        //            BusPhone = br.BusMobileNo
        //        }
        //    ).ToListAsync();

        //    return result;
        //}


        public async Task<List<busprofilepreview>> GetBusinessProfilesByBusRegIdAsync(int busRegId)
        {
            var result = await (
                from br in _context.BusinessRegisters
                where br.BusRegId == busRegId

                // Business profile (optional)
                join bp in _context.BusinessProfiles
                    on br.BusRegId equals bp.BusRegId into bpGroup
                from bp in bpGroup.DefaultIfEmpty()

                    // Service profile (optional)
                join sp in _context.ServiceProfiles
                    on br.BusRegId equals sp.BusRegId into spGroup
                from sp in spGroup.DefaultIfEmpty()

                    // Category from BusinessProfile.BusCatId (optional)
                join bc in _context.BusinessCategories
                    on bp.BusCatId equals bc.BusCatId into bcGroup
                from bc in bcGroup.DefaultIfEmpty()

                    // Service name from ServiceProfile.BusServId (optional)
                join bs in _context.BusinessServices
                    on sp.BusServId equals bs.BusServId into bsGroup
                from bs in bsGroup.DefaultIfEmpty()

                    // at least one of the two profiles must exist
                where bp != null || sp != null

                select new busprofilepreview
                {
                    businessprofile_id = bp != null ? bp.BusinessProfileId : 0,
                    BusRegId = br.BusRegId,

                    Businessname = br.BusinessName,
                    Businessusername = br.BusinessUsername,
                    BusinessAddress = br.Address1,
                    PinCode = br.PostalCode,
                    Currency = br.Currency,
                    BusEmail = br.BusEmail,
                    BusPhone = br.BusMobileNo,

                    business_location = bp != null ? bp.BusinessLocation : "",
                    business_tagline = bp != null ? bp.BusinessTagline : "",
                    business_about = bp != null ? bp.BusinessAbout : "",
                    banner_path = bp != null ? bp.BannerPath : "",
                    logo_path = bp != null ? bp.LogoPath : "",
                    profile_status = bp != null ? bp.ProfileStatus : null, // use 0 / false / "" to match your type

                    BusCatId = bp != null ? bp.BusCatId : 0,
                    Businesscategory_name = bc != null ? bc.BusinessCategoryName : "",

                    BusServId = sp != null ? sp.BusServId : 0,
                    Businessservice_name = bs != null ? bs.BusinessServiceName : "",

                    ServiceBanner = sp != null ? sp.ServiceBanner : "",
                    ServiceLogo = sp != null ? sp.ServiceLogo : "",

                    bus_time = sp != null && sp.WorkingStartTime.HasValue && sp.WorkingEndTime.HasValue
                        ? sp.WorkingStartTime.Value.ToString() + " - " + sp.WorkingEndTime.Value.ToString()
                        : ""
                }
            ).ToListAsync();

            return result;
        }
        public IEnumerable<Products> GetProductsByBusRegIdAndSubcatId(int busRegId, int prodSubcatId)
        {
            return _context.products
                .Where(p => p.BusRegId == busRegId && p.ProdSubcatId == prodSubcatId)
                .ToList();
        }

        public async Task<BusinessProfile> AddBusinessProfileAsync(BusinessProfile businessProfile)
        {
            var existingProfile = await _context.BusinessProfiles
                .FirstOrDefaultAsync(bp => bp.BusRegId == businessProfile.BusRegId);

            if (existingProfile != null)
            {
                if (!string.IsNullOrEmpty(businessProfile.BusinessName))
                    existingProfile.BusinessName = businessProfile.BusinessName;

                if (!string.IsNullOrEmpty(businessProfile.BusinessLocation))
                    existingProfile.BusinessLocation = businessProfile.BusinessLocation;

                // ---- LOCATION: update profile + split into register ----
                //if (!string.IsNullOrWhiteSpace(businessProfile.BusinessLocation))
                //{
                //    var newLocation = businessProfile.BusinessLocation.Trim();

                //    if (newLocation != existingProfile.BusinessLocation)
                //    {
                //        existingProfile.BusinessLocation = newLocation;

                //        var register = await _context.BusinessRegisters
                //            .FirstOrDefaultAsync(r => r.BusRegId == businessProfile.BusRegId);

                //        if (register != null)
                //            ApplyLocationToRegister(register, newLocation);
                //    }
                //}

                if (!string.IsNullOrEmpty(businessProfile.BusinessTagline))
                    existingProfile.BusinessTagline = businessProfile.BusinessTagline;

                if (!string.IsNullOrEmpty(businessProfile.BusinessAbout))
                    existingProfile.BusinessAbout = businessProfile.BusinessAbout;

                if (!string.IsNullOrEmpty(businessProfile.BannerPath))
                {
                    if (!string.IsNullOrEmpty(existingProfile.BannerPath))
                        await DeleteFromBlobAsync(existingProfile.BannerPath);

                    existingProfile.BannerPath = businessProfile.BannerPath;
                }

                if (!string.IsNullOrEmpty(businessProfile.LogoPath))
                {
                    if (!string.IsNullOrEmpty(existingProfile.LogoPath))
                        await DeleteFromBlobAsync(existingProfile.LogoPath);

                    existingProfile.LogoPath = businessProfile.LogoPath;
                }

                var isAlreadyApproved = string.Equals(
    existingProfile.ProfileStatus, "approved", StringComparison.OrdinalIgnoreCase);

                // Keep "approved" as is; otherwise take the incoming status
                if (!isAlreadyApproved && !string.IsNullOrEmpty(businessProfile.ProfileStatus))
                    existingProfile.ProfileStatus = businessProfile.ProfileStatus;

                if (businessProfile.BusCatId != 0)
                    existingProfile.BusCatId = businessProfile.BusCatId;

                if (businessProfile.BusServId != 0)
                    existingProfile.BusServId = businessProfile.BusServId;

                _context.BusinessProfiles.Update(existingProfile);
            }
            else
            {
                await _context.BusinessProfiles.AddAsync(businessProfile);
            }

            await _context.SaveChangesAsync();
            return existingProfile ?? businessProfile;
        }

        // "Town, City, State, Country" -> register columns
        private static void ApplyLocationToRegister(BusinessRegister register, string location)
        {
            var parts = location
                .Split(',', StringSplitOptions.TrimEntries);

            if (parts.Length != 4 || parts.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("Location must be in the format: Town, City, State, Country");

            register.Town = parts[0];
            register.BusinessCity = parts[1];
            register.BusinessState = parts[2];
            register.BusinessCountry = parts[3];
        }

        public async Task DeleteFromBlobAsync(string fileName)
        {
            // Fall back to empty string if config is missing — BlobServiceClient
            // will throw a meaningful exception rather than a NullReferenceException
            var containerName = _configuration["AzureBlobStorage:ContainerName"] ?? "";
            var connectionString = _configuration["AzureBlobStorage:ConnectionString"] ?? "";

            var blobServiceClient = new BlobServiceClient(connectionString);
            var containerClient = blobServiceClient.GetBlobContainerClient(containerName);

            var blobClient = containerClient.GetBlobClient(fileName);
            await blobClient.DeleteIfExistsAsync();
        }

        public async Task<string> UploadToBlobAsync(IFormFile file, string imageType)
        {
            var containerName = _configuration["AzureBlobStorage:ContainerName"] ?? "";
            var connectionString = _configuration["AzureBlobStorage:ConnectionString"] ?? "";

            var blobServiceClient = new BlobServiceClient(connectionString);
            var containerClient = blobServiceClient.GetBlobContainerClient(containerName);

            await containerClient.CreateIfNotExistsAsync();
            await containerClient.SetAccessPolicyAsync(Azure.Storage.Blobs.Models.PublicAccessType.Blob);

            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var fileNameWithoutExtension = Path.GetFileNameWithoutExtension(file.FileName);
            var fileExtension = Path.GetExtension(file.FileName);
            var newFileName = $"{imageType}_{fileNameWithoutExtension}_{timestamp}{fileExtension}";

            var blobClient = containerClient.GetBlobClient(newFileName);

            using (var stream = file.OpenReadStream())
            {
                await blobClient.UploadAsync(stream, overwrite: true);
            }

            return newFileName;
        }

        public async Task<bool> UpdateBannerPathAsync(int busRegId, string bannerPath)
        {
            var business = await _context.BusinessProfiles
                .FirstOrDefaultAsync(b => b.BusRegId == busRegId);

            if (business == null)
                return false;

            business.BannerPath = bannerPath;
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> UpdateLogoPathAsync(int busRegId, string logoPath)
        {
            var business = await _context.BusinessProfiles
                .FirstOrDefaultAsync(b => b.BusRegId == busRegId);

            if (business == null)
                return false;

            business.LogoPath = logoPath;
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<IEnumerable<ProductSubCategory>> GetAllSubCategoriesAsync()
        {
            return await _context.product_sub_categories
                .OrderByDescending(sc => _context.ProductsNew
                    .Count(p => p.ProdSubcatId == sc.ProdSubcatId && p.IsActive))
                .ThenBy(sc => sc.ProdSubcatName)
                .ToListAsync();
        }
        public List<ProductSubCategory> GetProductSubCategoriesByBusRegId(int busRegId)
        {
            var result = (from product in _context.ProductsNew
                          join subCategory in _context.product_sub_categories
                              on product.ProdSubcatId equals subCategory.ProdSubcatId
                          join subCatImage in _context.Subcategoryimages_Busregids
                              on new { product.BusRegId, ProdSubCatId = subCategory.ProdSubcatId }
                              equals new { subCatImage.BusRegId, ProdSubCatId = subCatImage.Prod_subcat_id }
                              into subCatImageGroup
                          from subCatImage in subCatImageGroup.DefaultIfEmpty()
                          where product.BusRegId == busRegId
                          select new ProductSubCategory
                          {
                              ProdSubcatId = subCategory.ProdSubcatId,
                              ProdSubcatName = subCategory.ProdSubcatName,
                              ProdSubcatImage = subCatImage != null ? subCatImage.Prod_subcat_image : null
                          })
                          .Distinct()
                          .ToList();

            return result;
        }

        public List<ProductSubCategory> GetProductSubCategoriesByBusCatId(int busCatId)
        {
            return _context.product_sub_categories
                .Where(x => x.BuscatId == busCatId)
                .ToList();
        }

        public async Task<ProductDetailsDto> GetDetailsBySubCategoryAsync(int prodSubcatId)
        {
            var types = await _context.Product_Types
                .Where(pt => pt.ProdSubcatId == prodSubcatId)
                .OrderBy(pt => pt.ProdTypeName)
                .ToListAsync();

            var fabrics = await _context.Fabrics
                .Where(f => f.ProdSubcatId == prodSubcatId)
                .OrderBy(f => f.FabricName)
                .ToListAsync();

            var designs = await _context.Designs
                .Where(d => d.ProdSubcatId == prodSubcatId)
                .OrderBy(d => d.DesignName)
                .ToListAsync();

            var sizes = await _context.ProductSizes
                .Where(s => s.ProdSubcatId == prodSubcatId)
                .OrderBy(s => s.SizeName)
                .ToListAsync();

            return new ProductDetailsDto
            {
                ProdSubcatId = prodSubcatId,
                ProductTypes = types,
                Fabrics = fabrics,
                Designs = designs,
                Sizes = sizes
            };
        }

public async Task<IEnumerable<BusinessProfileWithDiscountDto>> GetBusinessProfilesWithDiscountedProductsAsync()
{
    // Step 1: Get max discount per business from SKU variants
    var businessDiscounts = await _context.Sku_ProductVariants
        .Where(v => v.Discount.HasValue && v.Discount > 0)
        .Include(v => v.Product)
        .GroupBy(v => v.Product.BusRegId)
        .Select(g => new
        {
            BusRegId = g.Key,
            // .Value is safe here - the Where above guarantees Discount.HasValue
            MaxDiscount = g.Max(v => v.Discount!.Value)
        })
        .OrderByDescending(g => g.MaxDiscount)
        .ToListAsync();

    // Step 2: Fetch only approved profiles
    var businessIds = businessDiscounts.Select(b => b.BusRegId).ToList();

    var businessProfiles = await _context.BusinessProfiles
        .Where(bp => businessIds.Contains(bp.BusRegId) &&
                     bp.ProfileStatus != null &&
                     bp.ProfileStatus.ToLower() == "approved")
        .ToListAsync();

    // Step 3: Fill review and connection counts
    var profileIds = businessProfiles
        .Select(p => p.BusRegId)
        .Distinct()
        .ToList();

    var reviewStats = await _context.ShopperExperiences
        .Where(e =>
            profileIds.Contains(e.BusRegId) &&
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

    var connectionStats = await _context.BusinessConnections
        .Where(c => profileIds.Contains(c.BusRegId) && c.Status)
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

    // Step 4: Merge results (preserve discount order)
    var result = businessDiscounts
        .Join(businessProfiles,
              bd => bd.BusRegId,
              bp => bp.BusRegId,
              (bd, bp) => new BusinessProfileWithDiscountDto
              {
                  Profile = bp,
                  MaxDiscount = bd.MaxDiscount
              })
        .ToList();

    return result;
}

        public async Task<List<string>> GetUniqueCountriesAsync()
        {
            // Step 1: Pull raw locations from DB — filter nulls and those with commas server-side
            var locations = await _context.BusinessProfiles
                .Where(b => b.BusinessLocation != null && b.BusinessLocation.Contains(","))
                .Select(b => b.BusinessLocation)
                .ToListAsync();

            // Step 2: Process in memory
            // loc is string? from EF; the Where above guarantees non-null but NRT
            // analysis doesn't track that, so use the null-forgiving operator (loc!)
            var countries = locations
                .Select(loc => loc!.Substring(loc.LastIndexOf(',') + 1).Trim())
                .Where(c => !string.IsNullOrWhiteSpace(c) && c != "0000")
                .Select(c => c.ToLower())
                .Distinct()
                .Select(c => char.ToUpper(c[0]) + c.Substring(1))
                .ToList();

            return countries;
        }
    }
}