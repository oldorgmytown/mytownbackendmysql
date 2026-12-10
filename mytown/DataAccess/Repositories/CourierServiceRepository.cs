using Microsoft.EntityFrameworkCore;
using mytown.Controllers.Helpers;
using mytown.DataAccess.Interfaces;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Models.mytown.DataAccess;
using MyTown.Models;
using System.Numerics;
using System.Text;

namespace mytown.DataAccess.Repositories
{
    public class CourierServiceRepository : ICourierServiceRepository
    {
        private readonly AppDbContext _context;

        public CourierServiceRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<bool> IsCourierEmailTaken(string email)
        {
            return await _context.CourierService.AnyAsync(c => c.CourierEmail == email);
        }

        public async Task SavePendingCourierVerification(PendingCourierVerification pending)
        {
            _context.PendingCourierVerifications.Add(pending);
            await _context.SaveChangesAsync();
        }

        public async Task<PendingCourierVerification> FindPendingCourierVerificationByToken(string token)
        {
            return await _context.PendingCourierVerifications.FirstOrDefaultAsync(p => p.Token == token);
        }
        public async Task DeletePendingCourierVerification(string token)
        {
            var record = await _context.PendingCourierVerifications.FirstOrDefaultAsync(p => p.Token == token);
            if (record != null)
            {
                _context.PendingCourierVerifications.Remove(record);
                await _context.SaveChangesAsync();
            }
        }
        public async Task<CourierService> RegisterCourier(CourierService courier)
        {
            _context.CourierService.Add(courier);
            await _context.SaveChangesAsync();
            return courier;
        }

        //resend email 
        public async Task<PendingCourierVerification?> FindPendingVerificationByEmail(string email)
        {
            return await _context.PendingCourierVerifications
                .FirstOrDefaultAsync(p =>
                    p.Email == email &&
                    p.ExpiryDate > DateTime.UtcNow
                );
        }


        public async Task RemoveVerification(PendingCourierVerification verification)
        {
            _context.PendingCourierVerifications.Remove(verification);
            await _context.SaveChangesAsync();
        }

        public async Task SavePendingVerification(PendingCourierVerification pending)
        {
            _context.PendingCourierVerifications.Add(pending);
            await _context.SaveChangesAsync();
        }

        //add bank account details
        public async Task SaveCourierAccountDetails(CourierAccountDetail accountDetail)
        {
            _context.CourierAccountDetails.Add(accountDetail);
            await _context.SaveChangesAsync();
        }


        //Upload CVS file for courier branches

        //public async Task<List<CourierBranchCsvRowDto>> ParseAndValidateCsv(IFormFile file)
        //{
        //    var result = new List<CourierBranchCsvRowDto>();

        //    // Load courier services once
        //    var courierServices = await _context.CourierService
        //        .Where(c => !string.IsNullOrWhiteSpace(c.CourierServiceName))
        //        .GroupBy(c => c.CourierServiceName.ToLower().Trim())
        //        .Select(g => new
        //        {
        //            Name = g.Key,
        //            CourierId = g.First().CourierId
        //        })
        //        .ToDictionaryAsync(x => x.Name, x => x.CourierId);

        //    using var stream = new StreamReader(file.OpenReadStream(), Encoding.UTF8);

        //    int rowNumber = 0;

        //    while (!stream.EndOfStream)
        //    {
        //        string line = await stream.ReadLineAsync();

        //        // Skip blank lines
        //        if (string.IsNullOrWhiteSpace(line))
        //            continue;

        //        // Remove BOM if present
        //        line = line.Trim('\uFEFF');

        //        rowNumber++;

        //        // Skip header row
        //        if (rowNumber == 1)
        //            continue;

        //        // Detect delimiter automatically
        //        char delimiter = DetectDelimiter(line);

        //        var raw = SplitDelimitedLine(line, delimiter)
        //            .Select(x => x.Trim())
        //            .ToList();

        //        // Skip fully empty rows
        //        if (raw.All(string.IsNullOrWhiteSpace))
        //            continue;

        //        // Must contain 15 columns
        //        if (raw.Count != 15)
        //        {
        //            result.Add(new CourierBranchCsvRowDto
        //            {
        //                RowNumber = rowNumber,
        //                IsValid = false
        //            });

        //            continue;
        //        }

        //        var dto = new CourierBranchCsvRowDto
        //        {
        //            RowNumber = rowNumber,
        //            CourierServiceName = raw[0],
        //            Country = raw[1],
        //            State = raw[2],
        //            City = raw[3],
        //            Town = raw[4],
        //            BranchAddress = raw[5],
        //            BranchPhoneNumber = raw[6],
        //            BranchEmailId = raw[7],
        //            BranchContactPerson = raw[8],
        //            Destinations = raw[9],
        //            ShippingMode = raw[10],
        //            DistanceRange = raw[11],
        //            WeightRange = raw[12],
        //            Charges = decimal.TryParse(raw[13], out var charges) ? charges : 0,
        //            EstimateDaysRaw = raw[14],
        //            EstimateDays = CsvValidationHelper.ExtractMaxDays(raw[14])
        //        };

