using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using MimeKit.Encodings;
using mytown.DataAccess.Interfaces;
using mytown.DTOs;
using mytown.Helpers;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Services.Interfaces;
using Stripe;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using static mytown.Services.Implementations.CourierServiceHandler;

namespace mytown.Services.Implementations
{
    public class CourierServiceHandler : ICourierServiceHandler
    {
        private readonly ICourierServiceRepository _repo;
        private readonly IEmailService _emailService;
        private readonly IVerificationLinkBuildercourier _verificationLinkBuilder;
        private readonly IConfiguration _configuration;
        private readonly ILogger<CourierService> _logger;
        private readonly HttpClient _httpClient;
        private readonly ILocalPlanRepository _localRepo;

        public CourierServiceHandler(
            ICourierServiceRepository repo,
            IEmailService emailService,
            IVerificationLinkBuildercourier verificationLinkBuilder,
            IConfiguration configuration,
            ILogger<CourierService> logger, HttpClient httpClient, ILocalPlanRepository localRepo)
        {
            _repo = repo;
            _emailService = emailService;
            _verificationLinkBuilder = verificationLinkBuilder;
            _configuration = configuration;
            _logger = logger;
            _httpClient = httpClient;
            _localRepo = localRepo;
        }

          // add to the constructor too

        private const decimal LocalDeliveryCharge = 25m;
        private const int LocalMaxPackagesPerSlot = 2;
        private static readonly string[] LocalActiveStatuses = { "Pending", "Assigned" };

        public async Task<bool> IsCourierEmailTakenAsync(string email)
        {
            return await _repo.IsCourierEmailTaken(email);
        }

        public async Task<CourierService?> RegisterCourierAsync(CourierServiceDto courierDto, bool sendVerification = true)
        {
            if (courierDto == null) return null;

            // check email
            if (await _repo.IsCourierEmailTaken(courierDto.CourierEmail))
                return null;

            if (sendVerification)
            {
                // create pending verification and send email
                var token = Guid.NewGuid().ToString();
                var expiry = DateTime.UtcNow.AddHours(24);
                var frontendBaseUrl = _configuration["FrontendBaseUrl"] ?? "";
                var link = _verificationLinkBuilder.BuildLink(frontendBaseUrl, token);

                string jsonPayload = JsonSerializer.Serialize(courierDto);

                var pending = new PendingCourierVerification
                {
                    Email = courierDto.CourierEmail,
                    Token = token,
                    ExpiryDate = expiry,
                    JsonPayload = jsonPayload
                };

                await _repo.SavePendingCourierVerification(pending);
                await _emailService.SendVerificationEmail(courierDto.CourierEmail, link);
                return null; // registration deferred until verification
            }
            else
            {
                // register immediately
                var hashed = BCrypt.Net.BCrypt.HashPassword(courierDto.Password);

                var courier = new CourierService
                {
                    CourierServiceName = courierDto.CourierServiceName,
                    CourierWebsiteName = courierDto.CourierWebsiteName,
                    CourierPhone = courierDto.CourierPhone,
                    CourierEmail = courierDto.CourierEmail,

                    //  Address (MISSING BEFORE)
                    Address = courierDto.Address,
                    Town = courierDto.Town,
                    City = courierDto.City,
                    State = courierDto.State,
                    Country = courierDto.Country,
                    PostalCode = courierDto.PostalCode,

                    //  Security
                    Password = hashed,
                    IsEmailVerified = true,
                    RegisteredDate = DateTime.UtcNow,

                    IsCity = courierDto.IsCity,
                    IsState = courierDto.IsState,
                };

                var created = await _repo.RegisterCourier(courier);
                return created;
            }
        }

        public async Task<CourierService?> VerifyCourierEmailAsync(string token)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;

            var pending = await _repo.FindPendingCourierVerificationByToken(token);
            if (pending == null || pending.ExpiryDate < DateTime.UtcNow)
                return null;

            CourierServiceDto courierDto;
            try
            {
                courierDto = JsonSerializer.Deserialize<CourierServiceDto>(pending.JsonPayload);
                if (courierDto == null) return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to deserialize pending courier payload.");
                return null;
            }

            var hashed = BCrypt.Net.BCrypt.HashPassword(courierDto.Password);

