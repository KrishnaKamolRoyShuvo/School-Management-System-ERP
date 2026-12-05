-- =============================================================================
-- School Management System ERP — Phase P6 Student & Staff Attendance DDL
-- Target Engine: PostgreSQL 16+
-- Enforces: Daily & SubjectWise unique attendance sessions, preserved
-- original_status on Maker-Checker corrections, and unique staff daily logs.
-- =============================================================================

CREATE TABLE IF NOT EXISTS attendance.student_attendance_sessions (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    academic_session_id UUID NOT NULL REFERENCES academics.academic_sessions(id),
    section_id UUID NOT NULL REFERENCES academics.sections(id),
    subject_id UUID REFERENCES academics.subjects(id),
    attendance_date DATE NOT NULL,
    mode VARCHAR(20) NOT NULL CHECK (mode IN ('Daily', 'SubjectWise')),
    taken_by_user_id UUID NOT NULL,
    is_offline_lan_entry BOOLEAN NOT NULL DEFAULT FALSE,
    origin_node_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_att_session_daily
    ON attendance.student_attendance_sessions (section_id, attendance_date)
    WHERE mode = 'Daily';

CREATE UNIQUE INDEX IF NOT EXISTS ux_att_session_subject
    ON attendance.student_attendance_sessions (section_id, subject_id, attendance_date)
    WHERE mode = 'SubjectWise' AND subject_id IS NOT NULL;

CREATE TABLE IF NOT EXISTS attendance.student_attendance_records (
    id UUID PRIMARY KEY,
    session_id UUID NOT NULL REFERENCES attendance.student_attendance_sessions(id) ON DELETE CASCADE,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    student_id UUID NOT NULL REFERENCES people.students(id),
    status VARCHAR(20) NOT NULL CHECK (status IN ('Present', 'Absent', 'Late', 'Excused')),
    original_status VARCHAR(20) NOT NULL CHECK (original_status IN ('Present', 'Absent', 'Late', 'Excused')),
    remarks TEXT,
    absence_job_id UUID,
    marked_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (session_id, student_id)
);

CREATE INDEX IF NOT EXISTS ix_att_records_student
    ON attendance.student_attendance_records (student_id, institution_id);

CREATE TABLE IF NOT EXISTS attendance.correction_requests (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    attendance_record_id UUID NOT NULL REFERENCES attendance.student_attendance_records(id),
    student_id UUID NOT NULL REFERENCES people.students(id),
    original_status VARCHAR(20) NOT NULL,
    requested_status VARCHAR(20) NOT NULL CHECK (requested_status IN ('Present', 'Absent', 'Late', 'Excused')),
    reason TEXT NOT NULL,
    requested_by_user_id UUID NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Pending' CHECK (status IN ('Pending', 'Approved', 'Rejected')),
    reviewed_by_user_id UUID,
    review_note TEXT,
    requested_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    reviewed_at TIMESTAMPTZ
);

CREATE TABLE IF NOT EXISTS attendance.staff_attendance_records (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    employee_id UUID NOT NULL REFERENCES people.employees(id),
    attendance_date DATE NOT NULL,
    status VARCHAR(20) NOT NULL CHECK (status IN ('Present', 'Absent', 'Late', 'HalfDay', 'OnLeave')),
    check_in_utc TIMESTAMPTZ,
    check_out_utc TIMESTAMPTZ,
    remarks TEXT,
    recorded_by_user_id UUID NOT NULL,
    origin_node_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (employee_id, attendance_date)
);
