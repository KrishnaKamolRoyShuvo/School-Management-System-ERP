using Microsoft.AspNetCore.Mvc;
using Sms.Application.Transport;
using Sms.Contracts.Transport;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/transport")]
public sealed class TransportController(ITransportService transportService) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<TransportOverviewDto>> GetOverview(
        [FromQuery] Guid? branchId,
        CancellationToken ct)
        => Ok(await transportService.GetOverviewAsync(branchId, ct));

    [HttpPost("vehicles")]
    public async Task<ActionResult<VehicleDto>> CreateVehicle(
        [FromBody] CreateVehicleRequest request,
        CancellationToken ct)
        => Ok(await transportService.CreateVehicleAsync(request, ct));

    [HttpPost("drivers")]
    public async Task<ActionResult<DriverDto>> CreateDriver(
        [FromBody] CreateDriverRequest request,
        CancellationToken ct)
        => Ok(await transportService.CreateDriverAsync(request, ct));

    [HttpPost("routes")]
    public async Task<ActionResult<RouteDto>> CreateRoute(
        [FromBody] CreateRouteRequest request,
        CancellationToken ct)
        => Ok(await transportService.CreateRouteWithStopsAsync(request, ct));

    [HttpPost("assignments")]
    public async Task<ActionResult<StudentTransportAssignmentDto>> AssignStudent(
        [FromBody] AssignStudentTransportRequest request,
        CancellationToken ct)
        => Ok(await transportService.AssignStudentAsync(request, ct));

    [HttpPost("invoices/generate")]
    public async Task<ActionResult<TransportInvoiceBatchResultDto>> GenerateInvoices(
        [FromBody] GenerateTransportInvoicesRequest request,
        CancellationToken ct)
        => Ok(await transportService.GenerateMonthlyInvoicesAsync(request, ct));

    [HttpPost("expenses")]
    public async Task<ActionResult<VehicleExpenseDto>> RecordExpense(
        [FromBody] RecordVehicleExpenseRequest request,
        CancellationToken ct)
        => Ok(await transportService.RecordVehicleExpenseAsync(request, ct));
}