            var courier = new CourierService
            {
                //  Basic Info
                CourierServiceName = courierDto.CourierServiceName,
                CourierWebsiteName = courierDto.CourierWebsiteName,
                CourierEmail = courierDto.CourierEmail,
                CourierPhone = courierDto.CourierPhone,

                //  Address
                Address = courierDto.Address,
                Town = courierDto.Town,
                City = courierDto.City,
                State = courierDto.State,
                Country = courierDto.Country,
                PostalCode = courierDto.PostalCode,

                // Coverage
                IsCity = courierDto.IsCity,
                IsState = courierDto.IsState,

                //  Security
                Password = hashed,
                IsEmailVerified = true,
                RegisteredDate = DateTime.UtcNow
            };

            var created = await _repo.RegisterCourier(courier);

            //add bank account details
            var bank = new CourierAccountDetail
            {
                CourierId = created.CourierId,
                AccountHolderName = courierDto.AccountHolderName,
                BankName = courierDto.BankName,
                AccountNumber = courierDto.AccountNumber,
                IFSCCode = courierDto.IFSCCode,               
                CreatedDate = DateTime.UtcNow
            };

            // --- Cashfree beneficiary creation (non-blocking) ---
try
{
    var beneficiaryRequest = new CreateCashfreeBeneficiaryRequestCourier
    {
        CourierId = created.CourierId,
        BeneficiaryName = bank.AccountHolderName,
        BankAccountNumber = bank.AccountNumber,
        BankIfsc = bank.IFSCCode
    };

    await CreateBeneficiaryAsync(beneficiaryRequest);
}
catch (Exception cfEx)
{
    _logger.LogError(cfEx,
        "Cashfree beneficiary creation failed for CourierId {CourierId}. Will retry later.",
        created.CourierId);
}
// --- end beneficiary block ---

await _repo.DeletePendingCourierVerification(token);

return created;
        }

        public async Task<PendingCourierVerification?> FindPendingVerificationByEmail(string email)
        {
            var verification = await _repo.FindPendingVerificationByEmail(email);
            return verification;
        }

        public Task SavePendingVerification(PendingCourierVerification pending)
        {
            return _repo.SavePendingVerification(pending);
        }

        public Task RemoveVerification(PendingCourierVerification verification)
        {
            return _repo.RemoveVerification(verification);
        }


        public async Task<List<CourierBranchCsvRowDto>> ParseAndValidateCsvAsync(IFormFile file)
        {
            return await _repo.ParseAndValidateCsv(file);
        }

        public async Task<string> SaveCourierBranchesAsync(List<CourierBranchCsvRowDto> rows)
        {
            if (rows == null || rows.Count == 0)
                throw new Exception("No rows received.");

            var invalid = rows.Any(r => !r.IsValid);
            if (invalid)
                throw new Exception("Some rows are invalid. Please fix them before saving.");

            var result =  await _repo.SaveCourierBranchesAsync(rows);

            // Get unique emails from rows
            var emails = rows
                .Select(r => r.BranchEmailId)
                .Where(e => !string.IsNullOrEmpty(e))
                .Distinct()
                .ToList();

            // Send login email to each branch
            foreach (var email in emails)
            {
                await _emailService.SendBranchLoginEmailAsync(email, "Branch@123");
            }

            return result;
        }

        // ============================================================
        //  GetBestCourierOptionsByStoresAsync method for shopper and guest
        //
        // ============================================================

