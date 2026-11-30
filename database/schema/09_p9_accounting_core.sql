-- =============================================================================
-- School Management System ERP — Phase P9 Double-Entry Accounting & Cash Close
-- Target Engine: PostgreSQL 16+
-- Builds atop Stage-1 finance tables (number_counters, number_holds, accounts,
-- journal_entries, journal_lines) adding financial years, strict daily cash
-- closes, 2-approver deletion reversals, immutable deletion_archive, & expenses.
-- =============================================================================

CREATE TABLE IF NOT EXISTS finance.financial_years (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    code VARCHAR(20) NOT NULL,
    start_date DATE NOT NULL,
    end_date DATE NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Open' CHECK (status IN ('Open', 'Closed')),
    closed_by_user_id UUID,
    closed_at TIMESTAMPTZ,
    UNIQUE (institution_id, code),
    CHECK (end_date > start_date)
);

CREATE TABLE IF NOT EXISTS finance.cash_closes (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    business_date DATE NOT NULL,
    expected_cash_bdt NUMERIC(18,2) NOT NULL,
    counted_cash_bdt NUMERIC(18,2) NOT NULL,
    variance_bdt NUMERIC(18,2) NOT NULL,
    status VARCHAR(30) NOT NULL CHECK (status IN ('ClosedBalanced', 'ClosedWithMismatch')),
    notes TEXT,
    closed_by_user_id UUID NOT NULL,
    closed_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (branch_id, business_date)
);

CREATE TABLE IF NOT EXISTS finance.deletion_requests (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    journal_entry_id UUID NOT NULL REFERENCES finance.journal_entries(id),
    reason TEXT NOT NULL,
    requested_by_user_id UUID NOT NULL,
    first_approver_user_id UUID,
    first_approved_at TIMESTAMPTZ,
    second_approver_user_id UUID,
    second_approved_at TIMESTAMPTZ,
    reversal_journal_entry_id UUID REFERENCES finance.journal_entries(id),
    status VARCHAR(30) NOT NULL DEFAULT 'PendingFirstApproval'
        CHECK (status IN ('PendingFirstApproval', 'PendingSecondApproval', 'Executed', 'Rejected')),
    requested_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (journal_entry_id)
);

CREATE TABLE IF NOT EXISTS finance.deletion_archive (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    original_journal_entry_id UUID NOT NULL,
    reversal_journal_entry_id UUID NOT NULL,
    reason TEXT NOT NULL,
    requested_by_user_id UUID NOT NULL,
    first_approver_user_id UUID NOT NULL,
    second_approver_user_id UUID NOT NULL,
    snapshot_json JSONB NOT NULL,
    archived_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

DROP TRIGGER IF EXISTS trg_immutable_deletion_archive ON finance.deletion_archive;
CREATE TRIGGER trg_immutable_deletion_archive
BEFORE UPDATE OR DELETE ON finance.deletion_archive
FOR EACH ROW EXECUTE FUNCTION vault.block_row_mutation();

CREATE TABLE IF NOT EXISTS finance.expense_vouchers (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    expense_account_id UUID NOT NULL REFERENCES finance.accounts(id),
    payment_account_id UUID NOT NULL REFERENCES finance.accounts(id),
    amount_bdt NUMERIC(18,2) NOT NULL CHECK (amount_bdt > 0),
    description TEXT NOT NULL,
    business_date DATE NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Pending' CHECK (status IN ('Pending', 'Approved', 'Rejected')),
    requested_by_user_id UUID NOT NULL,
    approved_by_user_id UUID,
    posted_journal_entry_id UUID REFERENCES finance.journal_entries(id),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    approved_at TIMESTAMPTZ
);
