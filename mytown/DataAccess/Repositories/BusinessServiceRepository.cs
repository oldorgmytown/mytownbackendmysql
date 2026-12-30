using Microsoft.EntityFrameworkCore;
using mytown.DataAccess.Interfaces;
using mytown.DTOs;
using mytown.Models;
using mytown.Models.DTO_s;
using mytown.Models.DTOs;
using mytown.Models.mytown.DataAccess;
using MyTown.Models;

namespace mytown.DataAccess.Repositories
{
    public class BusinessServiceRepository : IBusinessServiceRepository
    {
        private readonly AppDbContext _context;
        public BusinessServiceRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<mytown.Models.BusinessService>> GetAllServicesAsync()
        {
            return await _context.BusinessServices.ToListAsync();
        }

        public async Task<List<ServiceSubCategory>> GetByBusServIdAsync(int busServId)
        {
            return await _context.ServiceSubCategory
                .Where(x => x.BusServId == busServId)
                .ToListAsync();
        }

        public async Task<bool> AddOrUpdateServiceProfileAsync(CreateServiceProfileDto dto)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                // Check existing profile
                var existingProfile = await _context.ServiceProfiles
                    .FirstOrDefaultAsync(x => x.BusRegId == dto.BusRegId);

                if (existingProfile != null)
                {
                    // UPDATE PROFILE
                    existingProfile.BusServId = dto.BusServId;
                    existingProfile.BusinessName = dto.BusinessName;
                    existingProfile.BusinessLocation = dto.BusinessLocation;
                    existingProfile.ServiceDescription = dto.ServiceDescription;
                    existingProfile.YearsOfExperience = dto.YearsOfExperience;
                    existingProfile.GovtIdDocument = dto.GovtIdDocument;
                    existingProfile.ProfessionalLicense = dto.ProfessionalLicense;
                    existingProfile.ServiceAvailableLocations = dto.ServiceAvailableLocations;
                    existingProfile.WorkingDays = dto.WorkingDays;
                    existingProfile.WorkingStartTime = dto.WorkingStartTime;
                    existingProfile.WorkingEndTime = dto.WorkingEndTime;
                    existingProfile.ServiceLogo = dto.ServiceLogo;
                    existingProfile.ServiceBanner = dto.ServiceBanner;

                    _context.ServiceProfiles.Update(existingProfile);
                }
                else
                {
                    // INSERT PROFILE
                    var profile = new ServiceProfile
                    {
                        BusRegId = dto.BusRegId,
                        BusServId = dto.BusServId,
                        BusinessName = dto.BusinessName,
                        BusinessLocation = dto.BusinessLocation,
                        ServiceDescription = dto.ServiceDescription,
                        YearsOfExperience = dto.YearsOfExperience,
                        GovtIdDocument = dto.GovtIdDocument,
                        ProfessionalLicense = dto.ProfessionalLicense,
                        ServiceAvailableLocations = dto.ServiceAvailableLocations,
                        WorkingDays = dto.WorkingDays,
                        WorkingStartTime = dto.WorkingStartTime,
                        WorkingEndTime = dto.WorkingEndTime,
                        ServiceLogo = dto.ServiceLogo,
                        ServiceBanner = dto.ServiceBanner,
                        CreatedDate = DateTime.Now,
                        Status = "Submitted"
                    };

                    _context.ServiceProfiles.Add(profile);
                }

                await _context.SaveChangesAsync();

                // SERVICES
                // SERVICES
                // SERVICES
                var existingServices = await _context.Service
                    .Where(x => x.BusRegId == dto.BusRegId)
                    .ToListAsync();

                 var incoming = dto.Services ?? new List<CreateServiceDto>();

