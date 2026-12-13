using Sms.Contracts.Hr;

namespace Sms.Application.Hr;

public interface IHrPayrollService
{
    Task<HrOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default);
    Task<EmploymentContractDto> CreateContractAsync(CreateEmploymentContractRequest request, CancellationToken ct = default);
    Task<LeaveTypeDto> CreateLeaveTypeAsync(CreateLeaveTypeRequest request, CancellationToken ct = default);
    Task<LeaveBalanceDto> AllocateLeaveBalanceAsync(AllocateLeaveBalanceRequest request, CancellationToken ct = default);
    Task<LeaveRequestDto> CreateLeaveRequestAsync(CreateLeaveRequest request, CancellationToken ct = default);
    Task<LeaveRequestDto> DecideLeaveRequestAsync(Guid leaveRequestId, LeaveDecisionRequest request, CancellationToken ct = default);

    Task<PayoutPinStatusDto> SetPayoutPinAsync(Guid employeeId, SetPayoutPinRequest request, CancellationToken ct = default);
    Task<PayoutPinStatusDto> ResetPayoutPinAsync(Guid employeeId, ResetPayoutPinRequest request, CancellationToken ct = default);

    Task<IncentiveDto> CreateIncentiveAsync(CreateIncentiveRequest request, CancellationToken ct = default);
    Task<PayrollRunDto> CreatePayrollRunAsync(CreatePayrollRunRequest request, CancellationToken ct = default);
    Task<PayrollRunDto> ApprovePayrollRunAsync(Guid payrollRunId, CancellationToken ct = default);

    Task<SalaryPaymentDto> PaySalaryCashAsync(Guid payrollItemId, PaySalaryCashRequest request, CancellationToken ct = default);
    Task<SalaryPaymentDto> PaySalaryDigitalAsync(Guid payrollItemId, PaySalaryDigitalRequest request, CancellationToken ct = default);
    Task<PayrollRunDto> RequestBulkPayAsync(Guid payrollRunId, CancellationToken ct = default);
    Task<BulkPayrollResultDto> ApproveAndExecuteBulkPayAsync(Guid payrollRunId, BulkApprovePayrollRequest request, CancellationToken ct = default);
    Task<byte[]> DownloadPayslipPdfAsync(Guid salaryPaymentId, CancellationToken ct = default);
    Task<AttendancePayrollPreviewDto> GetAttendancePayrollPreviewAsync(Guid branchId, int year, int month, CancellationToken ct = default);
    Task<StaffLoanDto> CreateStaffLoanAsync(CreateStaffLoanRequest request, CancellationToken ct = default);
    Task<string> ExportMpoSplitCsvAsync(Guid payrollRunId, CancellationToken ct = default);
    Task<IReadOnlyList<LeaveTypeDto>> GetMyLeaveTypesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<LeaveRequestListItemDto>> GetMyLeavesAsync(CancellationToken ct = default);
    Task<LeaveRequestDto> SubmitMyLeaveAsync(CreateMyLeaveRequest request, CancellationToken ct = default);
}
