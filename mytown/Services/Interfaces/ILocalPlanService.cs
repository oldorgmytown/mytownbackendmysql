using mytown.DTOs;
using mytown.Models.DTO_s;

namespace mytown.Services.Interfaces
{
    public interface ILocalPlanService
    {
        Task<ServiceResult<LocalPlanFormDataDto>> GetFormDataAsync(int transporterRegId);
        Task<ServiceResult<LocalPlanResponseDto>> CreateAsync(LocalPlanCreateDto dto);
        Task<LocalPlanResponseDto?> GetByIdAsync(int localPlanId);
        Task<List<LocalPlanResponseDto>> GetByTransporterAsync(int transporterRegId);
        Task<ServiceResult<LocalPlanResponseDto>> UpdateAsync(int localPlanId, LocalPlanUpdateDto dto);

        Task<ServiceResult<LocalPlanRequestResponseDto>> CreateMatchRequestAsync(LocalPlanRequestCreateDto dto);
        Task<ServiceResult<LocalPlanRequestResponseDto>> CheckLocalDeliveryAsync(int storeOrderId, int hubId);
        Task<ServiceResult<LocalPlanRequestResponseDto>?> AutoMatchAfterVerificationAsync(int storeOrderId, int hubId, int stage);

        Task<List<LocalDeliveryItemDto>> GetLocalDeliveriesAsync(int transporterRegId);
        Task<ServiceResult<LocalDeliveryUpdateResultDto>> UpdateLocalDeliveryStatusAsync(LocalDeliveryStatusDto dto);

        Task<ServiceResult<LocalPlanDeactivateResultDto>> DeactivateAsync(int localPlanId, LocalPlanDeactivateDto dto);


    }
}