                // 1. Update existing or add new
                foreach (var item in incoming)
                {
                    var existing = existingServices
                        .FirstOrDefault(x => x.ServSubcatId == item.ServSubcatId);

                    if (existing != null)
                    {
                        existing.BusServId = dto.BusServId;
                        existing.ServiceName = item.ServiceName;
                        existing.ServiceTypeDescription = item.ServiceTypeDescription;
                        existing.InspectionFee = item.InspectionFee;
                        existing.StartingPrice = item.StartingPrice;
                        existing.PriceText = item.PriceText;
                        existing.EstimatedDuration = item.EstimatedDuration;
                        existing.ServiceTypeImage = item.ServiceTypeImage;
                    }
                    else
                    {
                        _context.Service.Add(new Service
                        {
                            BusRegId = dto.BusRegId,
                            BusServId = dto.BusServId,
                            ServSubcatId = item.ServSubcatId,
                            ServiceName = item.ServiceName,
                            ServiceTypeDescription = item.ServiceTypeDescription,
                            InspectionFee = item.InspectionFee,
                            StartingPrice = item.StartingPrice,
                            PriceText = item.PriceText,
                            EstimatedDuration = item.EstimatedDuration,
                            ServiceTypeImage = item.ServiceTypeImage
                        });
                    }
                }

                // 2. Delete removed services only if they have no enquiries
                var incomingSubcatIds = incoming.Select(x => x.ServSubcatId).ToList();

                var removedServices = existingServices
                    .Where(x => !incomingSubcatIds.Contains(x.ServSubcatId))
                    .ToList();

                foreach (var removed in removedServices)
                {
                    bool hasEnquiries = await _context.ServiceEnquiries
                        .AnyAsync(e => e.ServiceId == removed.ServiceId);

                    if (!hasEnquiries)
                        _context.Service.Remove(removed);
                }

                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                return true;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // get business service details with busregid

        public async Task<BusinessRegister?> GetByBusRegIdAsync(int busRegId)
        {
            return await _context.BusinessRegisters
                .FirstOrDefaultAsync(x => x.BusRegId == busRegId);
        }

        public async Task<ServiceProfileDetailsDto?> GetServiceProfileDetailsAsync(int busRegId)
        {
            var business = await _context.BusinessRegisters
                .FirstOrDefaultAsync(x => x.BusRegId == busRegId);

            if (business == null)
                return null;
            var services = await _context.Service
              .Where(x => x.BusRegId == busRegId)
              .ToListAsync();

            var profile = await _context.ServiceProfiles
                .FirstOrDefaultAsync(x => x.BusRegId == busRegId);



            var result = new ServiceProfileDetailsDto
            {
                BusRegId = business.BusRegId,
                BusinessName = business?.BusinessName ?? string.Empty,
                BusinessLocation = string.Join(", ",
                new[]
                {
                    business.Town,
                    business.BusinessCity,
                    business.BusinessState,
                    business.BusinessCountry
                }.Where(x => !string.IsNullOrWhiteSpace(x))),

                BusinessMobileNo = business.BusMobileNo,
                BusinessEmail = business.BusEmail,
                ServiceDescription = profile?.ServiceDescription ?? string.Empty,
                BusServId = profile?.BusServId ?? 0,
                YearsOfExperience = profile?.YearsOfExperience ?? 0,
                GovtIdDocument = profile?.GovtIdDocument ?? string.Empty,
                ProfessionalLicense = profile?.ProfessionalLicense ?? string.Empty,
                ServiceAvailableLocations = profile?.ServiceAvailableLocations ?? string.Empty,
                WorkingDays = profile?.WorkingDays ?? string.Empty,
                WorkingStartTime = profile?.WorkingStartTime,
                WorkingEndTime = profile?.WorkingEndTime,
                ServiceLogo = profile?.ServiceLogo ?? string.Empty,
                ServiceBanner = profile?.ServiceBanner ?? string.Empty,

                Services = services.Select(x => new ServiceItemDto
                {
                    ServiceId = x.ServiceId,
                    ServSubcatId = x.ServSubcatId,
                    ServiceName = x.ServiceName,
                    ServiceTypeDescription = x.ServiceTypeDescription,
                    InspectionFee = x.InspectionFee,
                    StartingPrice = x.StartingPrice,
                    PriceText = x.PriceText,
                    EstimatedDuration = x.EstimatedDuration,
                    ServiceTypeImage = x?.ServiceTypeImage ?? string.Empty
                }).ToList()
            };

            return result;
        }