        public async Task<List<StoreCourierResultDto>> GetBestCourierOptionsByStoresAsync(
            StoreCourierRequestDto request)
        {
            string city;
            string town;
            string state;
            string country;
            string pincode;

            Dictionary<int, decimal> storeWeights;

            // SHOPPER FLOW (existing) for main address or altrenate address
            if (request.ShopperId.HasValue && request.ShopperId.Value > 0)
            {
                var shopper = await _repo.GetShopperByIdAsync(request.ShopperId.Value)
                    ?? throw new Exception("Shopper not found");

                if (request.UseAlternateAddress)
                {
                    var altAddress = await _repo.GetAlternateAddressByShopperIdAsync(request.ShopperId.Value);

                    if (altAddress == null)
                        throw new Exception("Alternate address not found.");

                    city = altAddress.AltCity;
                    town = altAddress.AltTown;
                    state = altAddress.AltState;
                    country = altAddress.AltCountry;
                    pincode = altAddress.AltPostalCode;
                }
                else
                {
                    city = shopper.City;
                    town = shopper.Town;
                    state = shopper.State;
                    country = shopper.Country;
                    pincode = shopper.PostalCode;
                }

                storeWeights = await _repo.GetStoreWeightsAsync(
                    request.ShopperId.Value,
                    request.StoreIds);
            }
            // GUEST FLOW
            else if (request.GuestCustomerId.HasValue && request.GuestCustomerId.Value > 0)
            {
                var guest = await _repo.GetGuestDetailsByIdAsync(request.GuestCustomerId.Value)
                    ?? throw new Exception("Guest not found");

                city = guest.City;
                town = guest.Town;
                state = guest.State;
                country = guest.Country;
                pincode = guest.PostalCode;
                storeWeights = request.StoreWeights?
                    .ToDictionary(
                        x => x.StoreId,
                        x => x.TotalWeightKg)
                    ?? new Dictionary<int, decimal>();
            }
            else
            {
                throw new Exception("ShopperId or GuestCustomerId is required.");
            }

            var stores = await _repo.GetStoresByIdsAsync(request.StoreIds);

            var results = new List<StoreCourierResultDto>();

            foreach (var storeId in request.StoreIds)
            {
                if (!stores.TryGetValue(storeId, out var store))
                    continue;

                var totalWeight = storeWeights.TryGetValue(storeId, out var weight)
                    ? weight
                    : 0m;
                var totalweightkg = totalWeight + 0.05m;

                // Standard + Express
                var allCourierOptions = await _repo.GetBestCourierOptions(
                    store.BusinessCity,
                    store.BusinessState,
                    store.BusinessCountry,
                    state,
                    totalweightkg
                );

                var cheapestSurface = allCourierOptions
                    .Where(c => c.ShippingMode.Equals("Surface",
                        StringComparison.OrdinalIgnoreCase))
                    .OrderBy(c => c.Cost)
                    .FirstOrDefault();

                var fastestAir = allCourierOptions
                    .Where(c => c.ShippingMode.Equals("Air",
                        StringComparison.OrdinalIgnoreCase))
                    .OrderBy(c => c.MaxDeliveryDays)
                    .FirstOrDefault();

                var selectedCouriers = new List<BestcourierinfoDto>();

                if (cheapestSurface != null)
                {
                    cheapestSurface.ShippingMode = "Standard Delivery";
                    selectedCouriers.Add(cheapestSurface);
                }

                if (fastestAir != null)
                {
                    fastestAir.ShippingMode = "Express Delivery";
                    selectedCouriers.Add(fastestAir);
                }

                // P2P Matching
                //var matchingTransporter = await _repo.FindMatchingTransporterAsync(
                //    store.Town,
                //    store.BusinessCity,
                //    store.BusinessState,
                //    store.BusinessCountry,                    
                //    town,
                //    city,
                //    state,
                //    country,
                //    totalWeight
                //);


                var matchingTransporter = await FindMatchingTransporterByPincodeAsync(store.PostalCode, pincode, totalweightkg);

                if (matchingTransporter != null)
                {
                    if (!matchingTransporter.IsLocalDelivery && matchingTransporter.HopCount <= 1)
                    {
                        decimal basePrice = cheapestSurface?.Cost
                            ?? fastestAir?.Cost
                            ?? 333m;

                        decimal p2pCost = Math.Round(basePrice * 0.50m, 2);
                        p2pCost = Math.Max(p2pCost, 50m);

                        matchingTransporter.Cost = p2pCost + LocalDeliveryCharge;
                    }
                    // local delivery: keep the Rs 25 from the matching
                    // multi-transporter (HopCount > 1): keep the matching's price (per-transporter cost x count + 25)

                    matchingTransporter.ShippingMode = "P2P";
                    selectedCouriers.Add(matchingTransporter);
                }

                results.Add(new StoreCourierResultDto
                {
                    StoreId = storeId,
                    TotalWeightKg = totalWeight,
                    CourierOptions = selectedCouriers
                });
            }

            return results;
        }

