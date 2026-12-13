-- =============================================================================
-- School Management System ERP — Phase P18 Real-School Operations DDL
-- Target Engine: PostgreSQL 16+
-- Adds: Homework & Submissions, Lesson Plans, Student Behavior Remarks,
-- Student Leave Applications, Zero-Leak Direct Messages, Visitor Gate Passes,
-- Fee Discounts/Late Fines/Aging/Reminders, Salary Revisions & Staff Loans.
-- =============================================================================

CREATE TABLE IF NOT EXISTS academics.homework_assignments (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    section_id UUID NOT NULL REFERENCES academics.sections(id),
    subject_id UUID REFERENCES academics.subjects(id),
    title_en VARCHAR(180) NOT NULL,
    title_bn VARCHAR(180) NOT NULL,
    instructions TEXT NOT NULL,
    due_date DATE NOT NULL,
    created_by_user_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS ix_homework_assignments_section_due
    ON academics.homework_assignments (institution_id, section_id, due_date DESC);

CREATE TABLE IF NOT EXISTS academics.homework_submissions (
    id UUID PRIMARY KEY,
    assignment_id UUID NOT NULL REFERENCES academics.homework_assignments(id) ON DELETE CASCADE,
    student_id UUID NOT NULL REFERENCES people.students(id) ON DELETE CASCADE,
    status VARCHAR(20) NOT NULL DEFAULT 'Submitted' CHECK (status IN ('Pending', 'Submitted', 'Reviewed')),
    submission_note TEXT,
    submitted_by_user_id UUID NOT NULL,
    submitted_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (assignment_id, student_id)
);

CREATE TABLE IF NOT EXISTS academics.lesson_plans (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    section_id UUID NOT NULL REFERENCES academics.sections(id),
    subject_id UUID REFERENCES academics.subjects(id),
    topic_title VARCHAR(180) NOT NULL,
    planned_date DATE NOT NULL,
    completion_percent INT NOT NULL DEFAULT 0 CHECK (completion_percent >= 0 AND completion_percent <= 100),
    notes TEXT,
    created_by_user_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS academics.student_behavior_remarks (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    student_id UUID NOT NULL REFERENCES people.students(id) ON DELETE CASCADE,
    category VARCHAR(20) NOT NULL CHECK (category IN ('Merit', 'Guidance', 'Disciplinary')),
    remark_text TEXT NOT NULL,
    recorded_by_user_id UUID NOT NULL,
    recorded_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS attendance.student_leave_applications (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    student_id UUID NOT NULL REFERENCES people.students(id) ON DELETE CASCADE,
    from_date DATE NOT NULL,
    to_date DATE NOT NULL CHECK (to_date >= from_date),
    reason TEXT NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Pending' CHECK (status IN ('Pending', 'Approved', 'Rejected')),
    submitted_by_user_id UUID NOT NULL,
    reviewed_by_user_id UUID,
    reviewed_at TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS comms.direct_messages (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    student_id UUID NOT NULL REFERENCES people.students(id) ON DELETE CASCADE,
    sender_user_id UUID NOT NULL,
    sender_role VARCHAR(40) NOT NULL,
    sender_name VARCHAR(140) NOT NULL,
    message_body TEXT NOT NULL,
    sent_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS ix_direct_messages_student
    ON comms.direct_messages (institution_id, student_id, sent_at DESC);

CREATE TABLE IF NOT EXISTS core.visitor_gate_passes (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    pass_code VARCHAR(30) NOT NULL UNIQUE,
    visitor_name VARCHAR(140) NOT NULL,
    purpose VARCHAR(200) NOT NULL,
    host_name VARCHAR(140) NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'CheckedIn' CHECK (status IN ('CheckedIn', 'CheckedOut')),
    checked_in_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    checked_out_at TIMESTAMPTZ,
    logged_by_user_id UUID NOT NULL
);

ALTER TABLE finance.student_fee_schedules
    ADD COLUMN IF NOT EXISTS discount_amount_bdt NUMERIC(18,2) NOT NULL DEFAULT 0 CHECK (discount_amount_bdt >= 0),
    ADD COLUMN IF NOT EXISTS late_fine_bdt NUMERIC(18,2) NOT NULL DEFAULT 0 CHECK (late_fine_bdt >= 0),
    ADD COLUMN IF NOT EXISTS discount_reason VARCHAR(120),
    ADD COLUMN IF NOT EXISTS due_date DATE,
    ADD COLUMN IF NOT EXISTS reminder_sent_at TIMESTAMPTZ;

CREATE TABLE IF NOT EXISTS hr.salary_revisions (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    employee_id UUID NOT NULL REFERENCES people.employees(id) ON DELETE CASCADE,
    previous_basic_bdt NUMERIC(14,2) NOT NULL CHECK (previous_basic_bdt >= 0),
    new_basic_bdt NUMERIC(14,2) NOT NULL CHECK (new_basic_bdt >= 0),
    reason VARCHAR(160) NOT NULL,
    revised_by_user_id UUID NOT NULL,
    revised_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS hr.staff_loans (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    employee_id UUID NOT NULL REFERENCES people.employees(id) ON DELETE CASCADE,
    principal_bdt NUMERIC(14,2) NOT NULL CHECK (principal_bdt > 0),
    monthly_installment_bdt NUMERIC(14,2) NOT NULL CHECK (monthly_installment_bdt > 0),
    remaining_balance_bdt NUMERIC(14,2) NOT NULL CHECK (remaining_balance_bdt >= 0 AND remaining_balance_bdt <= principal_bdt),
    reason VARCHAR(160) NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Active' CHECK (status IN ('Active', 'Settled')),
    created_by_user_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