        public async Task<List<BusinessServiceTypesDto>> GetBusinessServiceTypesAsync(int busRegId)
        {
            var result = await (
                from s in _context.Service
                join bs in _context.BusinessServices
                    on s.BusServId equals bs.BusServId
                join sc in _context.ServiceSubCategory
                    on s.ServSubcatId equals sc.ServSubcatId
                where s.BusRegId == busRegId
                group new { bs, sc } by new
                {
                    bs.BusServId,
                    bs.BusinessServiceName
                }
                into g
                select new BusinessServiceTypesDto
                {
                    BusServId = g.Key.BusServId,
                    BusinessServiceName = g.Key.BusinessServiceName,
                    ServiceTypeNames = g.Select(x => x.sc.ServiceTypeName)
                                        .Distinct()
                                        .ToList()
                }
            ).ToListAsync();

            return result;
        }

        //get all services
        //public async Task<List<Service>> GetServicesByBusRegIdAsync(int busRegId)
        //{
        //    return await _context.Service
        //        .Where(x => x.BusRegId == busRegId)
        //        .OrderBy(x => x.ServiceName)
        //        .ToListAsync();
        //}

        public async Task<List<Service>> GetServicesByBusRegIdAsync(int busRegId)
        {
            var services = await _context.Service.AsNoTracking()
                .Where(x => x.BusRegId == busRegId)
                .OrderBy(x => x.ServiceName)
                .ToListAsync();

            // main category names for these services 
            var busServIds = services.Select(s => s.BusServId).Distinct().ToList();

            var names = await _context.BusinessServices.AsNoTracking()
                .Where(b => busServIds.Contains(b.BusServId))
                .ToDictionaryAsync(b => b.BusServId, b => b.BusinessServiceName);

            foreach (var s in services)
                s.BusinessServiceName = names.GetValueOrDefault(s.BusServId);

            return services;
        }

        //edit service types
        public async Task<bool> UpdateServiceAsync(UpdateServiceDto dto)
        {
            var service = await _context.Service
                .FirstOrDefaultAsync(x => x.ServiceId == dto.ServiceId);

            if (service == null)
                return false;


            service.ServiceTypeDescription = dto.ServiceTypeDescription;
            service.InspectionFee = dto.InspectionFee;
            service.StartingPrice = dto.StartingPrice;
            service.PriceText = dto.PriceText;
            service.EstimatedDuration = dto.EstimatedDuration;
            service.ServiceTypeImage = dto.ServiceTypeImage;

            await _context.SaveChangesAsync();

            return true;
        }




        // ---------- Service enquiry ----------


        public async Task<Service?> GetEnquiryServiceAsync(int serviceId, int busRegId)
        {
            return await _context.Service
                .AsNoTracking()
                .FirstOrDefaultAsync(s =>
                    s.ServiceId == serviceId &&
                    s.BusRegId == busRegId);
        }

        public async Task<ServiceProfile?> GetEnquiryProfileAsync(int busRegId, int busServId)
        {
            return await _context.ServiceProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p =>
                    p.BusRegId == busRegId &&
                    p.BusServId == busServId);
        }

        public async Task<List<ServiceBlockedSlot>> GetBlockedSlotsAsync(
            int serviceProfileId, DateTime startDate, DateTime endDate)
        {
            return await _context.ServiceBlockedSlots
                .AsNoTracking()
                .Where(b =>
                    b.ServiceProfileId == serviceProfileId &&
                    b.BlockedDate >= startDate.Date &&
                    b.BlockedDate < endDate.Date.AddDays(1))
                .ToListAsync();
        }

        public async Task<List<BookedSlotDto>> GetBookedSlotsAsync(
            int serviceProfileId, DateTime startDate, DateTime endDate)
        {
            var statuses = new[] { "Pending", "Accepted", "Rescheduled" };

            return await _context.ServiceEnquiries
                .AsNoTracking()
                .Where(e =>
                    e.ServiceProfileId == serviceProfileId &&
                    statuses.Contains(e.Status) &&
                    (e.ConfirmedDate ?? e.PreferredDate) >= startDate.Date &&
                    (e.ConfirmedDate ?? e.PreferredDate) < endDate.Date.AddDays(1))
                .Select(e => new BookedSlotDto
                {
                    Date = e.ConfirmedDate ?? e.PreferredDate,
                    Time = e.ConfirmedTimeSlot ?? e.PreferredTimeSlot
                })
                .ToListAsync();
        }

