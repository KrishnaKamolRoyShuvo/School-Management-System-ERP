using Sms.Contracts.Transport;

namespace Sms.Application.Transport;

public interface ITransportService
{
    Task<TransportOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default);
    Task<VehicleDto> CreateVehicleAsync(CreateVehicleRequest request, CancellationToken ct = default);
    Task<DriverDto> CreateDriverAsync(CreateDriverRequest request, CancellationToken ct = default);
    Task<RouteDto> CreateRouteWithStopsAsync(CreateRouteRequest request, CancellationToken ct = default);
    Task<StudentTransportAssignmentDto> AssignStudentAsync(AssignStudentTransportRequest request, CancellationToken ct = default);
    Task<TransportInvoiceBatchResultDto> GenerateMonthlyInvoicesAsync(GenerateTransportInvoicesRequest request, CancellationToken ct = default);
    Task<VehicleExpenseDto> RecordVehicleExpenseAsync(RecordVehicleExpenseRequest request, CancellationToken ct = default);
}