        //        // Courier exists check
        //        bool courierExists = courierServices.TryGetValue(
        //            dto.CourierServiceName.ToLower().Trim(),
        //            out int courierId
        //        );

        //        if (courierExists)
        //            dto.CourierId = courierId;

        //        dto.IsValid =
        //            courierExists &&
        //            !string.IsNullOrWhiteSpace(dto.CourierServiceName) &&
        //            !string.IsNullOrWhiteSpace(dto.Country) &&
        //            !string.IsNullOrWhiteSpace(dto.State) &&
        //            !string.IsNullOrWhiteSpace(dto.City) &&
        //            !string.IsNullOrWhiteSpace(dto.Town) &&
        //            !string.IsNullOrWhiteSpace(dto.BranchAddress) &&
        //            CsvValidationHelper.IsValidPhone(dto.BranchPhoneNumber) &&
        //            CsvValidationHelper.IsValidEmail(dto.BranchEmailId) &&
        //            CsvValidationHelper.IsCommaSeparatedList(dto.Destinations) &&
        //            (
        //                dto.ShippingMode.Equals("air", StringComparison.OrdinalIgnoreCase) ||
        //                dto.ShippingMode.Equals("surface", StringComparison.OrdinalIgnoreCase)
        //            ) &&
        //            dto.Charges > 0 &&
        //            dto.EstimateDays > 0;

        //        result.Add(dto);
        //    }

        //    return result;
        //}

        //private static char DetectDelimiter(string line)
        //{
        //    if (line.Contains('\t'))
        //        return '\t';

        //    if (line.Contains(';'))
        //        return ';';

        //    return ',';
        //}

        //private static List<string> SplitDelimitedLine(string line, char delimiter)
        //{
        //    var result = new List<string>();
        //    var current = new StringBuilder();

        //    bool inQuotes = false;

        //    for (int i = 0; i < line.Length; i++)
        //    {
        //        char c = line[i];

        //        if (c == '"')
        //        {
        //            // Escaped quote ""
        //            if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
        //            {
        //                current.Append('"');
        //                i++;
        //            }
        //            else
        //            {
        //                inQuotes = !inQuotes;
        //            }
        //        }
        //        else if (c == delimiter && !inQuotes)
        //        {
        //            result.Add(current.ToString().Trim());
        //            current.Clear();
        //        }
        //        else
        //        {
        //            current.Append(c);
        //        }
        //    }

        //    result.Add(current.ToString().Trim());

        //    return result;
        //}


        public async Task<List<CourierBranchCsvRowDto>> ParseAndValidateCsv(IFormFile file)
        {
            var result = new List<CourierBranchCsvRowDto>();

            // Load all courier services once 
            var courierServices = await _context.CourierService
                .GroupBy(c => c.CourierServiceName.ToLower())
                .Select(g => new
                {
                    Name = g.Key,
                    CourierId = g.First().CourierId
                })
                .ToDictionaryAsync(x => x.Name, x => x.CourierId);

            using var stream = new StreamReader(file.OpenReadStream());
            int rowNumber = 0;

            while (!stream.EndOfStream)
            {
                string line = await stream.ReadLineAsync();
                rowNumber++;

                if (rowNumber == 1)
                    continue; // skip header

                var raw = SplitCsvLine(line);

                if (raw.Count != 15)
                {
                    result.Add(new CourierBranchCsvRowDto
                    {
                        RowNumber = rowNumber,
                        IsValid = false
                    });
                    continue;
                }

                var dto = new CourierBranchCsvRowDto
                {
                    RowNumber = rowNumber,
                    CourierServiceName = raw[0],
                    Country = raw[1],
                    State = raw[2],
                    City = raw[3],
                    Town = raw[4],
                    BranchAddress = raw[5],
                    BranchPhoneNumber = raw[6],
                    BranchEmailId = raw[7],
                    BranchContactPerson = raw[8],
                    Destinations = raw[9],
                    ShippingMode = raw[10],
                    DistanceRange = raw[11],
                    WeightRange = raw[12],
                    Charges = decimal.TryParse(raw[13], out var p) ? p : 0,
                    EstimateDaysRaw = raw[14],
                    EstimateDays = CsvValidationHelper.ExtractMaxDays(raw[14])
                };

                // 🔹 Check if CourierService exists
                bool courierExists = courierServices.TryGetValue(
                    dto.CourierServiceName?.ToLower() ?? "",
                    out int courierId
                );

                if (courierExists)
                {
                    dto.CourierId = courierId;
                }

                dto.IsValid =
                    courierExists &&
                    !string.IsNullOrWhiteSpace(dto.CourierServiceName) &&
                    !string.IsNullOrWhiteSpace(dto.Country) &&
                    !string.IsNullOrWhiteSpace(dto.State) &&
                    !string.IsNullOrWhiteSpace(dto.City) &&
                    !string.IsNullOrWhiteSpace(dto.Town) &&
                    !string.IsNullOrWhiteSpace(dto.BranchAddress) &&
                    CsvValidationHelper.IsValidPhone(dto.BranchPhoneNumber) &&
                    CsvValidationHelper.IsValidEmail(dto.BranchEmailId) &&
                    CsvValidationHelper.IsCommaSeparatedList(dto.Destinations) &&
                    (dto.ShippingMode.Equals("air", StringComparison.OrdinalIgnoreCase) ||
                     dto.ShippingMode.Equals("surface", StringComparison.OrdinalIgnoreCase)) &&
                    dto.Charges > 0 &&
                    dto.EstimateDays > 0;

                result.Add(dto);
            }

            return result;
        }

