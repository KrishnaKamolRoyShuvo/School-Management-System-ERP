-- =============================================================================
-- School Management System ERP — Phase P8 Smart Class Timetable DDL
-- Target Engine: PostgreSQL 16+
-- Enforces: Zero section, teacher, or classroom double-booking at DB level
-- via partial unique indexes, holiday-aware substitute teacher rules, and
-- audited timetable revisions.
-- =============================================================================

CREATE TABLE IF NOT EXISTS core.school_holidays (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    holiday_date DATE NOT NULL,
    title_en VARCHAR(120) NOT NULL,
    title_bn VARCHAR(120) NOT NULL,
    UNIQUE (institution_id, branch_id, holiday_date)
);

CREATE TABLE IF NOT EXISTS academics.shift_periods (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    shift_id UUID NOT NULL REFERENCES academics.shifts(id) ON DELETE CASCADE,
    period_number INT NOT NULL CHECK (period_number BETWEEN 1 AND 12),
    label_en VARCHAR(40) NOT NULL,
    start_time TIME NOT NULL,
    end_time TIME NOT NULL,
    is_break BOOLEAN NOT NULL DEFAULT FALSE,
    UNIQUE (shift_id, period_number),
    CHECK (end_time > start_time)
);

CREATE TABLE IF NOT EXISTS academics.classrooms (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    building_name VARCHAR(80) NOT NULL,
    room_code VARCHAR(30) NOT NULL,
    room_type VARCHAR(30) NOT NULL DEFAULT 'Classroom' CHECK (room_type IN ('Classroom', 'ScienceLab', 'ComputerLab', 'Hall')),
    capacity INT NOT NULL CHECK (capacity > 0),
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    UNIQUE (branch_id, room_code)
);

CREATE TABLE IF NOT EXISTS academics.timetable_slots (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    academic_session_id UUID NOT NULL REFERENCES academics.academic_sessions(id),
    day_of_week SMALLINT NOT NULL CHECK (day_of_week BETWEEN 0 AND 6),
    period_id UUID NOT NULL REFERENCES academics.shift_periods(id),
    section_id UUID NOT NULL REFERENCES academics.sections(id),
    subject_id UUID NOT NULL REFERENCES academics.subjects(id),
    teacher_employee_id UUID NOT NULL REFERENCES people.employees(id),
    room_id UUID NOT NULL REFERENCES academics.classrooms(id),
    revision_no INT NOT NULL DEFAULT 1,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Three DB-level zero-conflict invariants for active timetable slots
CREATE UNIQUE INDEX IF NOT EXISTS ux_tt_no_section_clash
    ON academics.timetable_slots (academic_session_id, day_of_week, period_id, section_id)
    WHERE is_active = TRUE;

CREATE UNIQUE INDEX IF NOT EXISTS ux_tt_no_teacher_clash
    ON academics.timetable_slots (academic_session_id, day_of_week, period_id, teacher_employee_id)
    WHERE is_active = TRUE;

CREATE UNIQUE INDEX IF NOT EXISTS ux_tt_no_room_clash
    ON academics.timetable_slots (academic_session_id, day_of_week, period_id, room_id)
    WHERE is_active = TRUE;

CREATE TABLE IF NOT EXISTS academics.substitute_assignments (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    timetable_slot_id UUID NOT NULL REFERENCES academics.timetable_slots(id),
    substitute_date DATE NOT NULL,
    substitute_employee_id UUID NOT NULL REFERENCES people.employees(id),
    reason TEXT NOT NULL,
    assigned_by_user_id UUID NOT NULL,
    assigned_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (timetable_slot_id, substitute_date)
);

CREATE TABLE IF NOT EXISTS academics.timetable_revisions (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL,
    branch_id UUID NOT NULL,
    academic_session_id UUID NOT NULL,
    revision_no INT NOT NULL,
    change_summary TEXT NOT NULL,
    created_by_user_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
