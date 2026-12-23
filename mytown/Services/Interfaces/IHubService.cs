using Microsoft.AspNetCore.Mvc;
using mytown.DTOs;
using mytown.Models;
using mytown.Models.DTO_s;
using MyTown.Models;
using Stripe;

namespace mytown.Services.Interfaces
{
    public interface IHubService
    {
        Task<List<HubAddressDto>> GetAllHubLocationsAsync();
        Task<List<HubStoreOrderListDto>> GetTransporterStoreOrdersAsync(int? hubId, int? month, int? year);
        Task<List<HubSenderOrderListDto>> GetTransporterSenderOrdersAsync(int? hubId, int? month, int? year);

        Task<HubStoreVerificationDto?> GetVerificationAsync(int storeOrderId);
        Task<(bool Success, string? Error, HubStoreVerificationDto? Data)> SaveVerificationAsync(
            int storeOrderId, SaveHubVerificationDto dto);

        Task<SenderVerificationDto?> GetSenderVerificationAsync(int senderOrderId);
        Task<(bool Success, string? Error, SenderVerificationDto? Data)> SaveSenderVerificationAsync(
            int senderOrderId, SaveHubVerificationDto dto);

        Task<HubStoreOrderDetailsDto?> GetStoreOrderDetailsAsync(int storeOrderId);

        Task<HubSenderOrderDetailsDto?> GetSenderOrderDetailsAsync(int senderOrderId);

        //summary counts
        Task<HubMonthlyCountsDto> GetStoreOrderCountsAsync(int month, int year, int? hubId);
        Task<HubMonthlyCountsDto> GetSenderOrderCountsAsync(int month, int year, int? hubId);
        // Task<(bool Success, string? Error)> SendTransporterHubEmailAsync(string transporteremail, string trasnporteremail, string packagedimensions, [FromBody] HubLoginDto dto);

        Task<TransporterContactDto?> GetPickupTransporterAsync(int storeOrderId, string? hubPin);

      //  Task<ServiceResult<LocalPlanRequestResponseDto>?> AutoMatchAfterVerificationAsync(int storeOrderId, int hubId, int stage);
    }
}
