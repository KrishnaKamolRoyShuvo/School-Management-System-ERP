-- =============================================================================
-- School Management System ERP — Phase P11.5 Basic Admin, Signed Licensing &
-- Anti-Privilege-Escalation Triggers DDL
-- Target Engine: PostgreSQL 16+
-- =============================================================================

CREATE TABLE IF NOT EXISTS core.license_entitlements (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL UNIQUE REFERENCES core.institutions(id),
    payload_json TEXT NOT NULL,
    signature_base64 TEXT NOT NULL,
    key_id VARCHAR(40) NOT NULL,
    installed_by_user_id UUID NOT NULL,
    installed_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS core.basic_admin_module_settings (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID REFERENCES core.branches(id),
    module_code VARCHAR(40) NOT NULL,
    is_enabled_by_admin BOOLEAN NOT NULL DEFAULT TRUE,
    settings_json JSONB NOT NULL DEFAULT '{}'::jsonb,
    updated_by_user_id UUID NOT NULL,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_basic_admin_module_settings_scope
    ON core.basic_admin_module_settings (
        institution_id,
        COALESCE(branch_id, '00000000-0000-0000-0000-000000000000'::uuid),
        module_code
    );

CREATE OR REPLACE FUNCTION security.enforce_no_superadmin_permission_leak()
RETURNS TRIGGER AS $$
DECLARE
    v_role_code VARCHAR(60);
BEGIN
    IF NEW.permission_code LIKE 'superadmin.%' THEN
        SELECT code INTO v_role_code
          FROM security.roles
         WHERE id = NEW.role_id;

        IF v_role_code IS DISTINCT FROM 'SUPER_ADMIN' THEN
            RAISE EXCEPTION 'SUPERADMIN_PERMISSION_LOCKED: Only SUPER_ADMIN role may hold superadmin.* permissions.'
                USING ERRCODE = 'check_violation';
        END IF;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_enforce_no_superadmin_permission_leak ON security.role_permissions;
CREATE TRIGGER trg_enforce_no_superadmin_permission_leak
BEFORE INSERT OR UPDATE ON security.role_permissions
FOR EACH ROW EXECUTE FUNCTION security.enforce_no_superadmin_permission_leak();
