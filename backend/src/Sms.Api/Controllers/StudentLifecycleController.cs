using Microsoft.AspNetCore.Mvc;
using Sms.Application.Lifecycle;
using Sms.Contracts.Lifecycle;

namespace Sms.Api.Controllers;

[ApiController]
[Route("api/v1/lifecycle")]
public sealed class StudentLifecycleController(IStudentLifecycleService lifecycleService) : ControllerBase
{
    [HttpPut("student-id-config")]
    public async Task<ActionResult<StudentIdConfigDto>> ConfigureStudentId(
        [FromBody] ConfigureStudentIdRequest request,
        CancellationToken ct)
        => Ok(await lifecycleService.ConfigureStudentIdAsync(request, ct));

    [HttpPost("student-id/allocate")]
    public async Task<ActionResult<AllocatedStudentIdDto>> AllocateNextStudentId(
        [FromBody] AllocateStudentIdRequest request,
        CancellationToken ct)
        => Ok(await lifecycleService.AllocateNextStudentIdAsync(request, ct));

    [HttpPost("promotions/rollover")]
    public async Task<ActionResult<PromotionBatchResultDto>> ExecuteSessionRollover(
        [FromBody] ExecuteSessionRolloverRequest request,
        CancellationToken ct)
        => Ok(await lifecycleService.ExecuteSessionRolloverAsync(request, ct));

    [HttpPost("transfers/section")]
    public async Task<ActionResult<StudentTransferResultDto>> TransferSection(
        [FromBody] SectionTransferRequest request,
        CancellationToken ct)
        => Ok(await lifecycleService.TransferSectionAsync(request, ct));

    [HttpPost("transfers/branch")]
    public async Task<ActionResult<StudentTransferResultDto>> TransferBranch(
        [FromBody] BranchTransferRequest request,
        CancellationToken ct)
        => Ok(await lifecycleService.TransferBranchAsync(request, ct));

    [HttpPost("tc-withdrawal")]
    public async Task<ActionResult<TcWithdrawalDto>> IssueTcWithdrawal(
        [FromBody] IssueTcWithdrawalRequest request,
        CancellationToken ct)
        => Ok(await lifecycleService.IssueTcWithdrawalAsync(request, ct));

    [HttpPost("duplicates/scan")]
    public async Task<ActionResult<IReadOnlyList<DuplicatePersonMatchDto>>> ScanDuplicates(
        [FromBody] DuplicateScanRequest request,
        CancellationToken ct)
        => Ok(await lifecycleService.ScanDuplicatePersonsAsync(request, ct));

    [HttpPost("import/dry-run")]
    public async Task<ActionResult<BulkImportResultDto>> DryRunImport(
        [FromBody] BulkImportStudentsRequest request,
        CancellationToken ct)
        => Ok(await lifecycleService.DryRunImportAsync(request, ct));

    [HttpPost("import/commit")]
    public async Task<ActionResult<BulkImportResultDto>> CommitImport(
        [FromBody] BulkImportStudentsRequest request,
        CancellationToken ct)
        => Ok(await lifecycleService.CommitImportAsync(request, ct));
}
