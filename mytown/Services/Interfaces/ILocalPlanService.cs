using mytown.DTOs;

namespace mytown.Services.Interfaces
{
    public interface ILocalPlanService
    {
        Task<ServiceResult<LocalPlanFormDataDto>> GetFormDataAsync(int transporterRegId);
        Task<ServiceResult<LocalPlanResponseDto>> CreateAsync(LocalPlanCreateDto dto);
        Task<LocalPlanResponseDto?> GetByIdAsync(int localPlanId);
        Task<List<LocalPlanResponseDto>> GetByTransporterAsync(int transporterRegId);
        Task<ServiceResult<LocalPlanResponseDto>> UpdateAsync(int localPlanId, LocalPlanUpdateDto dto);


    }
}