        public async Task<LocationCourierPricingResponseDto> GetCourierPricingAsync(
          LocationCourierPricingRequestDto request)
        {
            var response = new LocationCourierPricingResponseDto();

            // 1. Resolve the store's address from BusRegId
            var storesDict = await _repo.GetStoresByIdsAsync(
                new List<int> { request.BusRegId });

            if (!storesDict.TryGetValue(request.BusRegId, out var store))
            {
                return response;
            }

            // NOTE: adjust these property names to match your actual
            // BusinessRegister model (e.g. BusTown, BusCity, BusState, BusCountry)
            string storeTown = store.Town;
            string storeCity = store.BusinessCity;
            string storeState = store.BusinessState;
            string storeCountry = store.BusinessCountry;

            // 2. Run both lookups concurrently — independent of each other
            var courierTask = _repo.GetCourierPricingByLocation(
                storeTown,
                storeCity,
                storeState,
                storeCountry,
                request.ShopperState);

            var transporterTask = _repo.FindMatchingTransporterByLocationAsync(
                storeTown,
                storeCity,
                storeState,
                storeCountry,
                request.ShopperTown,
                request.ShopperCity,
                request.ShopperState,
                request.ShopperCountry);

            try
            {
                await Task.WhenAll(courierTask, transporterTask);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Exception in GetCourierPricingAsync: {ex.Message}");
            }

            response.CourierOptions = courierTask.IsCompletedSuccessfully
                ? courierTask.Result
                : new List<BestcourierinfoDto>();

            response.TransporterOption = transporterTask.IsCompletedSuccessfully
                ? transporterTask.Result
                : null;

            return response;
        }