        public async Task AddServiceEnquiryAsync(ServiceEnquiry enquiry)
        {
            await _context.ServiceEnquiries.AddAsync(enquiry);
            await _context.SaveChangesAsync();
        }
        public async Task SaveEnquiryAsync(ServiceEnquiry enquiry)
        {
            // the enquiry was loaded by GetEnquiryByIdAsync, so EF is already tracking it
            await _context.SaveChangesAsync();
        }

        public async Task<EnquiryNotificationInfo?> GetEnquiryNotificationInfoAsync(
    ServiceEnquiry enquiry)
        {
            var info = new EnquiryNotificationInfo();

            // 1) business email + name (same for shoppers and guests)
            var biz = await _context.BusinessRegisters.AsNoTracking()
                .FirstOrDefaultAsync(b => b.BusRegId == enquiry.BusRegId);

            if (biz != null)
            {
                info.BusinessEmail = biz.BusEmail;
                info.BusinessName = biz.BusinessName;
            }

            // 2) customer details
            if (enquiry.IsGuestEnquiry && enquiry.GuestRegId != null)
            {
                // guest
                var g = await _context.GuestRegisters.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.GuestRegId == enquiry.GuestRegId);

                if (g != null)
                {
                    info.ShopperName = g.Username;
                    info.ShopperPhone = g.PhoneNumber;
                    info.ShopperAddress =
                        $"{g.Address}, {g.Town}, {g.City}, {g.State} - {g.PostalCode}";
                }
            }
            else if (enquiry.ShopperRegId != null)
            {
                // registered shopper (default address from shopper_registers)
                var s = await _context.ShopperRegisters.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.ShopperRegId == enquiry.ShopperRegId);

                if (s != null)
                {
                    info.ShopperName = s.Username;
                    info.ShopperPhone = s.PhoneNumber;
                    info.ShopperAddress =
                        $"{s.Address}, {s.Town}, {s.City}, {s.State} - {s.PostalCode}";
                }

