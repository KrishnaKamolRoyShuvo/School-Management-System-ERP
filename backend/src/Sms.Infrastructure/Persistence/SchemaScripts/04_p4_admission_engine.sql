-- =============================================================================
-- School Management System ERP — Phase P4 Concurrency-Safe Admission Engine DDL
-- Target Engine: PostgreSQL 16+
-- Enforces: Zero seat overbooking (advisory lock + FOR UPDATE + DB trigger),
-- idempotent applications & confirmations, sibling guardian matching, and
-- expiring hashed first-time guardian onboarding codes.
-- =============================================================================

CREATE TABLE IF NOT EXISTS admission.admission_cycles (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    wing_id UUID NOT NULL REFERENCES core.academic_wings(id),
    academic_session_id UUID NOT NULL REFERENCES academics.academic_sessions(id),
    class_id UUID NOT NULL REFERENCES academics.academic_classes(id),
    section_id UUID NOT NULL REFERENCES academics.sections(id),
    code VARCHAR(40) NOT NULL,
    name_en VARCHAR(160) NOT NULL,
    name_bn VARCHAR(160) NOT NULL,
    opens_at TIMESTAMPTZ NOT NULL,
    closes_at TIMESTAMPTZ NOT NULL,
    seat_capacity INT NOT NULL CHECK (seat_capacity > 0 AND seat_capacity <= 500),
    seat_hold_ttl_minutes INT NOT NULL DEFAULT 30 CHECK (seat_hold_ttl_minutes BETWEEN 1 AND 10080),
    min_age_years INT CHECK (min_age_years IS NULL OR min_age_years BETWEEN 3 AND 25),
    max_age_years INT CHECK (max_age_years IS NULL OR max_age_years BETWEEN 3 AND 30),
    min_passing_score NUMERIC(6,2) NOT NULL DEFAULT 0 CHECK (min_passing_score >= 0),
    gender_policy VARCHAR(20) NOT NULL DEFAULT 'CoEducation' CHECK (gender_policy IN ('CoEducation', 'BoysOnly', 'GirlsOnly')),
    status VARCHAR(20) NOT NULL DEFAULT 'Open' CHECK (status IN ('Draft', 'Open', 'Closed')),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (branch_id, academic_session_id, code),
    CHECK (closes_at > opens_at)
);

