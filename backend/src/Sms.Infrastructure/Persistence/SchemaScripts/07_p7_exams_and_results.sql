-- =============================================================================
-- School Management System ERP — Phase P7 Exams, Routine Suggester & Results
-- Target Engine: PostgreSQL 16+
-- Enforces: School-configured grading scales, CQ/MCQ/Practical component rules,
-- paired-paper pass, 4th-subject GPA bonus, holiday-aware routine, and
-- Maker-Checker Verify -> Approve -> Publish pipeline.
-- =============================================================================

CREATE TABLE IF NOT EXISTS exams.grading_scales (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    wing_id UUID NOT NULL REFERENCES core.academic_wings(id),
    name_en VARCHAR(100) NOT NULL,
    name_bn VARCHAR(100) NOT NULL,
    max_gpa NUMERIC(4,2) NOT NULL DEFAULT 5.00 CHECK (max_gpa > 0),
    fourth_subject_bonus_threshold NUMERIC(4,2) NOT NULL DEFAULT 2.00 CHECK (fourth_subject_bonus_threshold >= 0),
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, wing_id, name_en)
);

CREATE TABLE IF NOT EXISTS exams.grading_scale_bands (
    id UUID PRIMARY KEY,
    grading_scale_id UUID NOT NULL REFERENCES exams.grading_scales(id) ON DELETE CASCADE,
    letter_grade VARCHAR(10) NOT NULL,
    grade_point NUMERIC(4,2) NOT NULL CHECK (grade_point >= 0),
    min_percentage NUMERIC(5,2) NOT NULL,
    max_percentage NUMERIC(5,2) NOT NULL,
    is_failing BOOLEAN NOT NULL DEFAULT FALSE,
    CHECK (min_percentage >= 0 AND max_percentage <= 100 AND min_percentage <= max_percentage)
);

CREATE TABLE IF NOT EXISTS exams.exam_terms (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    wing_id UUID NOT NULL REFERENCES core.academic_wings(id),
    academic_session_id UUID NOT NULL REFERENCES academics.academic_sessions(id),
    class_id UUID NOT NULL REFERENCES academics.academic_classes(id),
    code VARCHAR(40) NOT NULL,
    name_en VARCHAR(140) NOT NULL,
    name_bn VARCHAR(140) NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Draft' CHECK (status IN ('Draft', 'Verified', 'Approved', 'Published')),
    routine_published_at TIMESTAMPTZ,
    seat_plan_published_at TIMESTAMPTZ,
    verified_by_user_id UUID,
    verified_at TIMESTAMPTZ,
    approved_by_user_id UUID,
    approved_at TIMESTAMPTZ,
    published_by_user_id UUID,
    published_at TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (branch_id, academic_session_id, class_id, code)
);

CREATE TABLE IF NOT EXISTS exams.exam_subject_configs (
    id UUID PRIMARY KEY,
    exam_term_id UUID NOT NULL REFERENCES exams.exam_terms(id) ON DELETE CASCADE,
    subject_id UUID NOT NULL REFERENCES academics.subjects(id),
    pair_group_code VARCHAR(30),
    is_fourth_optional BOOLEAN NOT NULL DEFAULT FALSE,
    cq_max NUMERIC(6,2) NOT NULL DEFAULT 70 CHECK (cq_max >= 0),
    cq_pass NUMERIC(6,2) NOT NULL DEFAULT 23 CHECK (cq_pass >= 0),
    mcq_max NUMERIC(6,2) NOT NULL DEFAULT 30 CHECK (mcq_max >= 0),
    mcq_pass NUMERIC(6,2) NOT NULL DEFAULT 10 CHECK (mcq_pass >= 0),
    practical_max NUMERIC(6,2) NOT NULL DEFAULT 0 CHECK (practical_max >= 0),
    practical_pass NUMERIC(6,2) NOT NULL DEFAULT 0 CHECK (practical_pass >= 0),
    required_study_gap_days INT NOT NULL DEFAULT 1 CHECK (required_study_gap_days BETWEEN 0 AND 14),
    UNIQUE (exam_term_id, subject_id)
);

CREATE TABLE IF NOT EXISTS exams.exam_routine_entries (
    id UUID PRIMARY KEY,
    exam_term_id UUID NOT NULL REFERENCES exams.exam_terms(id) ON DELETE CASCADE,
    subject_id UUID NOT NULL REFERENCES academics.subjects(id),
    exam_date DATE NOT NULL,
    start_time TIME NOT NULL,
    end_time TIME NOT NULL,
    room_label VARCHAR(60),
    UNIQUE (exam_term_id, subject_id)
);

CREATE TABLE IF NOT EXISTS exams.student_marks (
    id UUID PRIMARY KEY,
    exam_term_id UUID NOT NULL REFERENCES exams.exam_terms(id) ON DELETE CASCADE,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    student_id UUID NOT NULL REFERENCES people.students(id),
    subject_id UUID NOT NULL REFERENCES academics.subjects(id),
    is_absent BOOLEAN NOT NULL DEFAULT FALSE,
    cq_obtained NUMERIC(6,2) NOT NULL DEFAULT 0,
    mcq_obtained NUMERIC(6,2) NOT NULL DEFAULT 0,
    practical_obtained NUMERIC(6,2) NOT NULL DEFAULT 0,
    entered_by_user_id UUID NOT NULL,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (exam_term_id, student_id, subject_id)
);

CREATE TABLE IF NOT EXISTS exams.published_results (
    id UUID PRIMARY KEY,
    exam_term_id UUID NOT NULL REFERENCES exams.exam_terms(id) ON DELETE CASCADE,
    student_id UUID NOT NULL REFERENCES people.students(id),
    total_obtained NUMERIC(8,2) NOT NULL,
    total_max NUMERIC(8,2) NOT NULL,
    gpa NUMERIC(4,2) NOT NULL,
    letter_grade VARCHAR(10) NOT NULL,
    passed BOOLEAN NOT NULL,
    failed_subjects_count INT NOT NULL,
    merit_position INT,
    result_json JSONB NOT NULL,
    published_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (exam_term_id, student_id)
);
