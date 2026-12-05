-- =============================================================================
-- School Management System ERP — Phase P5 Student Lifecycle, Clearance & Import
-- Target Engine: PostgreSQL 16+
-- Enforces: Configurable Student ID sequences, idempotent session rollover,
-- capacity-safe section/branch transfers, TC clearance gate, and idempotent
-- dry-run/commit bulk student imports.
-- =============================================================================

CREATE TABLE IF NOT EXISTS core.student_id_configs (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    wing_id UUID NOT NULL REFERENCES core.academic_wings(id),
    pattern_template VARCHAR(80) NOT NULL DEFAULT '{PREFIX}-{BRANCH}-{YEAR}-{SEQ:4}',
    prefix VARCHAR(16) NOT NULL DEFAULT 'STU',
    sequence_padding INT NOT NULL DEFAULT 4 CHECK (sequence_padding BETWEEN 3 AND 8),
    reset_annually BOOLEAN NOT NULL DEFAULT TRUE,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, wing_id)
);

CREATE TABLE IF NOT EXISTS core.student_id_counters (
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    wing_id UUID NOT NULL REFERENCES core.academic_wings(id),
    branch_code VARCHAR(8) NOT NULL,
    scope_year INT NOT NULL,
    last_sequence BIGINT NOT NULL DEFAULT 0,
    PRIMARY KEY (institution_id, wing_id, branch_code, scope_year)
);

CREATE TABLE IF NOT EXISTS academics.promotion_batches (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    from_session_id UUID NOT NULL REFERENCES academics.academic_sessions(id),
    to_session_id UUID NOT NULL REFERENCES academics.academic_sessions(id),
    idempotency_key VARCHAR(120),
    executed_by UUID NOT NULL,
    executed_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_promotion_batch_idem
    ON academics.promotion_batches (institution_id, idempotency_key)
    WHERE idempotency_key IS NOT NULL;

CREATE TABLE IF NOT EXISTS academics.promotion_items (
    id UUID PRIMARY KEY,
    batch_id UUID NOT NULL REFERENCES academics.promotion_batches(id) ON DELETE CASCADE,
    student_id UUID NOT NULL REFERENCES people.students(id),
    source_enrollment_id UUID NOT NULL REFERENCES academics.enrollments(id),
    target_enrollment_id UUID REFERENCES academics.enrollments(id),
    outcome VARCHAR(30) NOT NULL CHECK (outcome IN ('Promoted', 'Repeated', 'Graduated', 'SkippedAlreadyEnrolled')),
    remarks TEXT
);

CREATE TABLE IF NOT EXISTS academics.student_transfers (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    student_id UUID NOT NULL REFERENCES people.students(id),
    transfer_type VARCHAR(20) NOT NULL CHECK (transfer_type IN ('Section', 'Branch')),
    from_branch_id UUID NOT NULL REFERENCES core.branches(id),
    to_branch_id UUID NOT NULL REFERENCES core.branches(id),
    from_section_id UUID NOT NULL REFERENCES academics.sections(id),
    to_section_id UUID NOT NULL REFERENCES academics.sections(id),
    source_enrollment_id UUID NOT NULL REFERENCES academics.enrollments(id),
    target_enrollment_id UUID NOT NULL REFERENCES academics.enrollments(id),
    reason TEXT NOT NULL,
    processed_by UUID NOT NULL,
    processed_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS people.tc_withdrawals (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    student_id UUID NOT NULL REFERENCES people.students(id),
    tc_number VARCHAR(40) NOT NULL UNIQUE,
    withdrawal_type VARCHAR(20) NOT NULL CHECK (withdrawal_type IN ('Transferred', 'Withdrawn')),
    reason TEXT NOT NULL,
    outstanding_dues_bdt NUMERIC(12,2) NOT NULL DEFAULT 0,
    library_cleared BOOLEAN NOT NULL DEFAULT TRUE,
    asset_cleared BOOLEAN NOT NULL DEFAULT TRUE,
    principal_override_reason TEXT,
    issued_by UUID NOT NULL,
    issued_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS core.import_batches (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    wing_id UUID NOT NULL REFERENCES core.academic_wings(id),
    idempotency_key VARCHAR(120) NOT NULL,
    mode VARCHAR(20) NOT NULL CHECK (mode IN ('DryRun', 'Committed')),
    total_rows INT NOT NULL,
    valid_rows INT NOT NULL,
    duplicate_rows INT NOT NULL,
    invalid_rows INT NOT NULL,
    imported_count INT NOT NULL DEFAULT 0,
    created_by UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, idempotency_key)
);

CREATE TABLE IF NOT EXISTS core.import_batch_rows (
    id UUID PRIMARY KEY,
    batch_id UUID NOT NULL REFERENCES core.import_batches(id) ON DELETE CASCADE,
    row_number INT NOT NULL,
    row_fingerprint CHAR(64) NOT NULL,
    student_name_en VARCHAR(180),
    status VARCHAR(30) NOT NULL CHECK (status IN ('Valid', 'Imported', 'DuplicateExisting', 'DuplicateInFile', 'Invalid')),
    message TEXT,
    created_student_id UUID REFERENCES people.students(id)
);