                // shopper picked a different address in the form -> use it
                if (enquiry.ShopperAddressId != null)
                {
                    var a = await _context.ShopperAlternateAddresses.AsNoTracking()
                        .FirstOrDefaultAsync(x =>
                            x.AltAddressId == enquiry.ShopperAddressId &&
                            x.ShopperRegId == enquiry.ShopperRegId &&
                            !x.IsDeleted);

                    if (a != null)
                    {
                        info.ShopperName = a.AltName;
                        info.ShopperPhone = a.AltPhoneNumber;
                        info.ShopperAddress =
                            $"{a.AltAddress}, {a.AltTown}, {a.AltCity}, {a.AltState} - {a.AltPostalCode}";
                    }
                }
            }

            return info;
        }

        public async Task<List<BusinessServiceEnquiryListDto>> GetBusinessServiceEnquiriesAsync(int busRegId)
        {
            return await _context.ServiceEnquiries
                .Where(x => x.BusRegId == busRegId)
                .Select(x => new BusinessServiceEnquiryListDto
                {
                    EnquiryId = x.EnquiryId,
                    ServiceId = x.ServiceId,
                    ServiceName = x.ServiceName,
                    NumberOfUnits = x.NumberOfUnits,
                    PreferredDate = x.PreferredDate,
                    PreferredTimeSlot = x.PreferredTimeSlot.ToString(@"hh\:mm"),
                    ServiceLocation = x.ServiceLocation,
                    CustomerName = "",
                    CustomerAddress = null,
                    Status = x.Status,
                    CreatedDate = x.CreatedDate
                })
                .ToListAsync();
        }

        public async Task<List<BusinessServiceEnquiryListDto>> GetShopperServiceEnquiriesAsync(int shopperRegId)
        {
            return await _context.ServiceEnquiries
                .Where(x => x.ShopperRegId == shopperRegId)
                .OrderByDescending(x => x.CreatedDate)
                .Select(x => new BusinessServiceEnquiryListDto
                {
                    EnquiryId = x.EnquiryId,
                    ShopperRegId = x.ShopperRegId,
                    BusRegId = x.BusRegId,
                    ServiceId = x.ServiceId,
                    ServiceName = x.ServiceName,
                    NumberOfUnits = x.NumberOfUnits,
                    PreferredDate = x.PreferredDate,
                    PreferredTimeSlot = x.PreferredTimeSlot.ToString(@"hh\:mm"),
                    ServiceLocation = x.ServiceLocation,
                    CustomerName = "",
                    CustomerAddress = null,
                    Status = x.Status,
                    ProviderResponse = x.ProviderResponse,   // <- new
                    CreatedDate = x.CreatedDate
                })
                .ToListAsync();
        }

        public async Task<List<BusinessServiceEnquiryListDto>> GetAllServiceEnquiriesAsync(
            int? busRegId, int? shopperRegId)
        {
            var query = _context.ServiceEnquiries.AsQueryable();

            if (busRegId.HasValue)
                query = query.Where(x => x.BusRegId == busRegId.Value);

            if (shopperRegId.HasValue)
                query = query.Where(x => x.ShopperRegId == shopperRegId.Value); 

            return await query
                .OrderByDescending(x => x.CreatedDate)
                .Select(x => new BusinessServiceEnquiryListDto
                {
                    EnquiryId = x.EnquiryId,
                    ShopperRegId = x.ShopperRegId,
                    BusRegId = x.BusRegId,
                    ServiceId = x.ServiceId,
                    ServiceName = x.ServiceName,
                    NumberOfUnits = x.NumberOfUnits,
                    PreferredDate = x.PreferredDate,
                    PreferredTimeSlot = x.PreferredTimeSlot.ToString(@"hh\:mm"),
                    ServiceLocation = x.ServiceLocation,
                    CustomerName = "",
                    CustomerAddress = null,
                    Status = x.Status,
                    ProviderResponse = x.ProviderResponse,
                    CreatedDate = x.CreatedDate
                })
                .ToListAsync();
        }

        public async Task<ServiceEnquiry?> GetEnquiryByIdAsync(int enquiryId)
        {
            return await _context.ServiceEnquiries
                .FirstOrDefaultAsync(e => e.EnquiryId == enquiryId);
        }

        // one SaveChanges = one transaction: enquiry update + blocked slot change together
        public async Task SaveEnquiryResponseAsync(ServiceEnquiry enquiry, ServiceBlockedSlot? blockedSlot)
        {
            // drop any block this enquiry created earlier, then add the new one (if any)
            var old = await _context.ServiceBlockedSlots
                .Where(b => b.EnquiryId == enquiry.EnquiryId)
                .ToListAsync();
            _context.ServiceBlockedSlots.RemoveRange(old);

            if (blockedSlot != null)
                _context.ServiceBlockedSlots.Add(blockedSlot);

            await _context.SaveChangesAsync();
        }

        //public async Task<ShopperContactDto?> GetShopperContactAsync(int shopperRegId)
        //{
        //    return await _context.ShopperRegisters
        //        .AsNoTracking()
        //        .Where(s => s.ShopperRegId == shopperRegId)
        //        .Select(s => new ShopperContactDto
        //        {
        //            Name = s.Username,
        //            Email = s.Email
        //        })
        //        .FirstOrDefaultAsync();
        //}

        public async Task<ShopperContactDto?> GetShopperContactAsync(ServiceEnquiry enquiry)
        {
            // guest
            if (enquiry.IsGuestEnquiry && enquiry.GuestRegId != null)
            {
                return await _context.GuestRegisters.AsNoTracking()
                    .Where(g => g.GuestRegId == enquiry.GuestRegId)
                    .Select(g => new ShopperContactDto
                    {
                        Name = g.Username,
                        Email = g.Email,
                        Phone = g.PhoneNumber,
                        Address = g.Address
                    })
                    .FirstOrDefaultAsync();
            }

            // registered shopper
            if (enquiry.ShopperRegId != null)
            {
                return await _context.ShopperRegisters.AsNoTracking()
                    .Where(s => s.ShopperRegId == enquiry.ShopperRegId)
                    .Select(s => new ShopperContactDto
                    {
                        Name = s.Username,
                        Email = s.Email,
                        Phone = s.PhoneNumber,
                        Address = s.Address
                    })
                    .FirstOrDefaultAsync();
            }

            return null;
        }


    }
}