        private static List<string> SplitCsvLine(string line)
        {
            var result = new List<string>();
            var current = new StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];

                if (c == '"')
                {
                    inQuotes = !inQuotes;
                    continue;
                }

                if (c == ',' && !inQuotes)
                {
                    result.Add(current.ToString().Trim());
                    current.Clear();
                }
                else
                {
                    current.Append(c);
                }
            }

            result.Add(current.ToString().Trim());
            return result;
        }





        public async Task<string> SaveCourierBranchesAsync(List<CourierBranchCsvRowDto> rows)
        {
            if (rows == null || !rows.Any())
                throw new Exception("No data received.");

            if (rows.Any(r => !r.IsValid))
                throw new Exception("Some rows are invalid. Please fix them before saving.");

            int skippedDuplicates = 0;
            int newRowsAdded = 0;

            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                foreach (var r in rows)
                {
                    var branch = await _context.CourierBranches.FirstOrDefaultAsync(b =>
                        b.CourierId == r.CourierId &&
                        b.BranchEmailId == r.BranchEmailId
                    );

                    if (branch == null)
                    {
                        branch = new CourierBranch
                        {
                            CourierId = r.CourierId,
                            CourierServiceName = r.CourierServiceName,
                            Country = r.Country,
                            State = r.State,
                            City = r.City,
                            Town = r.Town,
                            BranchAddress = r.BranchAddress,
                            BranchPhoneNumber = r.BranchPhoneNumber,
                            BranchEmailId = r.BranchEmailId,
                            BranchContactPerson = r.BranchContactPerson,
                            IsActive = true
                        };

                        _context.CourierBranches.Add(branch);
                        await _context.SaveChangesAsync();
                    }

            bool serviceExists = await _context.CourierBranchServices.AnyAsync(s =>
                s.BranchId == branch.BranchId &&
                s.ShippingMode == r.ShippingMode &&
                s.DistanceRange == r.DistanceRange &&
                s.WeightRange == r.WeightRange &&
                 s.Destinations == r.Destinations
            );

            if (serviceExists)
            {
                skippedDuplicates++;
                continue;
            }
                    //commision and gst addition
                    decimal basePrice = r.Charges;

                    // GST on base price
                    decimal gstAmount = Math.Round(basePrice * 0.18m, 2);

                    // MyTown commission on base price
                    decimal commissionAmount = Math.Round(basePrice * 0.20m, 2);

                    // Final amount
                    decimal finalCharge = Math.Round(basePrice + gstAmount + commissionAmount, 2);

                    var serviceEntity = new CourierBranchService
                    {
                        BranchId = branch.BranchId,
                        ShippingMode = r.ShippingMode,
                        DistanceRange = r.DistanceRange,
                        WeightRange = r.WeightRange,

                        // Original courier/base rate
                        BaseCharges = basePrice,

                        // Base + GST + MyTown commission
                        Charges = finalCharge,

                        EstimateDays = r.EstimateDays,
                        Destinations = r.Destinations
                    };

                    _context.CourierBranchServices.Add(serviceEntity);
            newRowsAdded++;
        }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                if (skippedDuplicates > 0)
                {
                    return $"{newRowsAdded} new rows added. Duplicate data already exists in DB for {skippedDuplicates} rows.";
                }

                // Get courierId safely
                var courierId = rows.FirstOrDefault()?.CourierId;

                if (courierId.HasValue)
                {
                    var courier = await _context.CourierService
                        .FirstOrDefaultAsync(c => c.CourierId == courierId.Value);

                    if (courier != null)
                    {
                        // Optional validation (recommended)
                        bool hasBranches = await _context.CourierBranches
                            .AnyAsync(b => b.CourierId == courierId.Value);

                        bool hasServices = await _context.CourierBranchServices
                            .AnyAsync(s => s.CourierBranch.CourierId == courierId.Value);

                        if (hasBranches && hasServices)
                        {
                            courier.ProfileStatus = "Complete";
                            await _context.SaveChangesAsync();
                        }
                    }
                }
                    return "All rows saved successfully.";
    }
    catch (Exception ex)
    {
        await transaction.RollbackAsync();
        throw new Exception("SAVE ERROR: " + ex.Message);
    }
}


        public async Task<List<BestcourierinfoDto>> GetBestCourierOptions(
    string storeCity,
    string storeState,
    string storeCountry,
    string shopperState,
    decimal productWeightKg)
        {
            try
            {
                var city = (storeCity ?? "").Trim().ToLower();
                var state = (storeState ?? "").Trim().ToLower();
                var country = (storeCountry ?? "").Trim().ToLower();
                var shopperStateNorm = (shopperState ?? "").Trim();

                // No store location means we can't pick a branch
                if (city == "" || state == "" || country == "")
                    return new List<BestcourierinfoDto>();

                // Only branches located in the store's city/state/country
                var data = await (
                    from branch in _context.CourierBranches
                    join service in _context.CourierBranchServices
                        on branch.BranchId equals service.BranchId
                    where !string.IsNullOrEmpty(service.Destinations)
                          && branch.City.Trim().ToLower() == city
                          && branch.State.Trim().ToLower() == state
                          && branch.Country.Trim().ToLower() == country
                    select new
                    {
                        branch.BranchId,
                        service.Destinations,
                        service.ShippingMode,
                        service.Charges,
                        service.WeightRange,
                        service.EstimateDays
                    }
                )
                .AsNoTracking()
                .ToListAsync();

                // Match shopper's destination STATE
                var matchingCouriers = data
                    .Where(x =>
                        x.Destinations
                            .Split(',', StringSplitOptions.RemoveEmptyEntries)
                            .Select(d => d.Trim())
                            .Any(d => string.Equals(
                                d,
                                shopperStateNorm,
                                StringComparison.OrdinalIgnoreCase)));

                var bestCourierOptions = matchingCouriers
                    .Select(x =>
                    {
                        var maxWeight = ExtractMaxWeight(x.WeightRange);
                        var maxDays = x.EstimateDays ?? GetMaxDeliveryDays(x.ShippingMode);

                        return new
                        {
                            Dto = new BestcourierinfoDto
                            {
                                BranchId = x.BranchId,
                                ShippingMode = x.ShippingMode,
                                Cost = x.Charges, // no extra amount, DB charge only
                                MaxDeliveryDays = maxDays,
                                DeliveryDaysRange = GetDeliveryRangeText(maxDays),
                                EstimatedDeliveryDate = GetEstimatedDeliveryDate(maxDays)
                            },
                            MaxWeight = maxWeight
                        };
                    })
                    .Where(x => x.MaxWeight >= productWeightKg)

                    // One best option per shipping mode
                    .GroupBy(x => x.Dto.ShippingMode.ToLower())
                    .Select(g => g.OrderBy(x => x.Dto.Cost).First().Dto)
                    .ToList();

                return bestCourierOptions;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Exception in GetBestCourierOptions: {ex}");
                return new List<BestcourierinfoDto>();
            }
        }
        // public async Task<List<BestcourierinfoDto>> GetBestCourierOptions(
        //string storeCity,
        //string storeState,
        //string storeCountry,
        //string shopperState,
        //decimal productWeightKg)
        // {
        //     try
        //     {
        //         var data = await (
        //             from branch in _context.CourierBranches
        //             join service in _context.CourierBranchServices
        //                 on branch.BranchId equals service.BranchId
        //             where !string.IsNullOrEmpty(service.Destinations)
        //             select new
        //             {
        //                 branch.BranchId,
        //                 service.Destinations,
        //                 service.ShippingMode,
        //                 service.Charges,
        //                 service.WeightRange,
        //                 service.EstimateDays
        //             }
        //         )
        //         .AsNoTracking()
        //         .ToListAsync();

        //         // Match shopper's destination STATE
        //         var matchingCouriers = data
        //             .Where(x =>
        //                 x.Destinations
        //                     .Split(',', StringSplitOptions.RemoveEmptyEntries)
        //                     .Select(d => d.Trim())
        //                     .Any(d =>
        //                         string.Equals(
        //                             d,
        //                             shopperState?.Trim(),
        //                             StringComparison.OrdinalIgnoreCase
        //                         )
        //                     )
        //             );

        //         var bestCourierOptions = matchingCouriers
        //             .Select(x =>
        //             {
        //                 var maxWeight = ExtractMaxWeight(x.WeightRange);
        //                 var maxDays = x.EstimateDays ?? GetMaxDeliveryDays(x.ShippingMode);

        //                 // DB charge already contains your first 20% commission.
        //                 decimal finalCharge = x.Charges;

        //                 // Additional 20% only when STORE is outside Maharashtra/Kolhapur.
        //                 bool storeIsKolhapurMaharashtra =
        //                     //string.Equals(
        //                     //    storeState?.Trim(),
        //                     //    "Maharashtra",
        //                     //    StringComparison.OrdinalIgnoreCase
        //                     //)
        //                     //&&
        //                     string.Equals(
        //                         storeCity?.Trim(),
        //                         "Kolhapur",
        //                         StringComparison.OrdinalIgnoreCase
        //                     );

        //                 //if (!storeIsKolhapurMaharashtra)
        //                 //{
        //                 //    finalCharge = Math.Round(
        //                 //        finalCharge * 1.20m,
        //                 //        2
        //                 //    );
        //                 //}

        //                 return new
        //                 {
        //                     Dto = new BestcourierinfoDto
        //                     {
        //                         BranchId = x.BranchId,
        //                         ShippingMode = x.ShippingMode,
        //                         Cost = finalCharge,
        //                         MaxDeliveryDays = maxDays,
        //                         DeliveryDaysRange = GetDeliveryRangeText(maxDays),
        //                         EstimatedDeliveryDate =
        //                             GetEstimatedDeliveryDate(maxDays)
        //                     },
        //                     MaxWeight = maxWeight
        //                 };
        //             })
        //             .Where(x => x.MaxWeight >= productWeightKg)

        //             // One best option per shipping mode
        //             .GroupBy(x => x.Dto.ShippingMode.ToLower())
        //             .Select(g => g.OrderBy(x => x.Dto.Cost).First().Dto)
        //             .ToList();

        //         return bestCourierOptions;
        //     }
        //     catch (Exception ex)
        //     {
        //         Console.WriteLine(
        //             $"Exception in GetBestCourierOptions: {ex.Message}"
        //         );

        //         return new List<BestcourierinfoDto>();
        //     }
        // }





        private decimal ExtractMaxWeight(string weightRange)
        {
            if (string.IsNullOrEmpty(weightRange)) return 0;
            var parts = weightRange.Split('-', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) return 0;
            var max = parts[1].ToLower().Replace("kg", "").Trim();
            return decimal.TryParse(max, out var result) ? result : 0;
        }



        private int ExtractMaxDistance(string distanceRange)
        {
            if (string.IsNullOrEmpty(distanceRange)) return 0;
            var parts = distanceRange.Split('-', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) return 0;
            var max = parts[1].ToLower().Replace("km", "").Trim();
            return int.TryParse(max, out var result) ? result : 0;
        }

        private string GetDeliveryRangeText(int maxDays)
        {
            if (maxDays <= 1) return "1 day";
            if (maxDays == 2) return "1–2 days";
            if (maxDays == 3) return "2–3 days";
            if (maxDays == 4) return "3–4 days";
            if (maxDays == 5) return "3–5 days";
            return "5–7 days";
        }
        private int GetMaxDeliveryDays(string shippingMode)
        {
            return shippingMode.ToLower() switch
            {
                "air" => 2,
                "surface" => 5,
                _ => 7
            };
        }

        private string GetEstimatedDeliveryDate(int maxDays)
        {
            var deliveryDate = DateTime.Today.AddDays(maxDays);
            return deliveryDate.ToString("MMM dd, yyyy"); // Jan 22, 2026
        }



        public async Task<ShopperRegister?> GetShopperByIdAsync(int shopperId)
        {
            return await _context.ShopperRegisters
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.ShopperRegId == shopperId);
        }
        public async Task<ShopperAlternateAddress?> GetAlternateAddressByShopperIdAsync(int shopperId)
        {
            return await _context.ShopperAlternateAddresses
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.ShopperRegId == shopperId &&
                    !x.IsDeleted);
        }
        public async Task<Dictionary<int, BusinessRegister>> GetStoresByIdsAsync(List<int> storeIds)
        {
            return await _context.BusinessRegisters
                .Where(b => storeIds.Contains(b.BusRegId))
                .AsNoTracking()
                .ToDictionaryAsync(b => b.BusRegId);
        }

        public async Task<Dictionary<int, decimal>> GetStoreWeightsAsync(
     int shopperId,
     List<int> storeIds)
        {
            return await (
                from cart in _context.addtocart
                join sku in _context.Sku_ProductVariants
                    on cart.SkuId equals sku.SkuId
                where cart.ShopperRegId == shopperId
                      && storeIds.Contains(cart.BusRegId)
                      && cart.orderstatus == "cart"
                group new { cart, sku } by cart.BusRegId into g
                select new
                {
                    StoreId = g.Key,
                    TotalWeight = g.Sum(x =>
                        (x.sku.Weight ?? 0) * x.cart.ProdQty)
                }
            ).ToDictionaryAsync(x => x.StoreId, x => x.TotalWeight);
        }


        public async Task<GuestDetailsDto> GetGuestDetailsByIdAsync(int guestRegId)
        {
            return await _context.GuestRegisters
                .Where(g => g.GuestRegId == guestRegId)
                .Select(g => new GuestDetailsDto
                {
                    GuestRegId = g.GuestRegId,
                    Username = g.Username,
                    Email = g.Email,
                    PhoneNumber = g.PhoneNumber,
                    Address = g.Address,
                    Town = g.Town,
                    City = g.City,
                    State = g.State,
                    Country = g.Country,
                    PostalCode = g.PostalCode
                })
                .FirstOrDefaultAsync();
        }
        public async Task<BestcourierinfoDto?> FindMatchingTransporterAsync(
     string storeTown,
     string storeCity,
     string storeState,
     string storeCountry,

     string shopperTown,
     string shopperCity,
     string shopperState,
     string shopperCountry,

     decimal packageWeightKg)
        {
            DateTime bookingDateTime =
                TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
                    DateTime.UtcNow,
                    "India Standard Time");

            var matchingPlan = await (
                from plan in _context.TransporterTravelPlans

                join transporter in _context.TransporterRegisters
                    on plan.TransporterRegId equals transporter.TransporterRegId

                where

                    // Active plan
                    plan.IsActive

                    &&

                    plan.PlanStatus == "Available"

                    &&

                    // Transporter trip should not start already
                    plan.StartDate > bookingDateTime

                    &&

                    // Weight check
                    plan.MaxWeightKg >= packageWeightKg

                    &&

                    // Exact pickup location match
                   EF.Functions.Like(plan.StartTown, storeTown)
                    && EF.Functions.Like(plan.StartCity, storeCity)
                    && EF.Functions.Like(plan.StartState, storeState)
                    && EF.Functions.Like(plan.StartCountry, storeCountry)

                    && EF.Functions.Like(plan.DestinationTown, shopperTown)
                    && EF.Functions.Like(plan.DestinationCity, shopperCity)
                    && EF.Functions.Like(plan.DestinationState, shopperState)
                    && EF.Functions.Like(plan.DestinationCountry, shopperCountry)

                // oldest created plan gets priority
                orderby plan.CreatedAt ascending

                select new
                {
                    plan.PlanId,
                    plan.TransporterRegId,
                    transporter.TransporterName,
                    plan.VehicleType,
                    plan.StartDate,
                    plan.ArrivalDate,
                    plan.MaxWeightKg
                }
            )
            .AsNoTracking()
            .FirstOrDefaultAsync();

            if (matchingPlan == null)
                return null;

            int estimatedDays =
                Math.Max(
                    1,
                    (matchingPlan.ArrivalDate.Date -
                     matchingPlan.StartDate.Date).Days);

            string deliveryRange =
                estimatedDays <= 1
                ? "Same day / Next day"
                : $"{estimatedDays} days";

            string estimatedDeliveryDate =
                matchingPlan.ArrivalDate
                .ToString(
                    "MMM dd, yyyy",
                    System.Globalization.CultureInfo.InvariantCulture);

            return new BestcourierinfoDto
            {
                BranchId = 0,

                ShippingMode = "P2P",

                Cost = 0,

                MaxDeliveryDays = estimatedDays,

                DeliveryDaysRange = deliveryRange,

                EstimatedDeliveryDate = estimatedDeliveryDate,

                // Transporter Info
                TransporterRegId = matchingPlan.TransporterRegId,

                TransporterPlanId = matchingPlan.PlanId,

                TransporterName = matchingPlan.TransporterName,

                VehicleType = matchingPlan.VehicleType
            };
        }



    

        public async Task<BestcourierinfoDto?> FindMatchingTransporterByLocationAsync(
            string storeTown,
            string storeCity,
            string storeState,
            string storeCountry,

            string shopperTown,
            string shopperCity,
            string shopperState,
            string shopperCountry)
        {
            DateTime bookingDateTime =
                TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
                    DateTime.UtcNow,
                    "India Standard Time");

            var matchingPlan = await (
                from plan in _context.TransporterTravelPlans

                join transporter in _context.TransporterRegisters
                    on plan.TransporterRegId equals transporter.TransporterRegId

                where
                    plan.IsActive
                    && plan.PlanStatus == "Available"
                    && plan.StartDate > bookingDateTime

                    // Exact pickup/destination location match — no weight check
                    && EF.Functions.Like(plan.StartTown, storeTown)
                    && EF.Functions.Like(plan.StartCity, storeCity)
                    && EF.Functions.Like(plan.StartState, storeState)
                    && EF.Functions.Like(plan.StartCountry, storeCountry)

                    && EF.Functions.Like(plan.DestinationTown, shopperTown)
                    && EF.Functions.Like(plan.DestinationCity, shopperCity)
                    && EF.Functions.Like(plan.DestinationState, shopperState)
                    && EF.Functions.Like(plan.DestinationCountry, shopperCountry)

                orderby plan.CreatedAt ascending

                select new
                {
                    plan.PlanId,
                    plan.TransporterRegId,
                    transporter.TransporterName,
                    plan.VehicleType,
                    plan.StartDate,
                    plan.ArrivalDate
                }
            )
            .AsNoTracking()
            .FirstOrDefaultAsync();

            if (matchingPlan == null)
                return null;

            int estimatedDays =
                Math.Max(1, (matchingPlan.ArrivalDate.Date - matchingPlan.StartDate.Date).Days);

            string deliveryRange =
                estimatedDays <= 1
                ? "Same day / Next day"
                : $"{estimatedDays} days";

            string estimatedDeliveryDate =
                matchingPlan.ArrivalDate
                .ToString("MMM dd, yyyy", System.Globalization.CultureInfo.InvariantCulture);

            return new BestcourierinfoDto
            {
                BranchId = 0,
                ShippingMode = "P2P",
                Cost = 0,
                MaxDeliveryDays = estimatedDays,
                DeliveryDaysRange = deliveryRange,
                EstimatedDeliveryDate = estimatedDeliveryDate,
                TransporterRegId = matchingPlan.TransporterRegId,
                TransporterPlanId = matchingPlan.PlanId,
                TransporterName = matchingPlan.TransporterName,
                VehicleType = matchingPlan.VehicleType
            };
        }

        //using pincode
        public async Task<BestcourierinfoDto?> FindMatchingTransporterByPincodeAsync(
            string storePincode,
            string shopperPincode,
            decimal packageWeight)
        {
            DateTime bookingDateTime =
                TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
                    DateTime.UtcNow,
                    "India Standard Time");

            var matchingPlan = await (
                from plan in _context.TransporterTravelPlans

                join transporter in _context.TransporterRegisters
                    on plan.TransporterRegId equals transporter.TransporterRegId

                where
                    plan.IsActive
                    && plan.PlanStatus == "Available"
                    && plan.StartDate > bookingDateTime

                    // Exact pickup/destination pincode match
                    && plan.StartLocationPin == storePincode
                    && plan.DestinationPin == shopperPincode

                    // Weight check
                    && plan.MaxWeightKg >= packageWeight

                orderby plan.CreatedAt ascending

                select new
                {
                    plan.PlanId,
                    plan.TransporterRegId,
                    transporter.TransporterName,
                    plan.VehicleType,
                    plan.StartDate,
                    plan.ArrivalDate
                }
            )
            .AsNoTracking()
            .FirstOrDefaultAsync();

            if (matchingPlan == null)
                return null;

            int estimatedDays =
                Math.Max(1, (matchingPlan.ArrivalDate.Date - matchingPlan.StartDate.Date).Days);

            string deliveryRange =
                estimatedDays <= 1
                ? "Same day / Next day"
                : $"{estimatedDays} days";

            string estimatedDeliveryDate =
                matchingPlan.ArrivalDate
                .ToString("MMM dd, yyyy", System.Globalization.CultureInfo.InvariantCulture);

            return new BestcourierinfoDto
            {
                BranchId = 0,
                ShippingMode = "P2P",
                Cost = 0,
                MaxDeliveryDays = estimatedDays,
                DeliveryDaysRange = deliveryRange,
                EstimatedDeliveryDate = estimatedDeliveryDate,
                TransporterRegId = matchingPlan.TransporterRegId,
                TransporterPlanId = matchingPlan.PlanId,
                TransporterName = matchingPlan.TransporterName,
                VehicleType = matchingPlan.VehicleType
            };
        }

        public async Task<List<BestcourierinfoDto>> GetCourierPricingByLocation(
            string storeTown,
            string storeCity,
            string storeState,
            string storeCountry,
            string shopperState)
        {
            try
            {
                var data = await (
                    from branch in _context.CourierBranches
                    join service in _context.CourierBranchServices
                        on branch.BranchId equals service.BranchId
                    where !string.IsNullOrEmpty(service.Destinations)
                    select new
                    {
                        branch.BranchId,
                        service.Destinations,
                        service.ShippingMode,
                        service.Charges,
                        service.EstimateDays
                    }
                )
                .AsNoTracking()
                .ToListAsync();

                // Match shopper's destination STATE only — no weight filtering.
                // storeTown/storeCity/storeCountry are accepted for signature
                // consistency and future filtering; not used in state matching today.
                var matchingCouriers = data
                    .Where(x =>
                        x.Destinations
                            .Split(',', StringSplitOptions.RemoveEmptyEntries)
                            .Select(d => d.Trim())
                            .Any(d =>
                                string.Equals(
                                    d,
                                    shopperState?.Trim(),
                                    StringComparison.OrdinalIgnoreCase
                                )
                            )
                    );

                var pricingOptions = matchingCouriers
                    .Select(x =>
                    {
                        var maxDays = x.EstimateDays ?? GetMaxDeliveryDays(x.ShippingMode);

                        return new BestcourierinfoDto
                        {
                            BranchId = x.BranchId,
                            ShippingMode = x.ShippingMode,
                            Cost = x.Charges,
                            MaxDeliveryDays = maxDays,
                            DeliveryDaysRange = GetDeliveryRangeText(maxDays),
                            EstimatedDeliveryDate = GetEstimatedDeliveryDate(maxDays)
                        };
                    })

                    // One cheapest option per shipping mode
                    .GroupBy(x => x.ShippingMode.ToLower())
                    .Select(g => g.OrderBy(x => x.Cost).First())
                    .ToList();

                return pricingOptions;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Exception in GetCourierPricingByLocation: {ex.Message}");
                return new List<BestcourierinfoDto>();
            }
        }

        public async Task<CourierAccountDetail?> GetCourierAccountDetailByCourierId(int courierId)
        {
            return await _context.CourierAccountDetails
                .FirstOrDefaultAsync(c => c.CourierId == courierId);
        }

        public async Task UpdateCourierAccountDetails(CourierAccountDetail accountDetail)
        {
            accountDetail.CreatedDate = DateTime.UtcNow;
            _context.CourierAccountDetails.Update(accountDetail);
            await _context.SaveChangesAsync();
        }

        //multiple transporters for same route TO QA
        // Open plans that start after booking time and can carry the weight
        private IQueryable<PlanLeg> CandidatePlans(decimal packageWeight, DateTime now)
        {
            return from plan in _context.TransporterTravelPlans
                   join t in _context.TransporterRegisters
                       on plan.TransporterRegId equals t.TransporterRegId
                   where plan.IsActive
                      && plan.PlanStatus == "Available"
                      && plan.StartDate > now
                      && plan.MaxWeightKg >= packageWeight
                   select new PlanLeg
                   {
                       PlanId = plan.PlanId,
                       TransporterRegId = plan.TransporterRegId,
                       TransporterName = t.TransporterName,
                       VehicleType = plan.VehicleType,
                       StartLocationPin = plan.StartLocationPin,
                       DestinationPin = plan.DestinationPin,
                       StartDate = plan.StartDate,
                       ArrivalDate = plan.ArrivalDate,
                       CreatedAt = plan.CreatedAt
                   };
        }

        public async Task<PlanLeg?> GetDirectPlanAsync(
            string storePincode, string shopperPincode, decimal packageWeight, DateTime now)
        {
            return await CandidatePlans(packageWeight, now)
                .Where(p => p.StartLocationPin == storePincode
                         && p.DestinationPin == shopperPincode)
                .OrderBy(p => p.CreatedAt)
                .AsNoTracking()
                .FirstOrDefaultAsync();
        }

        public async Task<List<PlanLeg>> GetPlansStartingAtAsync(
            string startPincode, decimal packageWeight, DateTime now)
        {
            return await CandidatePlans(packageWeight, now)
                .Where(p => p.StartLocationPin == startPincode)
                .AsNoTracking()
                .ToListAsync();
        }

        public async Task<List<PlanLeg>> GetPlansEndingAtAsync(
            string destinationPincode, decimal packageWeight, DateTime now)
        {
            return await CandidatePlans(packageWeight, now)
                .Where(p => p.DestinationPin == destinationPincode)
                .AsNoTracking()
                .ToListAsync();
        }

        public async Task<List<PlanLeg>> GetPlansBetweenAsync(
            List<string> startPincodes, List<string> endPincodes, decimal packageWeight, DateTime now)
        {
            return await CandidatePlans(packageWeight, now)
                .Where(p => startPincodes.Contains(p.StartLocationPin)
                         && endPincodes.Contains(p.DestinationPin))
                .AsNoTracking()
                .ToListAsync();
        }
    }
}


