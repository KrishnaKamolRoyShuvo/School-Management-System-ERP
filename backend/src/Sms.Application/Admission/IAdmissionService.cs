using Sms.Contracts.Admission;

namespace Sms.Application.Admission;

public interface IAdmissionService
{
    Task<AdmissionCycleDto> CreateCycleAsync(CreateAdmissionCycleRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<AdmissionCycleDto>> ListOpenCyclesAsync(Guid? branchId, CancellationToken ct = default);
    Task<AdmissionApplicationDto> SubmitApplicationAsync(SubmitAdmissionApplicationRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<AdmissionApplicationDto>> ListCycleApplicationsAsync(Guid cycleId, CancellationToken ct = default);
    Task<MeritListPublishResultDto> PublishMeritListAsync(Guid cycleId, PublishMeritListRequest request, CancellationToken ct = default);
    Task<SeatHoldDto> ReserveSeatHoldAsync(Guid applicationId, ReserveSeatHoldRequest request, CancellationToken ct = default);
    Task<ExpireAndPromoteResultDto> ExpireStaleHoldsAndPromoteWaitlistAsync(Guid cycleId, CancellationToken ct = default);
    Task<AdmissionConfirmationDto> ConfirmAdmissionAsync(Guid applicationId, ConfirmAdmissionRequest request, CancellationToken ct = default);
}
