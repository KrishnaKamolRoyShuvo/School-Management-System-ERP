-- =============================================================================
-- School Management System ERP — Phase P2 Foundation, Security & Super Admin DDL
-- Target Engine: PostgreSQL 16+
-- =============================================================================

-- Ensure P1 base tables exist before extending
ALTER TABLE core.institutions
    ADD COLUMN IF NOT EXISTS is_live_production BOOLEAN NOT NULL DEFAULT FALSE,
    ADD COLUMN IF NOT EXISTS quiet_hours_rule VARCHAR(40) NOT NULL DEFAULT 'OneHourBeforeEarliestShift',
    ADD COLUMN IF NOT EXISTS earliest_shift_start TIME NOT NULL DEFAULT '07:30:00';

CREATE TABLE IF NOT EXISTS core.feature_flags (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID REFERENCES core.branches(id),
    feature_code VARCHAR(100) NOT NULL,
    module_code VARCHAR(40) NOT NULL,
    is_enabled BOOLEAN NOT NULL DEFAULT TRUE,
    parameters_json JSONB NOT NULL DEFAULT '{}'::jsonb,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_by UUID
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_feature_flags_scope
    ON core.feature_flags (institution_id, COALESCE(branch_id, '00000000-0000-0000-0000-000000000000'::uuid), feature_code);

CREATE TABLE IF NOT EXISTS core.approval_rules (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    action_code VARCHAR(100) NOT NULL,
    approval_mode VARCHAR(40) NOT NULL CHECK (approval_mode IN ('SingleAuthorized', 'AlwaysTwoPerson', 'TwoPersonAboveThreshold')),
    threshold_amount_bdt NUMERIC(18,2),
    allowed_approver_roles TEXT[] NOT NULL DEFAULT '{}',
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, action_code)
);

CREATE TABLE IF NOT EXISTS core.integration_configs (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    provider_category VARCHAR(40) NOT NULL CHECK (provider_category IN ('SMS', 'PAYMENT', 'PAYOUT', 'EMAIL', 'STORAGE', 'BIOMETRIC')),
    provider_name VARCHAR(80) NOT NULL,
    is_simulated BOOLEAN NOT NULL DEFAULT TRUE,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    encrypted_credentials BYTEA NOT NULL,
    non_secret_config_json JSONB NOT NULL DEFAULT '{}'::jsonb,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, provider_category)
);

-- -----------------------------------------------------------------------------
-- Security: Users, 2FA, RBAC, Unified Web/Mobile Sessions & Maker-Checker
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS security.user_accounts (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    username VARCHAR(100) NOT NULL,
    email VARCHAR(180) NOT NULL,
    phone_e164 VARCHAR(25) NOT NULL,
    full_name_en VARCHAR(150) NOT NULL,
    full_name_bn VARCHAR(150) NOT NULL,
    password_hash TEXT NOT NULL,
    vault_passphrase_hash TEXT,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    force_password_change BOOLEAN NOT NULL DEFAULT FALSE,
    two_factor_enabled BOOLEAN NOT NULL DEFAULT TRUE,
    two_factor_channel VARCHAR(30) NOT NULL DEFAULT 'AuthenticatorTotp' CHECK (two_factor_channel IN ('AuthenticatorTotp', 'SmsAndTotp', 'EmailAndTotp')),
    totp_secret_encrypted BYTEA,
    failed_login_attempts INT NOT NULL DEFAULT 0,
    lockout_until TIMESTAMPTZ,
    last_login_at TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, username),
    UNIQUE (institution_id, email)
);

CREATE TABLE IF NOT EXISTS security.roles (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    code VARCHAR(60) NOT NULL,
    name_en VARCHAR(100) NOT NULL,
    name_bn VARCHAR(100) NOT NULL,
    is_system_role BOOLEAN NOT NULL DEFAULT TRUE,
    UNIQUE (institution_id, code)
);

CREATE TABLE IF NOT EXISTS security.role_permissions (
    role_id UUID NOT NULL REFERENCES security.roles(id) ON DELETE CASCADE,
    permission_code VARCHAR(120) NOT NULL,
    PRIMARY KEY (role_id, permission_code)
);

CREATE TABLE IF NOT EXISTS security.user_roles (
    user_id UUID NOT NULL REFERENCES security.user_accounts(id) ON DELETE CASCADE,
    role_id UUID NOT NULL REFERENCES security.roles(id) ON DELETE CASCADE,
    PRIMARY KEY (user_id, role_id)
);

CREATE TABLE IF NOT EXISTS security.user_branch_scopes (
    user_id UUID NOT NULL REFERENCES security.user_accounts(id) ON DELETE CASCADE,
    branch_id UUID NOT NULL REFERENCES core.branches(id) ON DELETE CASCADE,
    PRIMARY KEY (user_id, branch_id)
);

CREATE TABLE IF NOT EXISTS security.user_sessions (
    id UUID PRIMARY KEY,
    family_id UUID NOT NULL,
    institution_id UUID NOT NULL,
    user_id UUID NOT NULL REFERENCES security.user_accounts(id) ON DELETE CASCADE,
    client_type VARCHAR(20) NOT NULL CHECK (client_type IN ('WebCookie', 'MobileJwt')),
    token_hash CHAR(64) NOT NULL UNIQUE,
    is_2fa_verified BOOLEAN NOT NULL DEFAULT FALSE,
    vault_unlocked_until TIMESTAMPTZ,
    ip_blind_hash CHAR(64),
    expires_at TIMESTAMPTZ NOT NULL,
    consumed_at TIMESTAMPTZ,
    revoked_at TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS ix_user_sessions_user_active
    ON security.user_sessions (user_id, expires_at)
    WHERE revoked_at IS NULL;

CREATE TABLE IF NOT EXISTS security.approval_requests (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL,
    branch_id UUID,
    action_code VARCHAR(100) NOT NULL,
    entity_type VARCHAR(80) NOT NULL,
    entity_id UUID NOT NULL,
    amount_bdt NUMERIC(18,2),
    maker_user_id UUID NOT NULL REFERENCES security.user_accounts(id),
    maker_reason TEXT NOT NULL,
    checker_user_id UUID REFERENCES security.user_accounts(id),
    checker_note TEXT,
    status VARCHAR(30) NOT NULL CHECK (status IN ('Pending', 'Approved', 'Rejected')),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    resolved_at TIMESTAMPTZ,
    CHECK (checker_user_id IS NULL OR checker_user_id <> maker_user_id)
);

CREATE TABLE IF NOT EXISTS comms.user_onboarding_states (
    user_id UUID PRIMARY KEY REFERENCES security.user_accounts(id) ON DELETE CASCADE,
    has_completed_tour BOOLEAN NOT NULL DEFAULT FALSE,
    completed_at TIMESTAMPTZ
);
