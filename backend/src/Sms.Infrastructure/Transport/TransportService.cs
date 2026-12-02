using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Sms.Application.Common.Exceptions;
using Sms.Application.Security;
using Sms.Application.Transport;
using Sms.Contracts.Transport;
using Sms.Domain.Common;
using Sms.Domain.Security;
using Sms.Domain.Transport;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Vault;

namespace Sms.Infrastructure.Transport;

public sealed partial class TransportService(
    SmsDbContext dbContext,
    ICurrentUserContext currentUser,
    AesGcmFieldEncryptionService encryptionService) : ITransportService
{
    [GeneratedRegex(@"^\d{4}-(0[1-9]|1[0-2])$")]
    private static partial Regex YearMonthRegex();

    public async Task<TransportOverviewDto> GetOverviewAsync(Guid? branchId = null, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (branchId.HasValue && !currentUser.CanAccessBranch(branchId.Value))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var allowed = currentUser.AllowedBranchIds.ToArray();
        var vFilter = branchId.HasValue ? "AND branch_id = @branch" : (allowed.Length > 0 ? "AND branch_id = ANY(@allowed)" : string.Empty);
        var rAliasFilter = branchId.HasValue ? "AND r.branch_id = @branch" : (allowed.Length > 0 ? "AND r.branch_id = ANY(@allowed)" : string.Empty);
        var saAliasFilter = branchId.HasValue ? "AND sa.branch_id = @branch" : (allowed.Length > 0 ? "AND sa.branch_id = ANY(@allowed)" : string.Empty);
        var veAliasFilter = branchId.HasValue ? "AND ve.branch_id = @branch" : (allowed.Length > 0 ? "AND ve.branch_id = ANY(@allowed)" : string.Empty);

        void BindScope(NpgsqlCommand cmd)
        {
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            if (branchId.HasValue) cmd.Parameters.AddWithValue("branch", branchId.Value);
            else if (allowed.Length > 0) cmd.Parameters.AddWithValue("allowed", allowed);
        }

        var vehicles = new List<VehicleDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT id, branch_id, registration_no, vehicle_type, seat_capacity, fitness_expiry, status
              FROM transport.vehicles
             WHERE institution_id = @inst {vFilter}
             ORDER BY created_at DESC;
            """, conn))
        {
            BindScope(cmd);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                vehicles.Add(new VehicleDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3),
                    r.GetInt32(4), r.GetFieldValue<DateOnly>(5), r.GetString(6)));
            }
        }

        var drivers = new List<DriverDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT id, branch_id, full_name_en, full_name_bn, phone_e164, license_no, license_expiry, status
              FROM transport.drivers
             WHERE institution_id = @inst {vFilter}
             ORDER BY created_at DESC;
            """, conn))
        {
            BindScope(cmd);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                drivers.Add(new DriverDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3),
                    r.GetString(4), r.GetString(5), r.GetFieldValue<DateOnly>(6), r.GetString(7)));
            }
        }

        var stopsByRoute = new Dictionary<Guid, List<RouteStopDto>>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT rs.route_id, rs.id, rs.stop_order, rs.stop_name_en, rs.stop_name_bn,
                   rs.pickup_time, rs.dropoff_time, rs.stop_monthly_fee_bdt
              FROM transport.route_stops rs
              JOIN transport.routes r ON r.id = rs.route_id
             WHERE r.institution_id = @inst {rAliasFilter}
             ORDER BY rs.stop_order ASC;
            """, conn))
        {
            BindScope(cmd);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var routeId = r.GetGuid(0);
                if (!stopsByRoute.TryGetValue(routeId, out var list))
                {
                    list = [];
                    stopsByRoute[routeId] = list;
                }
                list.Add(new RouteStopDto(
                    r.GetGuid(1), r.GetInt32(2), r.GetString(3), r.GetString(4),
                    r.GetFieldValue<TimeOnly>(5), r.GetFieldValue<TimeOnly>(6),
                    r.IsDBNull(7) ? null : r.GetDecimal(7)));
            }
        }

        var routes = new List<RouteDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT id, branch_id, code, name_en, name_bn, vehicle_id, driver_id, monthly_fee_bdt
              FROM transport.routes
             WHERE institution_id = @inst {vFilter}
             ORDER BY created_at DESC;
            """, conn))
        {
            BindScope(cmd);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var id = r.GetGuid(0);
                routes.Add(new RouteDto(
                    id, r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4),
                    r.GetGuid(5), r.GetGuid(6), r.GetDecimal(7),
                    stopsByRoute.TryGetValue(id, out var s) ? s : []));
            }
        }

        var assignments = new List<StudentTransportAssignmentListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT sa.id, sa.branch_id, sa.student_id, s.student_code, p.name_en,
                   sa.enrollment_id, sa.route_id, r.code, r.name_en,
                   sa.stop_id, rs.stop_name_en, sa.effective_from,
                   COALESCE(rs.stop_monthly_fee_bdt, r.monthly_fee_bdt) AS effective_fee,
                   sa.status
              FROM transport.student_assignments sa
              JOIN people.students s ON s.id = sa.student_id
              JOIN people.persons p ON p.id = s.person_id
              JOIN transport.routes r ON r.id = sa.route_id
              JOIN transport.route_stops rs ON rs.id = sa.stop_id
             WHERE sa.institution_id = @inst {saAliasFilter}
             ORDER BY sa.created_at DESC;
            """, conn))
        {
            BindScope(cmd);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                assignments.Add(new StudentTransportAssignmentListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.GetGuid(5), r.GetGuid(6), r.GetString(7), r.GetString(8),
                    r.GetGuid(9), r.GetString(10), r.GetFieldValue<DateOnly>(11),
                    r.GetDecimal(12), r.GetString(13)));
            }
        }

        var expenses = new List<VehicleExpenseListItemDto>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT ve.id, ve.branch_id, ve.vehicle_id, v.registration_no, ve.expense_category,
                   ve.amount_bdt, ve.odometer_km, ve.expense_date, ve.notes, ve.expense_voucher_id
              FROM transport.vehicle_expenses ve
              JOIN transport.vehicles v ON v.id = ve.vehicle_id
             WHERE ve.institution_id = @inst {veAliasFilter}
             ORDER BY ve.expense_date DESC, ve.created_at DESC;
            """, conn))
        {
            BindScope(cmd);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                expenses.Add(new VehicleExpenseListItemDto(
                    r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                    r.GetDecimal(5), r.GetInt32(6), r.GetFieldValue<DateOnly>(7),
                    r.GetString(8), r.GetGuid(9)));
            }
        }

        return new TransportOverviewDto(vehicles, drivers, routes, assignments, expenses);
    }

    public async Task<VehicleDto> CreateVehicleAsync(CreateVehicleRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.TransportManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (request.VehicleType is not ("Bus" or "Microbus" or "Van"))
            throw new DomainRuleException("INVALID_VEHICLE_TYPE", "VehicleType must be Bus, Microbus, or Van.");
        if (request.SeatCapacity is <= 0 or > 120)
            throw new DomainRuleException("INVALID_SEAT_CAPACITY", "SeatCapacity must be between 1 and 120.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        var regNo = request.RegistrationNo.Trim().ToUpperInvariant();
        try
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO transport.vehicles (
                    id, institution_id, branch_id, registration_no, vehicle_type, seat_capacity, fitness_expiry, status
                ) VALUES (
                    @id, @inst, @branch, @reg, @type, @cap, @fit, 'Active'
                );
                """, conn);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("branch", request.BranchId);
            cmd.Parameters.AddWithValue("reg", regNo);
            cmd.Parameters.AddWithValue("type", request.VehicleType);
            cmd.Parameters.AddWithValue("cap", request.SeatCapacity);
            cmd.Parameters.AddWithValue("fit", request.FitnessExpiry);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("VEHICLE_EXISTS", $"Vehicle '{regNo}' is already registered.");
        }

        return new VehicleDto(id, request.BranchId, regNo, request.VehicleType, request.SeatCapacity, request.FitnessExpiry, "Active");
    }

    public async Task<DriverDto> CreateDriverAsync(CreateDriverRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.TransportManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);

        var id = Guid.CreateVersion7();
        var licenseNo = request.LicenseNo.Trim().ToUpperInvariant();
        try
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO transport.drivers (
                    id, institution_id, branch_id, employee_id, full_name_en, full_name_bn,
                    phone_e164, license_no, license_expiry, status
                ) VALUES (
                    @id, @inst, @branch, CAST(@emp AS uuid), @en, @bn, @phone, @lic, @exp, 'Active'
                );
                """, conn);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            cmd.Parameters.AddWithValue("branch", request.BranchId);
            cmd.Parameters.Add(new NpgsqlParameter("emp", NpgsqlDbType.Uuid) { Value = (object?)request.EmployeeId ?? DBNull.Value });
            cmd.Parameters.AddWithValue("en", request.FullNameEn.Trim());
            cmd.Parameters.AddWithValue("bn", request.FullNameBn.Trim());
            cmd.Parameters.AddWithValue("phone", request.PhoneE164.Trim());
            cmd.Parameters.AddWithValue("lic", licenseNo);
            cmd.Parameters.AddWithValue("exp", request.LicenseExpiry);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("DRIVER_LICENSE_EXISTS", $"Driver license '{licenseNo}' already exists.");
        }

        return new DriverDto(id, request.BranchId, request.FullNameEn.Trim(), request.FullNameBn.Trim(),
            request.PhoneE164.Trim(), licenseNo, request.LicenseExpiry, "Active");
    }

    public async Task<RouteDto> CreateRouteWithStopsAsync(CreateRouteRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.TransportManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (request.Stops.Count == 0)
            throw new DomainRuleException("STOPS_REQUIRED", "A route must have at least one stop.");
        if (request.MonthlyFeeBdt < 0m)
            throw new DomainRuleException("INVALID_FEE", "MonthlyFeeBdt cannot be negative.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var routeId = Guid.CreateVersion7();
        var code = request.Code.Trim().ToUpperInvariant();
        try
        {
            await using var rCmd = new NpgsqlCommand("""
                INSERT INTO transport.routes (
                    id, institution_id, branch_id, code, name_en, name_bn,
                    vehicle_id, driver_id, monthly_fee_bdt, is_active
                ) VALUES (
                    @id, @inst, @branch, @code, @en, @bn, @vid, @did, @fee, TRUE
                );
                """, conn, tx);
            rCmd.Parameters.AddWithValue("id", routeId);
            rCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            rCmd.Parameters.AddWithValue("branch", request.BranchId);
            rCmd.Parameters.AddWithValue("code", code);
            rCmd.Parameters.AddWithValue("en", request.NameEn.Trim());
            rCmd.Parameters.AddWithValue("bn", request.NameBn.Trim());
            rCmd.Parameters.AddWithValue("vid", request.VehicleId);
            rCmd.Parameters.AddWithValue("did", request.DriverId);
            rCmd.Parameters.AddWithValue("fee", request.MonthlyFeeBdt);
            await rCmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("ROUTE_EXISTS", $"Route '{code}' already exists in this branch.");
        }

        var stops = new List<RouteStopDto>(request.Stops.Count);
        foreach (var s in request.Stops.OrderBy(x => x.StopOrder))
        {
            var stopId = Guid.CreateVersion7();
            await using var sCmd = new NpgsqlCommand("""
                INSERT INTO transport.route_stops (
                    id, route_id, stop_order, stop_name_en, stop_name_bn,
                    pickup_time, dropoff_time, stop_monthly_fee_bdt
                ) VALUES (
                    @id, @rid, @ord, @en, @bn, @pick, @drop, @fee
                );
                """, conn, tx);
            sCmd.Parameters.AddWithValue("id", stopId);
            sCmd.Parameters.AddWithValue("rid", routeId);
            sCmd.Parameters.AddWithValue("ord", s.StopOrder);
            sCmd.Parameters.AddWithValue("en", s.StopNameEn.Trim());
            sCmd.Parameters.AddWithValue("bn", s.StopNameBn.Trim());
            sCmd.Parameters.AddWithValue("pick", s.PickupTime);
            sCmd.Parameters.AddWithValue("drop", s.DropoffTime);
            sCmd.Parameters.Add(new NpgsqlParameter("fee", NpgsqlDbType.Numeric) { Value = (object?)s.StopMonthlyFeeBdt ?? DBNull.Value });
            await sCmd.ExecuteNonQueryAsync(ct);

            stops.Add(new RouteStopDto(stopId, s.StopOrder, s.StopNameEn.Trim(), s.StopNameBn.Trim(),
                s.PickupTime, s.DropoffTime, s.StopMonthlyFeeBdt));
        }

        await tx.CommitAsync(ct);
        return new RouteDto(routeId, request.BranchId, code, request.NameEn.Trim(), request.NameBn.Trim(),
            request.VehicleId, request.DriverId, request.MonthlyFeeBdt, stops);
    }

    public async Task<StudentTransportAssignmentDto> AssignStudentAsync(AssignStudentTransportRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.TransportManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid vehicleId;
        int seatCapacity;
        decimal routeFee;
        decimal? stopFee;

        await using (var infoCmd = new NpgsqlCommand("""
            SELECT r.vehicle_id, v.seat_capacity, r.monthly_fee_bdt, rs.stop_monthly_fee_bdt
              FROM transport.routes r
              JOIN transport.vehicles v ON v.id = r.vehicle_id
              JOIN transport.route_stops rs ON rs.route_id = r.id
             WHERE r.id = @rid AND rs.id = @sid AND r.institution_id = @inst AND r.branch_id = @branch;
            """, conn, tx))
        {
            infoCmd.Parameters.AddWithValue("rid", request.RouteId);
            infoCmd.Parameters.AddWithValue("sid", request.StopId);
            infoCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            infoCmd.Parameters.AddWithValue("branch", request.BranchId);
            await using var r = await infoCmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new DomainRuleException("ROUTE_OR_STOP_NOT_FOUND", "Route or stop not found.", 404);
            vehicleId = r.GetGuid(0);
            seatCapacity = r.GetInt32(1);
            routeFee = r.GetDecimal(2);
            stopFee = r.IsDBNull(3) ? null : r.GetDecimal(3);
        }

        await using (var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('veh_' || @vid::text, 1201));", conn, tx))
        {
            lockCmd.Parameters.AddWithValue("vid", vehicleId);
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        await using (var cntCmd = new NpgsqlCommand("""
            SELECT COUNT(*)
              FROM transport.student_assignments sa
              JOIN transport.routes r ON r.id = sa.route_id
             WHERE r.vehicle_id = @vid AND sa.status = 'Active';
            """, conn, tx))
        {
            cntCmd.Parameters.AddWithValue("vid", vehicleId);
            var activeRiders = Convert.ToInt32(await cntCmd.ExecuteScalarAsync(ct));
            if (!TransportFareAndCapacityEvaluator.HasAvailableSeat(activeRiders, seatCapacity))
                throw new ConflictDomainException("VEHICLE_CAPACITY_EXCEEDED", $"Vehicle seat capacity ({seatCapacity}) is full.");
        }

        var assignmentId = Guid.CreateVersion7();
        try
        {
            await using var insCmd = new NpgsqlCommand("""
                INSERT INTO transport.student_assignments (
                    id, institution_id, branch_id, student_id, enrollment_id,
                    route_id, stop_id, effective_from, status, assigned_by_user_id
                ) VALUES (
                    @id, @inst, @branch, @sid, @eid, @rid, @stop, @eff, 'Active', @actor
                );
                """, conn, tx);
            insCmd.Parameters.AddWithValue("id", assignmentId);
            insCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insCmd.Parameters.AddWithValue("branch", request.BranchId);
            insCmd.Parameters.AddWithValue("sid", request.StudentId);
            insCmd.Parameters.AddWithValue("eid", request.EnrollmentId);
            insCmd.Parameters.AddWithValue("rid", request.RouteId);
            insCmd.Parameters.AddWithValue("stop", request.StopId);
            insCmd.Parameters.AddWithValue("eff", request.EffectiveFrom);
            insCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            await insCmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.CheckViolation or PostgresErrorCodes.UniqueViolation)
        {
            throw new ConflictDomainException("TRANSPORT_ASSIGNMENT_CONFLICT", ex.MessageText);
        }

        await tx.CommitAsync(ct);
        var effectiveFee = TransportFareAndCapacityEvaluator.ResolveEffectiveMonthlyFee(routeFee, stopFee);
        return new StudentTransportAssignmentDto(assignmentId, request.StudentId, request.EnrollmentId,
            request.RouteId, request.StopId, effectiveFee, "Active");
    }

    public async Task<TransportInvoiceBatchResultDto> GenerateMonthlyInvoicesAsync(
        GenerateTransportInvoicesRequest request,
        CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.TransportManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);

        var ym = (request.BillingYearMonth ?? string.Empty).Trim();
        if (!YearMonthRegex().IsMatch(ym))
            throw new DomainRuleException("INVALID_BILLING_MONTH", "BillingYearMonth must use YYYY-MM format.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var riders = new List<(Guid EnrollmentId, decimal FeeBdt)>();
        await using (var listCmd = new NpgsqlCommand("""
            SELECT sa.enrollment_id, COALESCE(rs.stop_monthly_fee_bdt, r.monthly_fee_bdt) AS fee_bdt
              FROM transport.student_assignments sa
              JOIN transport.routes r ON r.id = sa.route_id
              JOIN transport.route_stops rs ON rs.id = sa.stop_id
             WHERE sa.institution_id = @inst
               AND sa.branch_id = @branch
               AND sa.status = 'Active';
            """, conn, tx))
        {
            listCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            listCmd.Parameters.AddWithValue("branch", request.BranchId);
            await using var r = await listCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                riders.Add((r.GetGuid(0), r.GetDecimal(1)));
        }

        var generated = 0;
        var skipped = 0;
        decimal totalBilled = 0m;

        foreach (var rider in riders)
        {
            await using var insCmd = new NpgsqlCommand("""
                INSERT INTO finance.student_fee_schedules (
                    id, institution_id, branch_id, enrollment_id, cohort_code,
                    fee_type, billing_year_month, net_amount, paid_amount, status
                ) VALUES (
                    @id, @inst, @branch, @eid, 'TRANSPORT',
                    'TRANSPORT', @ym, @amt, 0, 'BILLED'
                )
                ON CONFLICT (enrollment_id, billing_year_month) WHERE fee_type = 'TRANSPORT' DO NOTHING;
                """, conn, tx);
            insCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            insCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            insCmd.Parameters.AddWithValue("branch", request.BranchId);
            insCmd.Parameters.AddWithValue("eid", rider.EnrollmentId);
            insCmd.Parameters.AddWithValue("ym", ym);
            insCmd.Parameters.AddWithValue("amt", rider.FeeBdt);
            var rows = await insCmd.ExecuteNonQueryAsync(ct);
            if (rows > 0)
            {
                generated++;
                totalBilled += rider.FeeBdt;
            }
            else
            {
                skipped++;
            }
        }

        await tx.CommitAsync(ct);
        return new TransportInvoiceBatchResultDto(ym, generated, skipped, totalBilled);
    }

    public async Task<VehicleExpenseDto> RecordVehicleExpenseAsync(RecordVehicleExpenseRequest request, CancellationToken ct = default)
    {
        RequirePermission(PermissionCodes.TransportManage);
        if (!currentUser.CanAccessBranch(request.BranchId))
            throw new DomainRuleException("NOT_FOUND", "Branch not found.", 404);
        if (request.ExpenseCategory is not ("Fuel" or "Maintenance" or "Repair" or "Insurance" or "Toll"))
            throw new DomainRuleException("INVALID_EXPENSE_CATEGORY", "ExpenseCategory must be Fuel, Maintenance, Repair, Insurance, or Toll.");
        if (request.AmountBdt <= 0m || request.OdometerKm < 0)
            throw new DomainRuleException("INVALID_EXPENSE_VALUES", "Amount must be positive and odometer non-negative.");

        await using var conn = new NpgsqlConnection(dbContext.Database.GetConnectionString());
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var voucherId = Guid.CreateVersion7();
        var expenseId = Guid.CreateVersion7();

        await using (var vCmd = new NpgsqlCommand("""
            INSERT INTO finance.expense_vouchers (
                id, institution_id, branch_id, expense_account_id, payment_account_id,
                amount_bdt, description, business_date, status, requested_by_user_id
            ) VALUES (
                @vid, @inst, @branch, @expAcc, @payAcc,
                @amt, @desc, @dt, 'Pending', @actor
            );
            INSERT INTO transport.vehicle_expenses (
                id, institution_id, branch_id, vehicle_id, expense_category,
                amount_bdt, odometer_km, expense_date, notes, expense_voucher_id, recorded_by_user_id
            ) VALUES (
                @eid, @inst, @branch, @veh, @cat,
                @amt, @odo, @dt, @notes, @vid, @actor
            );
            """, conn, tx))
        {
            vCmd.Parameters.AddWithValue("vid", voucherId);
            vCmd.Parameters.AddWithValue("eid", expenseId);
            vCmd.Parameters.AddWithValue("inst", currentUser.InstitutionId);
            vCmd.Parameters.AddWithValue("branch", request.BranchId);
            vCmd.Parameters.AddWithValue("expAcc", request.ExpenseAccountId);
            vCmd.Parameters.AddWithValue("payAcc", request.PaymentAccountId);
            vCmd.Parameters.AddWithValue("amt", request.AmountBdt);
            vCmd.Parameters.AddWithValue("desc", $"Transport {request.ExpenseCategory}: {request.Notes.Trim()}");
            vCmd.Parameters.AddWithValue("dt", request.ExpenseDate);
            vCmd.Parameters.AddWithValue("actor", currentUser.UserId);
            vCmd.Parameters.AddWithValue("veh", request.VehicleId);
            vCmd.Parameters.AddWithValue("cat", request.ExpenseCategory);
            vCmd.Parameters.AddWithValue("odo", request.OdometerKm);
            vCmd.Parameters.AddWithValue("notes", request.Notes.Trim());
            await vCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        var vault = new TamperEvidentVaultService(encryptionService.EncryptionKey, encryptionService.BlindIndexKey);
        await vault.AppendAsync(conn, new VaultAuditEntryInput(
            currentUser.InstitutionId, request.BranchId, currentUser.UserId, "TRANSPORT_EXPENSE_RECORDED",
            "VehicleExpense", expenseId.ToString(), currentUser.ClientIp,
            $$"""{"category":"{{request.ExpenseCategory}}","amount":{{request.AmountBdt}},"voucherId":"{{voucherId}}"}"""), ct);

        return new VehicleExpenseDto(expenseId, request.VehicleId, request.ExpenseCategory,
            request.AmountBdt, request.OdometerKm, request.ExpenseDate, voucherId);
    }

    private void RequirePermission(string permissionCode)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedDomainException("AUTH_REQUIRED", "Authentication required.");
        if (!currentUser.HasPermission(permissionCode))
            throw new ForbiddenDomainException("PERMISSION_DENIED", $"Missing permission: {permissionCode}");
    }
}
