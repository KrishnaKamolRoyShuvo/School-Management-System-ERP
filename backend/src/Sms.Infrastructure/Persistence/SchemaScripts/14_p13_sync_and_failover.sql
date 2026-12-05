-- =============================================================================
-- School Management System ERP — Phase P13 Multi-Node Sync, Failover &
-- 7-Day Offline Lock DDL
-- Target Engine: PostgreSQL 16+
-- =============================================================================

CREATE TABLE IF NOT EXISTS sync.branch_nodes (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    branch_code CHAR(4) NOT NULL,
    node_name VARCHAR(120) NOT NULL,
    api_key_hash CHAR(64) NOT NULL UNIQUE,
    hmac_secret_encrypted BYTEA NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Active' CHECK (status IN ('Active', 'Revoked')),
    revoked_reason TEXT,
    revoked_by_user_id UUID,
    revoked_at TIMESTAMPTZ,
    last_heartbeat_at TIMESTAMPTZ,
    last_clock_drift_seconds INT NOT NULL DEFAULT 0,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS sync.cross_branch_transfer_handshakes (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    student_id UUID NOT NULL REFERENCES people.students(id),
    from_branch_id UUID NOT NULL REFERENCES core.branches(id),
    to_branch_id UUID NOT NULL REFERENCES core.branches(id),
    target_section_id UUID NOT NULL REFERENCES academics.sections(id),
    source_enrollment_id UUID NOT NULL REFERENCES academics.enrollments(id),
    reason TEXT NOT NULL,
    status VARCHAR(30) NOT NULL DEFAULT 'PendingCentralSync' CHECK (status IN ('PendingCentralSync', 'Completed', 'Cancelled')),
    initiated_by_user_id UUID NOT NULL,
    completed_by_user_id UUID,
    target_enrollment_id UUID REFERENCES academics.enrollments(id),
    initiated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    completed_at TIMESTAMPTZ
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_open_cross_branch_transfer_per_student
    ON sync.cross_branch_transfer_handshakes (student_id)
    WHERE status = 'PendingCentralSync';

CREATE TABLE IF NOT EXISTS sync.failover_drills (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    old_primary_node VARCHAR(80) NOT NULL,
    promoted_standby_node VARCHAR(80) NOT NULL,
    witness_quorum_ok BOOLEAN NOT NULL,
    old_primary_fenced BOOLEAN NOT NULL,
    rpo_zero_verified BOOLEAN NOT NULL,
    reconciled_serial BIGINT NOT NULL DEFAULT 0,
    outcome VARCHAR(30) NOT NULL CHECK (outcome IN ('Passed', 'Failed')),
    recorded_by_user_id UUID NOT NULL,
    executed_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
