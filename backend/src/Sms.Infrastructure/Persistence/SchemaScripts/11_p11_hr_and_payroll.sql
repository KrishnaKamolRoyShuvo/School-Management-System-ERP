-- =============================================================================
-- School Management System ERP — Phase P11 HR, Leave & PIN-Protected Payroll DDL
-- Target Engine: PostgreSQL 16+
-- Enforces: Encrypted payout details, leave balance invariants, immutable
-- approved payroll items (DB trigger), INV-09 single salary payment per item,
-- INV-10 single incentive payout (DB trigger), 2-approver bulk pay check.
-- =============================================================================

CREATE TABLE IF NOT EXISTS hr.employment_contracts (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    employee_id UUID NOT NULL REFERENCES people.employees(id) ON DELETE CASCADE,
    effective_from DATE NOT NULL,
    effective_to DATE,
    basic_salary_bdt NUMERIC(14,2) NOT NULL CHECK (basic_salary_bdt >= 0),
    mpo_share_bdt NUMERIC(14,2) NOT NULL DEFAULT 0 CHECK (mpo_share_bdt >= 0),
    institutional_share_bdt NUMERIC(14,2) NOT NULL DEFAULT 0 CHECK (institutional_share_bdt >= 0),
    house_rent_bdt NUMERIC(14,2) NOT NULL DEFAULT 0 CHECK (house_rent_bdt >= 0),
    medical_allowance_bdt NUMERIC(14,2) NOT NULL DEFAULT 0 CHECK (medical_allowance_bdt >= 0),
    provident_fund_bdt NUMERIC(14,2) NOT NULL DEFAULT 0 CHECK (provident_fund_bdt >= 0),
    loan_installment_bdt NUMERIC(14,2) NOT NULL DEFAULT 0 CHECK (loan_installment_bdt >= 0),
    default_payout_method VARCHAR(20) NOT NULL CHECK (default_payout_method IN ('CASH', 'DIGITAL')),
    payout_channel VARCHAR(30) NOT NULL DEFAULT 'CASH' CHECK (payout_channel IN ('CASH', 'BEFTN', 'BKASH', 'NAGAD')),
    payout_account_encrypted BYTEA,
    payout_account_blind_hash CHAR(64),
    payout_account_masked VARCHAR(40),
    status VARCHAR(20) NOT NULL DEFAULT 'Active' CHECK (status IN ('Active', 'Superseded', 'Terminated')),
    created_by_user_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS hr.leave_types (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    code VARCHAR(30) NOT NULL,
    name_en VARCHAR(100) NOT NULL,
    name_bn VARCHAR(100) NOT NULL,
    annual_quota_days INT NOT NULL CHECK (annual_quota_days > 0),
    is_paid BOOLEAN NOT NULL DEFAULT TRUE,
    UNIQUE (institution_id, code)
);

CREATE TABLE IF NOT EXISTS hr.leave_balances (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    employee_id UUID NOT NULL REFERENCES people.employees(id) ON DELETE CASCADE,
    leave_type_id UUID NOT NULL REFERENCES hr.leave_types(id) ON DELETE CASCADE,
    year_number INT NOT NULL,
    allocated_days NUMERIC(5,2) NOT NULL CHECK (allocated_days >= 0),
    used_days NUMERIC(5,2) NOT NULL DEFAULT 0 CHECK (used_days >= 0 AND used_days <= allocated_days),
    UNIQUE (employee_id, leave_type_id, year_number)
);

CREATE TABLE IF NOT EXISTS hr.leave_requests (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    employee_id UUID NOT NULL REFERENCES people.employees(id) ON DELETE CASCADE,
    leave_type_id UUID NOT NULL REFERENCES hr.leave_types(id),
    from_date DATE NOT NULL,
    to_date DATE NOT NULL CHECK (to_date >= from_date),
    total_days NUMERIC(5,2) NOT NULL CHECK (total_days > 0),
    reason TEXT NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Pending' CHECK (status IN ('Pending', 'Approved', 'Rejected')),
    approved_by_user_id UUID,
    approved_at TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS hr.employee_payout_pins (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    employee_id UUID NOT NULL UNIQUE REFERENCES people.employees(id) ON DELETE CASCADE,
    pin_hash TEXT NOT NULL,
    failed_attempts INT NOT NULL DEFAULT 0 CHECK (failed_attempts >= 0),
    max_attempts INT NOT NULL DEFAULT 5 CHECK (max_attempts > 0),
    is_locked BOOLEAN NOT NULL DEFAULT FALSE,
    locked_at TIMESTAMPTZ,
    reset_by_user_id UUID,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS hr.payroll_runs (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    payroll_year INT NOT NULL,
    payroll_month INT NOT NULL CHECK (payroll_month BETWEEN 1 AND 12),
    status VARCHAR(20) NOT NULL DEFAULT 'Draft' CHECK (status IN ('Draft', 'Approved', 'Paying', 'Paid')),
    created_by_user_id UUID NOT NULL,
    approved_by_user_id UUID,
    approved_at TIMESTAMPTZ,
    bulk_requested_by_user_id UUID,
    bulk_requested_at TIMESTAMPTZ,
    bulk_approved_by_user_id UUID,
    bulk_approved_at TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (branch_id, payroll_year, payroll_month),
    CHECK (bulk_approved_by_user_id IS NULL OR bulk_approved_by_user_id <> bulk_requested_by_user_id)
);

CREATE TABLE IF NOT EXISTS hr.payroll_items (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    payroll_run_id UUID NOT NULL REFERENCES hr.payroll_runs(id) ON DELETE CASCADE,
    employee_id UUID NOT NULL REFERENCES people.employees(id),
    contract_id UUID NOT NULL REFERENCES hr.employment_contracts(id),
    worked_days INT NOT NULL CHECK (worked_days > 0),
    total_month_days INT NOT NULL CHECK (total_month_days BETWEEN 28 AND 31),
    fixed_salary_bdt NUMERIC(14,2) NOT NULL CHECK (fixed_salary_bdt >= 0),
    mpo_share_bdt NUMERIC(14,2) NOT NULL DEFAULT 0,
    institutional_share_bdt NUMERIC(14,2) NOT NULL DEFAULT 0,
    allowances_bdt NUMERIC(14,2) NOT NULL DEFAULT 0,
    deductions_bdt NUMERIC(14,2) NOT NULL DEFAULT 0,
    incentives_total_bdt NUMERIC(14,2) NOT NULL DEFAULT 0,
    net_payable_bdt NUMERIC(14,2) NOT NULL CHECK (net_payable_bdt >= 0),
    payout_method VARCHAR(20) NOT NULL CHECK (payout_method IN ('CASH', 'DIGITAL')),
    status VARCHAR(20) NOT NULL DEFAULT 'Pending' CHECK (status IN ('Pending', 'Paid')),
    UNIQUE (payroll_run_id, employee_id)
);

CREATE OR REPLACE FUNCTION hr.prevent_approved_payroll_item_recalc()
RETURNS TRIGGER AS $$
DECLARE
    v_run_status VARCHAR(20);
BEGIN
    SELECT status INTO v_run_status
      FROM hr.payroll_runs
     WHERE id = OLD.payroll_run_id;

    IF v_run_status <> 'Draft' AND (
        NEW.fixed_salary_bdt <> OLD.fixed_salary_bdt OR
        NEW.allowances_bdt <> OLD.allowances_bdt OR
        NEW.deductions_bdt <> OLD.deductions_bdt OR
        NEW.worked_days <> OLD.worked_days
    ) THEN
        RAISE EXCEPTION 'APPROVED_PAYROLL_IMMUTABLE: Approved payroll items cannot be silently recalculated.'
            USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_prevent_approved_payroll_item_recalc ON hr.payroll_items;
CREATE TRIGGER trg_prevent_approved_payroll_item_recalc
BEFORE UPDATE ON hr.payroll_items
FOR EACH ROW EXECUTE FUNCTION hr.prevent_approved_payroll_item_recalc();

CREATE TABLE IF NOT EXISTS hr.employee_incentives (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    employee_id UUID NOT NULL REFERENCES people.employees(id) ON DELETE CASCADE,
    incentive_type VARCHAR(50) NOT NULL,
    description TEXT NOT NULL,
    amount_bdt NUMERIC(14,2) NOT NULL CHECK (amount_bdt > 0),
    status VARCHAR(20) NOT NULL DEFAULT 'Pending' CHECK (status IN ('Pending', 'Included', 'Paid')),
    payroll_item_id UUID REFERENCES hr.payroll_items(id),
    created_by_user_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    paid_at TIMESTAMPTZ
);

CREATE OR REPLACE FUNCTION hr.prevent_incentive_double_pay()
RETURNS TRIGGER AS $$
BEGIN
    IF OLD.status = 'Paid' THEN
        RAISE EXCEPTION 'INCENTIVE_ALREADY_PAID: INV-10 prevents modifying or re-paying a Paid incentive.'
            USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_prevent_incentive_double_pay ON hr.employee_incentives;
CREATE TRIGGER trg_prevent_incentive_double_pay
BEFORE UPDATE ON hr.employee_incentives
FOR EACH ROW EXECUTE FUNCTION hr.prevent_incentive_double_pay();

CREATE TABLE IF NOT EXISTS hr.salary_payments (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    payroll_item_id UUID NOT NULL UNIQUE REFERENCES hr.payroll_items(id),
    employee_id UUID NOT NULL REFERENCES people.employees(id),
    payment_method VARCHAR(20) NOT NULL CHECK (payment_method IN ('CASH', 'DIGITAL')),
    provider_code VARCHAR(40) NOT NULL,
    provider_reference VARCHAR(120) NOT NULL,
    fixed_and_allowances_bdt NUMERIC(14,2) NOT NULL,
    incentives_bdt NUMERIC(14,2) NOT NULL,
    deductions_bdt NUMERIC(14,2) NOT NULL,
    net_paid_bdt NUMERIC(14,2) NOT NULL CHECK (net_paid_bdt >= 0),
    voucher_number VARCHAR(40) NOT NULL UNIQUE,
    journal_entry_id UUID NOT NULL REFERENCES finance.journal_entries(id),
    number_hold_id UUID REFERENCES finance.number_holds(id),
    pin_verified BOOLEAN NOT NULL DEFAULT FALSE,
    is_simulated BOOLEAN NOT NULL DEFAULT FALSE,
    idempotency_key VARCHAR(120) UNIQUE,
    paid_by_user_id UUID NOT NULL,
    paid_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
