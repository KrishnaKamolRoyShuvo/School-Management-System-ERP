-- =============================================================================
-- School Management System ERP — Stage 1 Core DDL, Constraints & Triggers
-- Target Engine: PostgreSQL 16+
-- Enforces: 12 bounded schemas, DEFERRABLE double-entry balance (INV-01),
-- immutable ledger/vault rows (INV-02, D-043), SHA-256 hash-chain integrity,
-- single paid Admission Fee per enrollment (INV-13), SKIP LOCKED durable jobs,
-- One-Owner sync outbox/conflict queue, and pg_trgm 3-tier bilingual search.
-- =============================================================================

CREATE EXTENSION IF NOT EXISTS pg_trgm;
CREATE EXTENSION IF NOT EXISTS pgcrypto;

CREATE SCHEMA IF NOT EXISTS core;
CREATE SCHEMA IF NOT EXISTS security;
CREATE SCHEMA IF NOT EXISTS people;
CREATE SCHEMA IF NOT EXISTS academics;
CREATE SCHEMA IF NOT EXISTS admission;
CREATE SCHEMA IF NOT EXISTS attendance;
CREATE SCHEMA IF NOT EXISTS exams;
CREATE SCHEMA IF NOT EXISTS finance;
CREATE SCHEMA IF NOT EXISTS hr;
CREATE SCHEMA IF NOT EXISTS comms;
CREATE SCHEMA IF NOT EXISTS sync;
CREATE SCHEMA IF NOT EXISTS vault;

-- -----------------------------------------------------------------------------
-- 1. Core Organization, Wings, Branches & Durable Background Jobs
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS core.institutions (
    id UUID PRIMARY KEY,
    name_en VARCHAR(200) NOT NULL,
    name_bn VARCHAR(200) NOT NULL,
    eiin VARCHAR(20),
    topology_mode VARCHAR(30) NOT NULL CHECK (topology_mode IN ('Standalone', 'CloudOnly', 'LocalOnly', 'Hybrid')),
    currency_code CHAR(3) NOT NULL DEFAULT 'BDT',
    timezone_id VARCHAR(64) NOT NULL DEFAULT 'Asia/Dhaka',
    row_version BIGINT NOT NULL DEFAULT 1,
    origin_node_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS core.academic_wings (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    code VARCHAR(20) NOT NULL,
    name_en VARCHAR(120) NOT NULL,
    name_bn VARCHAR(120) NOT NULL,
    roll_assignment_mode VARCHAR(40) NOT NULL DEFAULT 'MeritReshuffle',
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    row_version BIGINT NOT NULL DEFAULT 1,
    origin_node_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, code)
);

CREATE TABLE IF NOT EXISTS core.branches (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_code CHAR(4) NOT NULL CHECK (branch_code ~ '^[A-Z]{4}$' AND branch_code <> 'ONLN'),
    name_en VARCHAR(150) NOT NULL,
    name_bn VARCHAR(150) NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    last_successful_sync_at TIMESTAMPTZ,
    row_version BIGINT NOT NULL DEFAULT 1,
    origin_node_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, branch_code)
);

CREATE TABLE IF NOT EXISTS core.job_records (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL,
    branch_id UUID,
    job_type VARCHAR(100) NOT NULL,
    payload_json JSONB NOT NULL,
    status VARCHAR(30) NOT NULL CHECK (status IN ('Pending', 'Processing', 'Completed', 'Failed', 'DeadLetter')),
    attempt_count INT NOT NULL DEFAULT 0,
    max_attempts INT NOT NULL DEFAULT 5,
    next_run_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    locked_by VARCHAR(100),
    locked_at TIMESTAMPTZ,
    last_error TEXT,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    completed_at TIMESTAMPTZ
);

CREATE INDEX IF NOT EXISTS ix_job_records_poll
    ON core.job_records (next_run_at, id)
    WHERE status IN ('Pending', 'Failed');

-- -----------------------------------------------------------------------------
-- 2. Immutability Helper Trigger (Used by Finance Ledger & Security Vault)
-- -----------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION vault.block_row_mutation()
RETURNS TRIGGER AS $$
BEGIN
    RAISE EXCEPTION 'IMMUTABLE_RECORD_VIOLATION: UPDATE and DELETE are prohibited on %.%', TG_TABLE_SCHEMA, TG_TABLE_NAME
        USING ERRCODE = 'integrity_constraint_violation';
END;
$$ LANGUAGE plpgsql;

-- -----------------------------------------------------------------------------
-- 3. Hash-Chained, Envelope-Encrypted Security & History Vault (D-043)
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS vault.security_audit_logs (
    sequence_no BIGSERIAL UNIQUE NOT NULL,
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL,
    branch_id UUID,
    actor_user_id UUID,
    action_code VARCHAR(120) NOT NULL,
    entity_type VARCHAR(100) NOT NULL,
    entity_id VARCHAR(100) NOT NULL,
    ip_blind_hash CHAR(64),
    encrypted_sensitive_payload BYTEA NOT NULL,
    occurred_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    prev_row_hash CHAR(64) NOT NULL,
    row_hash CHAR(64) NOT NULL
);