        public async Task<CashfreeBeneficiaryResponse> CreateBeneficiaryAsync(CreateCashfreeBeneficiaryRequestCourier request)
        {
            var clientId = _configuration["CashfreePayout:ClientId"];
            var clientSecret = _configuration["CashfreePayout:ClientSecret"];
            var baseUrl = _configuration["CashfreePayout:BaseUrl"];
            // Falls back to clientId if CashfreePayout:SignatureClientId isn't set -
            
         //   var signatureClientId = _configuration["CashfreePayout:SignatureClientId"] ?? clientId;

            if (string.IsNullOrWhiteSpace(request.BeneficiaryId))
                request.BeneficiaryId = $"COUR_{request.CourierId}";

            var payload = new
            {
                beneficiary_id = request.BeneficiaryId,
                beneficiary_name = request.BeneficiaryName,
                beneficiary_instrument_details = new
                {
                    bank_account_number = request.BankAccountNumber,
                    bank_ifsc = request.BankIfsc
                },
                beneficiary_contact_details = new
                {
                    beneficiary_email = request.BeneficiaryEmail,
                    beneficiary_phone = request.BeneficiaryPhone,
                    beneficiary_country_code = request.BeneficiaryCountryCode
                }
            };

            var json = JsonSerializer.Serialize(payload);

            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/beneficiary");
            httpRequest.Headers.Add("x-client-id", clientId);
            httpRequest.Headers.Add("x-client-secret", clientSecret);
            httpRequest.Headers.Add("x-api-version", "2024-01-01");
            httpRequest.Headers.Add("x-request-id", Guid.NewGuid().ToString());
            httpRequest.Headers.Add(
    "x-cf-signature",
    CashfreeSignatureHelper.GenerateSignature(clientId, _configuration["CashfreePayoutPublicKey"]));
            httpRequest.Content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = await _httpClient.SendAsync(httpRequest);
            var responseContent = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                throw new Exception($"Creating beneficiary failed. Status: {response.StatusCode}, Response: {responseContent}");

            var cfResponse = JsonSerializer.Deserialize<CashfreeBeneficiaryResponse>(responseContent,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            var accountDetail = await _repo.GetCourierAccountDetailByCourierId(request.CourierId);
            if (accountDetail != null)
            {
                accountDetail.CashfreeBeneficiaryId = cfResponse.BeneficiaryId;
                accountDetail.CashfreeBeneficiaryStatus = cfResponse.BeneficiaryStatus;
                accountDetail.CashfreeBeneficiaryCreatedDate = DateTime.UtcNow;
                await _repo.UpdateCourierAccountDetails(accountDetail);
            }
            else
            {
                _logger.LogWarning("Beneficiary created on Cashfree but no CourierAccountDetail found for CourierId {CourierId}", request.CourierId);
            }

            return cfResponse;
        }

       

            // Try one transporter, then two
           public async Task<BestcourierinfoDto?> FindMatchingTransporterByPincodeAsync(
            string storePincode,
            string shopperPincode,
            decimal packageWeight)
        {
            DateTime now = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
                DateTime.UtcNow, "India Standard Time");

            // SAME PINCODE: check local plans first. No hub is involved.
            if (string.Equals(storePincode?.Trim(), shopperPincode?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                var localMatches = await _localRepo.FindMatchesAsync(
                    storePincode!.Trim(), packageWeight, now.Date, now.TimeOfDay,
                    LocalMaxPackagesPerSlot, LocalActiveStatuses, take: 1);

                var m = localMatches.FirstOrDefault();
                if (m != null)
                    return BuildLocalResult(m, now);

                // no local plan: fall through to the intercity search below
            }

            // STEP 1: one transporter (existing logic)
            var oneLeg = await _repo.GetDirectPlanAsync(
                storePincode, shopperPincode, packageWeight, now);

            if (oneLeg != null)
                return BuildResult(new List<PlanLeg> { oneLeg }, now);

            // List A: plans leaving from the store pincode (they end at some hub)
            var fromStore = await _repo.GetPlansStartingAtAsync(storePincode, packageWeight, now);
            if (fromStore.Count == 0) return null;

            // List B: plans ending at the shopper pincode (they start at some hub)
            var toShopper = await _repo.GetPlansEndingAtAsync(shopperPincode, packageWeight, now);
            if (toShopper.Count == 0) return null;

            // STEP 2: two transporters
            var twoLegs = FindTwoTransporters(fromStore, toShopper, storePincode, shopperPincode);
            if (twoLegs != null)
                return BuildResult(twoLegs, now);

            // STEP 3: three transporters
            var threeLegs = await FindThreeTransportersAsync(
                fromStore, toShopper, storePincode, shopperPincode, packageWeight, now);
            if (threeLegs != null)
                return BuildResult(threeLegs, now);

            return null; // no P2P option
        }

        // Two plans that meet at a hub pincode
        private static List<PlanLeg>? FindTwoTransporters(
            List<PlanLeg> fromStore, List<PlanLeg> toShopper,
            string storePincode, string shopperPincode)
        {
            var pairs = from first in fromStore
                        join second in toShopper
                            on first.DestinationPin equals second.StartLocationPin   // meet at same hub
                        where first.DestinationPin != storePincode
                           && first.DestinationPin != shopperPincode
                           && second.StartDate >= first.ArrivalDate                  // no buffer, no limit
                           && first.TransporterRegId != second.TransporterRegId
                        orderby second.ArrivalDate, first.StartDate                  // earliest delivery first
                        select new List<PlanLeg> { first, second };

            return pairs.FirstOrDefault();
        }

        // Three plans: first -> middle -> last, meeting at two hub pincodes to QA
        private async Task<List<PlanLeg>?> FindThreeTransportersAsync(
            List<PlanLeg> fromStore, List<PlanLeg> toShopper,
            string storePincode, string shopperPincode,
            decimal packageWeight, DateTime now)
        {
            // Hubs reached from the store, and hubs from where plans go to the shopper
            var firstEndPins = fromStore.Select(p => p.DestinationPin).Distinct().ToList();
            var lastStartPins = toShopper.Select(p => p.StartLocationPin).Distinct().ToList();

            // Middle plans: start where a first plan ends, end where a last plan starts
            var middle = await _repo.GetPlansBetweenAsync(firstEndPins, lastStartPins, packageWeight, now);
            if (middle.Count == 0) return null;

            var chains = from first in fromStore
                         join mid in middle
                             on first.DestinationPin equals mid.StartLocationPin
                         join last in toShopper
                             on mid.DestinationPin equals last.StartLocationPin
                         where mid.StartDate >= first.ArrivalDate                    // second after first arrives
                            && last.StartDate >= mid.ArrivalDate                     // third after second arrives
                            // three different transporters
                            && first.TransporterRegId != mid.TransporterRegId
                            && mid.TransporterRegId != last.TransporterRegId
                            && first.TransporterRegId != last.TransporterRegId
                            // no pincode repeated: store, hub 1, hub 2, shopper
                            && new[] { storePincode, first.DestinationPin, mid.DestinationPin, shopperPincode }
                                   .Distinct().Count() == 4
                         orderby last.ArrivalDate, first.StartDate                   // earliest delivery first
                         select new List<PlanLeg> { first, mid, last };

            return chains.FirstOrDefault();
        }

        // Build the response: hops list, total time, cost
        private static BestcourierinfoDto BuildResult(List<PlanLeg> legs, DateTime now)
        {
            var first = legs.First();
            var last = legs.Last();

            // Total time the shopper waits: from booking to final arrival
            TimeSpan total = last.ArrivalDate - now;
            if (total < TimeSpan.Zero) total = TimeSpan.Zero;

            int totalDays = (int)total.TotalDays;
            string totalText = totalDays > 0
                ? $"{totalDays} day(s) {total.Hours} hr"
                : $"{total.Hours} hr";

            int estimatedDays = Math.Max(1, (last.ArrivalDate.Date - now.Date).Days);
            int CostPerLeg = 50; // Assuming a fixed cost per leg for demonstration purposes
            return new BestcourierinfoDto
            {
                BranchId = 0,
                ShippingMode = "P2P",
                Cost = (CostPerLeg * legs.Count) + LocalDeliveryCharge,   // 50 per transporter + Rs 25 local delivery               // 50, 100 or 150
                HopCount = legs.Count,
                MaxDeliveryDays = estimatedDays,
                DeliveryDaysRange = estimatedDays <= 1 ? "Same day / Next day" : $"{estimatedDays} days",
                EstimatedDeliveryDate = last.ArrivalDate.ToString(
                    "MMM dd, yyyy", System.Globalization.CultureInfo.InvariantCulture),
                TotalDurationHours = Math.Round(total.TotalHours, 1),
                TotalDurationText = totalText,

                // first transporter, so existing callers keep working
                TransporterRegId = first.TransporterRegId,
                TransporterPlanId = first.PlanId,
                TransporterName = first.TransporterName,
                VehicleType = first.VehicleType,

                Hops = legs.Select((l, i) => new TransportHopDto
                {
                    LegNumber = i + 1,
                    IsFinalLeg = i == legs.Count - 1,
                    TransporterRegId = l.TransporterRegId,
                    TransporterPlanId = l.PlanId,
                    TransporterName = l.TransporterName,
                    VehicleType = l.VehicleType,
                    FromPin = l.StartLocationPin,
                    ToPin = l.DestinationPin,
                    StartDate = l.StartDate,
                    ArrivalDate = l.ArrivalDate
                }).ToList()
            };
        }

        private static BestcourierinfoDto BuildLocalResult(LocalPlanMatchRow m, DateTime now)
        {
            var start = m.SlotDate.Date.Add(m.StartTime);
            var end = m.SlotDate.Date.Add(m.EndTime);

            TimeSpan total = end - now;
            if (total < TimeSpan.Zero) total = TimeSpan.Zero;

            int totalDays = (int)total.TotalDays;
            string totalText = totalDays > 0 ? $"{totalDays} day(s) {total.Hours} hr" : $"{total.Hours} hr";
            int estimatedDays = Math.Max(1, (end.Date - now.Date).Days);

            return new BestcourierinfoDto
            {
                BranchId = 0,
                ShippingMode = "P2P",
                IsLocalDelivery = true,
                Cost = LocalDeliveryCharge,                       // Rs 25
                HopCount = 1,
                MaxDeliveryDays = estimatedDays,
                DeliveryDaysRange = estimatedDays <= 1 ? "Same day / Next day" : $"{estimatedDays} days",
                EstimatedDeliveryDate = end.ToString("MMM dd, yyyy", System.Globalization.CultureInfo.InvariantCulture),
                TotalDurationHours = Math.Round(total.TotalHours, 1),
                TotalDurationText = totalText,

                TransporterRegId = m.TransporterRegId,
                TransporterPlanId = 0,                            // a local plan, not a travel plan
                TransporterName = m.TransporterName,
                VehicleType = "",

                Hops = new List<TransportHopDto>
        {
            new TransportHopDto
            {
                LegNumber = 1,
                IsFinalLeg = true,
                TransporterRegId = m.TransporterRegId,
                TransporterPlanId = 0,
                TransporterName = m.TransporterName,
                VehicleType = "",
                FromPin = "", ToPin = "",                 // same pincode
                StartDate = start,
                ArrivalDate = end
            }
        }
            };
        }

    }
}