CREATE TABLE IF NOT EXISTS admission.applications (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    wing_id UUID NOT NULL REFERENCES core.academic_wings(id),
    cycle_id UUID NOT NULL REFERENCES admission.admission_cycles(id),
    tracking_code VARCHAR(40) NOT NULL UNIQUE,
    idempotency_key VARCHAR(120),
    applicant_name_en VARCHAR(180) NOT NULL,
    applicant_name_bn VARCHAR(180) NOT NULL,
    date_of_birth DATE NOT NULL,
    gender VARCHAR(20) NOT NULL CHECK (gender IN ('Male', 'Female', 'Other')),
    blood_group VARCHAR(10) NOT NULL DEFAULT 'Unknown',
    religion VARCHAR(40) NOT NULL DEFAULT 'Islam',
    address_en TEXT NOT NULL,
    address_bn TEXT NOT NULL,
    phone_e164 VARCHAR(25) NOT NULL,
    birth_reg_encrypted BYTEA,
    birth_reg_blind_hash CHAR(64),
    guardian_name_en VARCHAR(180) NOT NULL,
    guardian_name_bn VARCHAR(180) NOT NULL,
    guardian_phone_e164 VARCHAR(25) NOT NULL,
    guardian_relationship VARCHAR(30) NOT NULL CHECK (guardian_relationship IN ('Father', 'Mother', 'LegalGuardian')),
    guardian_nid_encrypted BYTEA,
    guardian_nid_blind_hash CHAR(64),
    exam_score NUMERIC(6,2),
    merit_rank INT,
    waitlist_position INT,
    status VARCHAR(30) NOT NULL DEFAULT 'Submitted'
        CHECK (status IN ('Submitted', 'UnderReview', 'MeritListed', 'Waitlisted', 'SeatHeld', 'Confirmed', 'Rejected', 'Cancelled', 'Expired')),
    converted_student_id UUID REFERENCES people.students(id),
    converted_enrollment_id UUID REFERENCES academics.enrollments(id),
    confirmed_at TIMESTAMPTZ,
    confirmed_by UUID,
    row_version BIGINT NOT NULL DEFAULT 1,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_admission_app_idempotency
    ON admission.applications (cycle_id, idempotency_key)
    WHERE idempotency_key IS NOT NULL;

CREATE UNIQUE INDEX IF NOT EXISTS ux_admission_app_bcn_active
    ON admission.applications (cycle_id, birth_reg_blind_hash)
    WHERE birth_reg_blind_hash IS NOT NULL
      AND status NOT IN ('Rejected', 'Cancelled', 'Expired');

CREATE INDEX IF NOT EXISTS ix_admission_apps_cycle_status
    ON admission.applications (cycle_id, status, waitlist_position, merit_rank);

CREATE TABLE IF NOT EXISTS admission.seat_holds (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    cycle_id UUID NOT NULL REFERENCES admission.admission_cycles(id),
    application_id UUID NOT NULL REFERENCES admission.applications(id) ON DELETE CASCADE,
    status VARCHAR(20) NOT NULL DEFAULT 'Active' CHECK (status IN ('Active', 'Converted', 'Released', 'Expired')),
    held_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    expires_at TIMESTAMPTZ NOT NULL,
    released_at TIMESTAMPTZ
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_seat_hold_one_active_per_app
    ON admission.seat_holds (application_id)
    WHERE status = 'Active';

CREATE INDEX IF NOT EXISTS ix_seat_holds_cycle_status_exp
    ON admission.seat_holds (cycle_id, status, expires_at);

-- Defense-in-depth PostgreSQL trigger: guarantees occupied seats (Active non-expired + Converted)
-- can NEVER exceed admission_cycles.seat_capacity regardless of caller or node concurrency.
CREATE OR REPLACE FUNCTION admission.enforce_seat_capacity_invariant()
RETURNS TRIGGER AS $$
DECLARE
    v_capacity INT;
    v_occupied INT;
BEGIN
    IF NEW.status IN ('Active', 'Converted') THEN
        SELECT seat_capacity
          INTO v_capacity
          FROM admission.admission_cycles
         WHERE id = NEW.cycle_id
         FOR UPDATE;

        SELECT COUNT(*)
          INTO v_occupied
          FROM admission.seat_holds
         WHERE cycle_id = NEW.cycle_id
           AND id <> NEW.id
           AND (
               status = 'Converted'
               OR (status = 'Active' AND expires_at > NOW())
           );

        IF v_occupied >= v_capacity THEN
            RAISE EXCEPTION 'ADMISSION_SEATS_FULL: Cycle % has reached maximum capacity (%).', NEW.cycle_id, v_capacity
                USING ERRCODE = 'check_violation';
        END IF;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_prevent_admission_seat_overbooking ON admission.seat_holds;
CREATE TRIGGER trg_prevent_admission_seat_overbooking
BEFORE INSERT OR UPDATE ON admission.seat_holds
FOR EACH ROW EXECUTE FUNCTION admission.enforce_seat_capacity_invariant();

CREATE TABLE IF NOT EXISTS admission.guardian_onboarding_codes (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    guardian_id UUID NOT NULL REFERENCES people.guardians(id),
    application_id UUID NOT NULL REFERENCES admission.applications(id) UNIQUE,
    code_hash CHAR(64) NOT NULL,
    code_hint VARCHAR(20) NOT NULL,
    is_sibling_match BOOLEAN NOT NULL DEFAULT FALSE,
    expires_at TIMESTAMPTZ NOT NULL,
    redeemed_at TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