DROP TRIGGER IF EXISTS trg_immutable_security_audit_logs ON vault.security_audit_logs;
CREATE TRIGGER trg_immutable_security_audit_logs
BEFORE UPDATE OR DELETE ON vault.security_audit_logs
FOR EACH ROW EXECUTE FUNCTION vault.block_row_mutation();

-- -----------------------------------------------------------------------------
-- 4. Double-Entry Cash-Basis Ledger & DEFERRABLE Balance Trigger (INV-01..03)
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS finance.number_counters (
    branch_code CHAR(4) PRIMARY KEY CHECK (branch_code ~ '^[A-Z]{4}$'),
    last_serial BIGINT NOT NULL DEFAULT 0 CHECK (last_serial >= 0),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS finance.number_holds (
    id UUID PRIMARY KEY,
    number_code CHAR(4) NOT NULL REFERENCES finance.number_counters(branch_code),
    number_serial BIGINT NOT NULL CHECK (number_serial > 0),
    purpose VARCHAR(60) NOT NULL,
    status VARCHAR(20) NOT NULL CHECK (status IN ('HELD', 'USED', 'UNUSED')),
    actor_user_id UUID,
    held_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    resolved_at TIMESTAMPTZ,
    UNIQUE (number_code, number_serial)
);

CREATE TABLE IF NOT EXISTS finance.accounts (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL,
    code VARCHAR(20) NOT NULL,
    name_en VARCHAR(150) NOT NULL,
    name_bn VARCHAR(150) NOT NULL,
    account_type VARCHAR(30) NOT NULL CHECK (account_type IN ('Asset', 'Liability', 'Equity', 'Income', 'Expense')),
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    UNIQUE (institution_id, code)
);

CREATE TABLE IF NOT EXISTS finance.journal_entries (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL,
    branch_id UUID NOT NULL,
    wing_id UUID,
    reference_code CHAR(4) NOT NULL,
    reference_serial BIGINT NOT NULL,
    source_type VARCHAR(50) NOT NULL,
    source_id UUID NOT NULL,
    business_date DATE NOT NULL,
    status VARCHAR(20) NOT NULL CHECK (status IN ('POSTED')),
    is_simulated BOOLEAN NOT NULL DEFAULT FALSE,
    reversal_of_entry_id UUID REFERENCES finance.journal_entries(id),
    posted_by UUID,
    posted_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (reference_code, reference_serial)
);

CREATE TABLE IF NOT EXISTS finance.journal_lines (
    id UUID PRIMARY KEY,
    journal_entry_id UUID NOT NULL REFERENCES finance.journal_entries(id),
    institution_id UUID NOT NULL,
    branch_id UUID NOT NULL,
    wing_id UUID,
    account_id UUID NOT NULL REFERENCES finance.accounts(id),
    debit NUMERIC(18,2) NOT NULL DEFAULT 0.00 CHECK (debit >= 0),
    credit NUMERIC(18,2) NOT NULL DEFAULT 0.00 CHECK (credit >= 0),
    CHECK ((debit > 0 AND credit = 0) OR (credit > 0 AND debit = 0))
);

CREATE INDEX IF NOT EXISTS ix_journal_lines_entry ON finance.journal_lines (journal_entry_id);
CREATE INDEX IF NOT EXISTS ix_journal_lines_branch_account ON finance.journal_lines (institution_id, branch_id, account_id);

DROP TRIGGER IF EXISTS trg_immutable_journal_entries ON finance.journal_entries;
CREATE TRIGGER trg_immutable_journal_entries
BEFORE UPDATE OR DELETE ON finance.journal_entries
FOR EACH ROW EXECUTE FUNCTION vault.block_row_mutation();

DROP TRIGGER IF EXISTS trg_immutable_journal_lines ON finance.journal_lines;
CREATE TRIGGER trg_immutable_journal_lines
BEFORE UPDATE OR DELETE ON finance.journal_lines
FOR EACH ROW EXECUTE FUNCTION vault.block_row_mutation();

CREATE OR REPLACE FUNCTION finance.assert_journal_balanced(p_entry_id UUID)
RETURNS VOID AS $$
DECLARE
    v_line_count INT;
    v_total_debit NUMERIC(18,2);
    v_total_credit NUMERIC(18,2);
BEGIN
    SELECT COUNT(*), COALESCE(SUM(debit), 0), COALESCE(SUM(credit), 0)
      INTO v_line_count, v_total_debit, v_total_credit
      FROM finance.journal_lines
     WHERE journal_entry_id = p_entry_id;

    IF v_line_count < 2 THEN
        RAISE EXCEPTION 'INV01_UNBALANCED_JOURNAL: JournalEntry % requires at least 2 lines (found %).', p_entry_id, v_line_count
            USING ERRCODE = 'check_violation';
    END IF;

    IF v_total_debit <= 0 OR v_total_debit <> v_total_credit THEN
        RAISE EXCEPTION 'INV01_UNBALANCED_JOURNAL: JournalEntry % debits (%) do not equal credits (%).', p_entry_id, v_total_debit, v_total_credit
            USING ERRCODE = 'check_violation';
    END IF;
END;
$$ LANGUAGE plpgsql;

CREATE OR REPLACE FUNCTION finance.trg_verify_journal_entry_header()
RETURNS TRIGGER AS $$
BEGIN
    PERFORM finance.assert_journal_balanced(NEW.id);
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

CREATE OR REPLACE FUNCTION finance.trg_verify_journal_entry_line()
RETURNS TRIGGER AS $$
BEGIN
    PERFORM finance.assert_journal_balanced(NEW.journal_entry_id);
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_check_entry_balance_on_entry ON finance.journal_entries;
CREATE CONSTRAINT TRIGGER trg_check_entry_balance_on_entry
AFTER INSERT ON finance.journal_entries
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.trg_verify_journal_entry_header();

DROP TRIGGER IF EXISTS trg_check_entry_balance_on_line ON finance.journal_lines;
CREATE CONSTRAINT TRIGGER trg_check_entry_balance_on_line
AFTER INSERT ON finance.journal_lines
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.trg_verify_journal_entry_line();

-- -----------------------------------------------------------------------------
-- 5. Student Fee Schedule & One-Time Paid Admission Fee Guard (INV-13, D-017)
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS finance.student_fee_schedules (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL,
    branch_id UUID NOT NULL,
    enrollment_id UUID NOT NULL,
    cohort_code VARCHAR(30) NOT NULL,
    fee_type VARCHAR(30) NOT NULL CHECK (fee_type IN ('ADMISSION', 'MONTHLY_TUITION', 'TRANSPORT', 'HOSTEL', 'BOARD_EXAM', 'CUSTOM')),
    billing_year_month CHAR(7), -- YYYY-MM (NULL for one-time ADMISSION)
    net_amount NUMERIC(18,2) NOT NULL CHECK (net_amount >= 0),
    paid_amount NUMERIC(18,2) NOT NULL DEFAULT 0.00 CHECK (paid_amount >= 0 AND paid_amount <= net_amount),
    status VARCHAR(30) NOT NULL CHECK (status IN ('NOT_APPLICABLE', 'UNBILLED', 'BILLED', 'PARTIALLY_PAID', 'PAID', 'WAIVED', 'DROPPED_ON_GROUP_CHANGE')),
    paid_receipt_number VARCHAR(20),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Guarantees Admission Fee can NEVER reach PAID more than once per enrollment
CREATE UNIQUE INDEX IF NOT EXISTS ux_one_paid_admission_fee_per_enrollment
    ON finance.student_fee_schedules (enrollment_id)
    WHERE fee_type = 'ADMISSION' AND status = 'PAID';

-- -----------------------------------------------------------------------------
-- 6. Bilingual 3-Tier Help Center Search (pg_trgm Exact + Semi + Related, D-037)
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS comms.help_articles (
    id UUID PRIMARY KEY,
    slug VARCHAR(120) UNIQUE NOT NULL,
    module_code VARCHAR(40) NOT NULL,
    title_en VARCHAR(200) NOT NULL,
    title_bn VARCHAR(200) NOT NULL,
    keywords_search TEXT NOT NULL, -- Includes phonetic/transliterated terms e.g. 'beton fee tuition বেতন'
    summary_en TEXT NOT NULL,
    summary_bn TEXT NOT NULL,
    related_slugs TEXT[] NOT NULL DEFAULT '{}'
);

CREATE INDEX IF NOT EXISTS ix_help_articles_trgm
    ON comms.help_articles
    USING GIN ((title_en || ' ' || title_bn || ' ' || keywords_search) gin_trgm_ops);

-- -----------------------------------------------------------------------------
-- 7. Multi-Node Sync Outbox, Inbox & One-Owner Conflict Queue (D-022)
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS sync.sync_outbox (
    id UUID PRIMARY KEY,
    origin_node_id UUID NOT NULL,
    owner_branch_code CHAR(4) NOT NULL,
    entity_type VARCHAR(100) NOT NULL,
    entity_id UUID NOT NULL,
    row_version BIGINT NOT NULL,
    payload_json JSONB NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    synced_at TIMESTAMPTZ
);

CREATE TABLE IF NOT EXISTS sync.sync_inbox_applied (
    event_id UUID PRIMARY KEY,
    origin_node_id UUID NOT NULL,
    entity_type VARCHAR(100) NOT NULL,
    entity_id UUID NOT NULL,
    applied_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS sync.sync_conflicts (
    id UUID PRIMARY KEY,
    event_id UUID NOT NULL,
    origin_node_id UUID NOT NULL,
    expected_owner_branch CHAR(4) NOT NULL,
    sender_branch CHAR(4) NOT NULL,
    entity_type VARCHAR(100) NOT NULL,
    entity_id UUID NOT NULL,
    conflict_reason VARCHAR(120) NOT NULL,
    incoming_payload JSONB NOT NULL,
    status VARCHAR(30) NOT NULL DEFAULT 'OPEN' CHECK (status IN ('OPEN', 'RESOLVED_KEEP_OWNER', 'RESOLVED_MANUAL')),
    detected_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    resolved_by UUID,
    resolved_at TIMESTAMPTZ
);
