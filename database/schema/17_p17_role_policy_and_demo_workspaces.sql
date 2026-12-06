-- =============================================================================
-- School Management System ERP — Phase 17: Role Feature Policy Locks & Demo Workspaces
-- Supports:
--   1. Isolated per-visitor demo institutions (core.demo_workspaces)
--   2. Per-role granular feature toggles (security.role_feature_policies)
--   3. ECDSA-signed policy lock state (security.signed_policy_locks)
-- =============================================================================

CREATE TABLE IF NOT EXISTS core.demo_workspaces (
    id UUID PRIMARY KEY,
    workspace_code VARCHAR(16) NOT NULL UNIQUE,
    institution_id UUID NOT NULL UNIQUE REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    branch_code CHAR(4) NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    last_accessed_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS ix_demo_workspaces_code
    ON core.demo_workspaces (workspace_code);

CREATE TABLE IF NOT EXISTS security.role_feature_policies (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    role_code VARCHAR(60) NOT NULL,
    feature_code VARCHAR(120) NOT NULL,
    is_enabled BOOLEAN NOT NULL DEFAULT TRUE,
    updated_by_user_id UUID,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, role_code, feature_code)
);

CREATE INDEX IF NOT EXISTS ix_role_feature_policies_inst_role
    ON security.role_feature_policies (institution_id, role_code);

CREATE TABLE IF NOT EXISTS security.signed_policy_locks (
    institution_id UUID PRIMARY KEY REFERENCES core.institutions(id),
    is_locked BOOLEAN NOT NULL DEFAULT FALSE,
    policy_payload_json TEXT NOT NULL,
    signature_base64 TEXT NOT NULL,
    key_id VARCHAR(80) NOT NULL,
    locked_by_user_id UUID,
    locked_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
