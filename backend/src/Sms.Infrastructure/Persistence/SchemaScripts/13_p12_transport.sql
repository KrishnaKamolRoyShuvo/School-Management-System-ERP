-- =============================================================================
-- School Management System ERP — Phase P12 Transport DDL
-- Target Engine: PostgreSQL 16+
-- Enforces: Seat capacity trigger, 1 active route assignment per enrollment,
-- idempotent monthly transport invoicing, and expense voucher linkage.
-- =============================================================================

CREATE SCHEMA IF NOT EXISTS transport;

CREATE TABLE IF NOT EXISTS transport.vehicles (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    registration_no VARCHAR(40) NOT NULL,
    vehicle_type VARCHAR(30) NOT NULL CHECK (vehicle_type IN ('Bus', 'Microbus', 'Van')),
    seat_capacity INT NOT NULL CHECK (seat_capacity > 0 AND seat_capacity <= 120),
    fitness_expiry DATE NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Active' CHECK (status IN ('Active', 'Maintenance', 'Retired')),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, registration_no)
);

CREATE TABLE IF NOT EXISTS transport.drivers (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    employee_id UUID REFERENCES people.employees(id),
    full_name_en VARCHAR(150) NOT NULL,
    full_name_bn VARCHAR(150) NOT NULL,
    phone_e164 VARCHAR(25) NOT NULL,
    license_no VARCHAR(60) NOT NULL,
    license_expiry DATE NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Active' CHECK (status IN ('Active', 'Suspended', 'Inactive')),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, license_no)
);

CREATE TABLE IF NOT EXISTS transport.routes (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    code VARCHAR(30) NOT NULL,
    name_en VARCHAR(120) NOT NULL,
    name_bn VARCHAR(120) NOT NULL,
    vehicle_id UUID NOT NULL REFERENCES transport.vehicles(id),
    driver_id UUID NOT NULL REFERENCES transport.drivers(id),
    monthly_fee_bdt NUMERIC(14,2) NOT NULL CHECK (monthly_fee_bdt >= 0),
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (branch_id, code)
);

CREATE TABLE IF NOT EXISTS transport.route_stops (
    id UUID PRIMARY KEY,
    route_id UUID NOT NULL REFERENCES transport.routes(id) ON DELETE CASCADE,
    stop_order INT NOT NULL CHECK (stop_order > 0),
    stop_name_en VARCHAR(120) NOT NULL,
    stop_name_bn VARCHAR(120) NOT NULL,
    pickup_time TIME NOT NULL,
    dropoff_time TIME NOT NULL,
    stop_monthly_fee_bdt NUMERIC(14,2) CHECK (stop_monthly_fee_bdt IS NULL OR stop_monthly_fee_bdt >= 0),
    UNIQUE (route_id, stop_order)
);

CREATE TABLE IF NOT EXISTS transport.student_assignments (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    student_id UUID NOT NULL REFERENCES people.students(id),
    enrollment_id UUID NOT NULL REFERENCES academics.enrollments(id),
    route_id UUID NOT NULL REFERENCES transport.routes(id),
    stop_id UUID NOT NULL REFERENCES transport.route_stops(id),
    effective_from DATE NOT NULL,
    effective_to DATE,
    status VARCHAR(20) NOT NULL DEFAULT 'Active' CHECK (status IN ('Active', 'Ended')),
    assigned_by_user_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_transport_active_student_enrollment
    ON transport.student_assignments (enrollment_id)
    WHERE status = 'Active';

CREATE OR REPLACE FUNCTION transport.enforce_vehicle_seat_capacity()
RETURNS TRIGGER AS $$
DECLARE
    v_vehicle_id UUID;
    v_capacity INT;
    v_active_count INT;
BEGIN
    IF NEW.status = 'Active' THEN
        SELECT r.vehicle_id, v.seat_capacity
          INTO v_vehicle_id, v_capacity
          FROM transport.routes r
          JOIN transport.vehicles v ON v.id = r.vehicle_id
         WHERE r.id = NEW.route_id;

        IF v_vehicle_id IS NULL THEN
            RAISE EXCEPTION 'ROUTE_OR_VEHICLE_NOT_FOUND' USING ERRCODE = 'foreign_key_violation';
        END IF;

        SELECT COUNT(*)
          INTO v_active_count
          FROM transport.student_assignments sa
          JOIN transport.routes r ON r.id = sa.route_id
         WHERE r.vehicle_id = v_vehicle_id
           AND sa.status = 'Active'
           AND sa.id <> NEW.id;

        IF v_active_count >= v_capacity THEN
            RAISE EXCEPTION 'VEHICLE_CAPACITY_EXCEEDED: Vehicle seat capacity (%) reached.', v_capacity
                USING ERRCODE = 'check_violation';
        END IF;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_enforce_vehicle_seat_capacity ON transport.student_assignments;
CREATE TRIGGER trg_enforce_vehicle_seat_capacity
BEFORE INSERT OR UPDATE ON transport.student_assignments
FOR EACH ROW EXECUTE FUNCTION transport.enforce_vehicle_seat_capacity();

CREATE TABLE IF NOT EXISTS transport.vehicle_expenses (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    vehicle_id UUID NOT NULL REFERENCES transport.vehicles(id),
    expense_category VARCHAR(30) NOT NULL CHECK (expense_category IN ('Fuel', 'Maintenance', 'Repair', 'Insurance', 'Toll')),
    amount_bdt NUMERIC(14,2) NOT NULL CHECK (amount_bdt > 0),
    odometer_km INT NOT NULL CHECK (odometer_km >= 0),
    expense_date DATE NOT NULL,
    notes TEXT NOT NULL,
    expense_voucher_id UUID NOT NULL REFERENCES finance.expense_vouchers(id),
    recorded_by_user_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_transport_monthly_fee_schedule
    ON finance.student_fee_schedules (enrollment_id, billing_year_month)
    WHERE fee_type = 'TRANSPORT';
