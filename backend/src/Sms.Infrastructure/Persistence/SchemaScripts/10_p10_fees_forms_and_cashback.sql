-- =============================================================================
-- School Management System ERP — Phase P10 Dynamic Fees, Forms & Cashback DDL
-- Target Engine: PostgreSQL 16+
-- Builds atop Stage-1 finance.student_fee_schedules (ux_one_paid_admission_fee_per_enrollment)
-- adding Blank-Canvas Dynamic Fee Form templates, idempotent fee checkouts,
-- and 3-way double-payment resolution with SHA-256 hashed 4-digit cashback codes.
-- =============================================================================

CREATE TABLE IF NOT EXISTS finance.fee_form_templates (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    wing_id UUID NOT NULL REFERENCES core.academic_wings(id),
    code VARCHAR(40) NOT NULL,
    title_en VARCHAR(160) NOT NULL,
    title_bn VARCHAR(160) NOT NULL,
    fee_type VARCHAR(30) NOT NULL CHECK (fee_type IN ('ADMISSION', 'MONTHLY_TUITION', 'TRANSPORT', 'HOSTEL', 'BOARD_EXAM', 'CUSTOM')),
    coa_account_id UUID NOT NULL REFERENCES finance.accounts(id),
    min_amount_bdt NUMERIC(18,2) NOT NULL CHECK (min_amount_bdt >= 0),
    max_amount_bdt NUMERIC(18,2) NOT NULL CHECK (max_amount_bdt >= min_amount_bdt),
    valid_from DATE NOT NULL,
    valid_to DATE NOT NULL CHECK (valid_to >= valid_from),
    fields_schema_json JSONB NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Draft' CHECK (status IN ('Draft', 'Published')),
    created_by_user_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, code)
);

CREATE TABLE IF NOT EXISTS finance.fee_payments (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    student_id UUID NOT NULL REFERENCES people.students(id),
    enrollment_id UUID NOT NULL REFERENCES academics.enrollments(id),
    idempotency_key VARCHAR(120) NOT NULL,
    receipt_number VARCHAR(30) NOT NULL UNIQUE,
    payment_channel VARCHAR(30) NOT NULL CHECK (payment_channel IN ('CounterCash', 'OnlineSimulated')),
    total_paid_bdt NUMERIC(18,2) NOT NULL CHECK (total_paid_bdt > 0),
    advance_credit_bdt NUMERIC(18,2) NOT NULL DEFAULT 0,
    journal_entry_id UUID NOT NULL REFERENCES finance.journal_entries(id),
    paid_by_user_id UUID NOT NULL,
    paid_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, idempotency_key)
);

CREATE TABLE IF NOT EXISTS finance.double_payment_cases (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    student_id UUID NOT NULL REFERENCES people.students(id),
    enrollment_id UUID NOT NULL REFERENCES academics.enrollments(id),
    original_receipt_number VARCHAR(30) NOT NULL,
    overpayment_amount_bdt NUMERIC(18,2) NOT NULL CHECK (overpayment_amount_bdt > 0),
    resolution_mode VARCHAR(30) NOT NULL DEFAULT 'Pending'
        CHECK (resolution_mode IN ('Pending', 'NextMonthCredit', 'OnlineCashback', 'OfflineCounterCashback')),
    status VARCHAR(30) NOT NULL DEFAULT 'Open'
        CHECK (status IN ('Open', 'QueuedOffline', 'AwaitingCashierCode', 'Resolved', 'LockedOut')),
    cashback_code_hash CHAR(64),
    cashback_code_hint VARCHAR(12),
    cashback_expires_at TIMESTAMPTZ,
    last_regenerated_at TIMESTAMPTZ,
    failed_attempts INT NOT NULL DEFAULT 0,
    resolved_by_user_id UUID,
    resolved_at TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
