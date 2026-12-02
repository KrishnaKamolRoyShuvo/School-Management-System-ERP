namespace Sms.Contracts.Transport;

public sealed record CreateVehicleRequest(
    Guid BranchId,
    string RegistrationNo,
    string VehicleType,
    int SeatCapacity,
    DateOnly FitnessExpiry);

public sealed record VehicleDto(
    Guid Id,
    Guid BranchId,
    string RegistrationNo,
    string VehicleType,
    int SeatCapacity,
    DateOnly FitnessExpiry,
    string Status);

public sealed record CreateDriverRequest(
    Guid BranchId,
    Guid? EmployeeId,
    string FullNameEn,
    string FullNameBn,
    string PhoneE164,
    string LicenseNo,
    DateOnly LicenseExpiry);

public sealed record DriverDto(
    Guid Id,
    Guid BranchId,
    string FullNameEn,
    string FullNameBn,
    string PhoneE164,
    string LicenseNo,
    DateOnly LicenseExpiry,
    string Status);

public sealed record RouteStopInput(
    int StopOrder,
    string StopNameEn,
    string StopNameBn,
    TimeOnly PickupTime,
    TimeOnly DropoffTime,
    decimal? StopMonthlyFeeBdt);

public sealed record CreateRouteRequest(
    Guid BranchId,
    string Code,
    string NameEn,
    string NameBn,
    Guid VehicleId,
    Guid DriverId,
    decimal MonthlyFeeBdt,
    IReadOnlyList<RouteStopInput> Stops);

public sealed record RouteStopDto(
    Guid Id,
    int StopOrder,
    string StopNameEn,
    string StopNameBn,
    TimeOnly PickupTime,
    TimeOnly DropoffTime,
    decimal? StopMonthlyFeeBdt);

public sealed record RouteDto(
    Guid Id,
    Guid BranchId,
    string Code,
    string NameEn,
    string NameBn,
    Guid VehicleId,
    Guid DriverId,
    decimal MonthlyFeeBdt,
    IReadOnlyList<RouteStopDto> Stops);

public sealed record AssignStudentTransportRequest(
    Guid BranchId,
    Guid StudentId,
    Guid EnrollmentId,
    Guid RouteId,
    Guid StopId,
    DateOnly EffectiveFrom);

public sealed record StudentTransportAssignmentDto(
    Guid Id,
    Guid StudentId,
    Guid EnrollmentId,
    Guid RouteId,
    Guid StopId,
    decimal EffectiveMonthlyFeeBdt,
    string Status);

public sealed record GenerateTransportInvoicesRequest(
    Guid BranchId,
    string BillingYearMonth);

public sealed record TransportInvoiceBatchResultDto(
    string BillingYearMonth,
    int GeneratedCount,
    int SkippedAlreadyBilledCount,
    decimal TotalBilledBdt);

public sealed record RecordVehicleExpenseRequest(
    Guid BranchId,
    Guid VehicleId,
    Guid ExpenseAccountId,
    Guid PaymentAccountId,
    string ExpenseCategory,
    decimal AmountBdt,
    int OdometerKm,
    DateOnly ExpenseDate,
    string Notes);

public sealed record VehicleExpenseDto(
    Guid Id,
    Guid VehicleId,
    string ExpenseCategory,
    decimal AmountBdt,
    int OdometerKm,
    DateOnly ExpenseDate,
    Guid ExpenseVoucherId);

public sealed record StudentTransportAssignmentListItemDto(
    Guid Id,
    Guid BranchId,
    Guid StudentId,
    string StudentCode,
    string StudentNameEn,
    Guid EnrollmentId,
    Guid RouteId,
    string RouteCode,
    string RouteNameEn,
    Guid StopId,
    string StopNameEn,
    DateOnly EffectiveFrom,
    decimal EffectiveMonthlyFeeBdt,
    string Status);

public sealed record VehicleExpenseListItemDto(
    Guid Id,
    Guid BranchId,
    Guid VehicleId,
    string VehicleRegistrationNo,
    string ExpenseCategory,
    decimal AmountBdt,
    int OdometerKm,
    DateOnly ExpenseDate,
    string Notes,
    Guid ExpenseVoucherId);

public sealed record TransportOverviewDto(
    IReadOnlyList<VehicleDto> Vehicles,
    IReadOnlyList<DriverDto> Drivers,
    IReadOnlyList<RouteDto> Routes,
    IReadOnlyList<StudentTransportAssignmentListItemDto> Assignments,
    IReadOnlyList<VehicleExpenseListItemDto> Expenses);
