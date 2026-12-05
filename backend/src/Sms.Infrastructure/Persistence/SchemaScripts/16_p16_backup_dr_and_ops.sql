-- Phase P16: Backup, Disaster Recovery, NumberCounter Jump Verification & Retention Ops

CREATE TABLE IF NOT EXISTS core.backup_snapshots (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID REFERENCES core.branches(id),
    backup_scope VARCHAR(30) NOT NULL CHECK (backup_scope IN ('CentralFull', 'BranchLocal', 'CloudReplica')),
    storage_location VARCHAR(240) NOT NULL,
    cloud_sync_status VARCHAR(30) NOT NULL CHECK (cloud_sync_status IN ('LocalOnly', 'SyncedToCloud', 'CloudSyncPending', 'Failed')),
    encryption_algorithm VARCHAR(40) NOT NULL DEFAULT 'AES-256-GCM',
    payload_sha256_hex CHAR(64) NOT NULL,
    byte_size BIGINT NOT NULL CHECK (byte_size > 0),
    encrypted_manifest BYTEA NOT NULL,
    max_receipt_serial_before BIGINT NOT NULL DEFAULT 0,
    created_by_user_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS ix_backup_snapshots_inst_created
    ON core.backup_snapshots (institution_id, created_at DESC);

CREATE TABLE IF NOT EXISTS core.restore_drills (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    backup_snapshot_id UUID NOT NULL REFERENCES core.backup_snapshots(id),
    target_branch_code CHAR(4) NOT NULL,
    serial_before BIGINT NOT NULL,
    serial_after_jump BIGINT NOT NULL,
    counter_jump_delta INT NOT NULL CHECK (counter_jump_delta >= 1000),
    checksum_verified BOOLEAN NOT NULL,
    status VARCHAR(20) NOT NULL CHECK (status IN ('Passed', 'Failed')),
    notes TEXT,
    executed_by_user_id UUID NOT NULL,
    executed_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS core.ops_upgrade_drills (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    target_version VARCHAR(40) NOT NULL,
    central_upgraded_first BOOLEAN NOT NULL,
    schema_migrations_applied INT NOT NULL DEFAULT 0,
    status VARCHAR(40) NOT NULL CHECK (status IN ('Passed', 'BlockedCentralNotUpgraded')),
    executed_by_user_id UUID NOT NULL,
    executed_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
