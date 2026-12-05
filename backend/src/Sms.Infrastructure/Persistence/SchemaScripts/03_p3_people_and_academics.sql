-- =============================================================================
-- School Management System ERP — Phase P3 People & Academic Structure DDL
-- Target Engine: PostgreSQL 16+
-- Enforces: Shared Person identity, AES-GCM + HMAC blind-index PII, max 2
-- active guardians per student (DB trigger), 1 active enrollment per session
-- (partial unique index), Class 9-12 group subjects & configurable group switch.
-- =============================================================================

CREATE TABLE IF NOT EXISTS people.persons (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    name_en VARCHAR(180) NOT NULL,
    name_bn VARCHAR(180) NOT NULL,
    date_of_birth DATE NOT NULL,
    gender VARCHAR(20) NOT NULL CHECK (gender IN ('Male', 'Female', 'Other')),
    blood_group VARCHAR(10) NOT NULL DEFAULT 'Unknown',
    religion VARCHAR(40) NOT NULL DEFAULT 'Islam',
    address_en TEXT NOT NULL,
    address_bn TEXT NOT NULL,
    division VARCHAR(60),
    district VARCHAR(60),
    upazila VARCHAR(60),
    phone_e164 VARCHAR(25) NOT NULL,
    birth_reg_encrypted BYTEA,
    birth_reg_blind_hash CHAR(64),
    national_id_encrypted BYTEA,
    national_id_blind_hash CHAR(64),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_persons_birth_reg_blind
    ON people.persons (institution_id, birth_reg_blind_hash)
    WHERE birth_reg_blind_hash IS NOT NULL;

CREATE UNIQUE INDEX IF NOT EXISTS ux_persons_nid_blind
    ON people.persons (institution_id, national_id_blind_hash)
    WHERE national_id_blind_hash IS NOT NULL;

CREATE TABLE IF NOT EXISTS people.stored_documents (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    owner_person_id UUID NOT NULL REFERENCES people.persons(id),
    document_type VARCHAR(60) NOT NULL,
    sanitized_filename VARCHAR(200) NOT NULL,
    detected_mime_type VARCHAR(100) NOT NULL,
    byte_size BIGINT NOT NULL CHECK (byte_size > 0),
    storage_key VARCHAR(120) NOT NULL UNIQUE,
    sha256_hex CHAR(64) NOT NULL,
    uploaded_by UUID,
    uploaded_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS people.students (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    wing_id UUID NOT NULL REFERENCES core.academic_wings(id),
    person_id UUID NOT NULL REFERENCES people.persons(id),
    student_code VARCHAR(40) NOT NULL,
    status VARCHAR(30) NOT NULL DEFAULT 'Active' CHECK (status IN ('Applicant', 'Admitted', 'Active', 'Suspended', 'Transferred', 'Withdrawn', 'Graduated', 'Archived')),
    photo_document_id UUID REFERENCES people.stored_documents(id),
    row_version BIGINT NOT NULL DEFAULT 1,
    origin_node_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, person_id),
    UNIQUE (institution_id, student_code)
);

CREATE TABLE IF NOT EXISTS people.guardians (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    person_id UUID NOT NULL REFERENCES people.persons(id),
    user_account_id UUID REFERENCES security.user_accounts(id),
    occupation VARCHAR(100),
    security_question_key VARCHAR(80),
    security_answer_hash TEXT,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, person_id)
);

CREATE TABLE IF NOT EXISTS people.student_guardians (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    student_id UUID NOT NULL REFERENCES people.students(id) ON DELETE CASCADE,
    guardian_id UUID NOT NULL REFERENCES people.guardians(id) ON DELETE CASCADE,
    relationship VARCHAR(30) NOT NULL CHECK (relationship IN ('Father', 'Mother', 'LegalGuardian')),
    is_legal_guardian BOOLEAN NOT NULL DEFAULT FALSE,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    see_results BOOLEAN NOT NULL DEFAULT TRUE,
    see_attendance BOOLEAN NOT NULL DEFAULT TRUE,
    see_fees_and_pay BOOLEAN NOT NULL DEFAULT TRUE,
    get_sms BOOLEAN NOT NULL DEFAULT TRUE,
    pick_up_child BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    deactivated_at TIMESTAMPTZ
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_student_guardian_active_pair
    ON people.student_guardians (student_id, guardian_id)
    WHERE is_active = TRUE;

CREATE OR REPLACE FUNCTION people.enforce_max_two_active_guardians()
RETURNS TRIGGER AS $$
DECLARE
    v_active_count INT;
BEGIN
    IF NEW.is_active = TRUE THEN
        SELECT COUNT(*)
          INTO v_active_count
          FROM people.student_guardians
         WHERE student_id = NEW.student_id
           AND is_active = TRUE
           AND id <> NEW.id;

        IF v_active_count >= 2 THEN
            RAISE EXCEPTION 'MAX_GUARDIANS_EXCEEDED: A student can have at most 2 active guardian links.'
                USING ERRCODE = 'check_violation';
        END IF;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_max_two_active_guardians ON people.student_guardians;
CREATE TRIGGER trg_max_two_active_guardians
BEFORE INSERT OR UPDATE ON people.student_guardians
FOR EACH ROW EXECUTE FUNCTION people.enforce_max_two_active_guardians();

CREATE TABLE IF NOT EXISTS people.guardian_flag_changes (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL,
    student_guardian_id UUID NOT NULL REFERENCES people.student_guardians(id),
    changed_by_user_id UUID NOT NULL,
    reason TEXT NOT NULL,
    old_flags_json JSONB NOT NULL,
    new_flags_json JSONB NOT NULL,
    changed_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS people.employees (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    person_id UUID NOT NULL REFERENCES people.persons(id),
    employee_code VARCHAR(40) NOT NULL,
    employment_category VARCHAR(40) NOT NULL CHECK (employment_category IN ('Permanent', 'MpoEnlisted', 'Probationary', 'PartTime', 'Contractual')),
    department_name VARCHAR(100) NOT NULL,
    designation_name VARCHAR(100) NOT NULL,
    user_account_id UUID REFERENCES security.user_accounts(id),
    payout_details_encrypted BYTEA,
    status VARCHAR(30) NOT NULL DEFAULT 'Active' CHECK (status IN ('Active', 'OnLeave', 'Suspended', 'Resigned', 'Terminated', 'Retired')),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (institution_id, person_id),
    UNIQUE (institution_id, employee_code)
);

-- -----------------------------------------------------------------------------
-- Academics: Sessions, Classes 1-12, Shifts, Sections, Subjects, Enrollments & Group Change
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS academics.academic_sessions (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    wing_id UUID NOT NULL REFERENCES core.academic_wings(id),
    code VARCHAR(30) NOT NULL,
    name_en VARCHAR(100) NOT NULL,
    name_bn VARCHAR(100) NOT NULL,
    start_date DATE NOT NULL,
    end_date DATE NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    is_closed BOOLEAN NOT NULL DEFAULT FALSE,
    UNIQUE (institution_id, wing_id, code)
);

CREATE TABLE IF NOT EXISTS academics.academic_classes (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    code VARCHAR(20) NOT NULL,
    name_en VARCHAR(80) NOT NULL,
    name_bn VARCHAR(80) NOT NULL,
    sort_order INT NOT NULL CHECK (sort_order BETWEEN 0 AND 12),
    UNIQUE (institution_id, code)
);

CREATE TABLE IF NOT EXISTS academics.shifts (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    code VARCHAR(20) NOT NULL,
    name_en VARCHAR(80) NOT NULL,
    name_bn VARCHAR(80) NOT NULL,
    start_time TIME NOT NULL,
    end_time TIME NOT NULL,
    UNIQUE (branch_id, code)
);

CREATE TABLE IF NOT EXISTS academics.sections (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    wing_id UUID NOT NULL REFERENCES core.academic_wings(id),
    academic_session_id UUID NOT NULL REFERENCES academics.academic_sessions(id),
    class_id UUID NOT NULL REFERENCES academics.academic_classes(id),
    shift_id UUID NOT NULL REFERENCES academics.shifts(id),
    name VARCHAR(40) NOT NULL,
    capacity INT NOT NULL CHECK (capacity > 0 AND capacity <= 200),
    gender_policy VARCHAR(20) NOT NULL DEFAULT 'CoEducation' CHECK (gender_policy IN ('CoEducation', 'BoysOnly', 'GirlsOnly')),
    UNIQUE (branch_id, academic_session_id, class_id, shift_id, name)
);

CREATE TABLE IF NOT EXISTS academics.subject_groups (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    code VARCHAR(30) NOT NULL,
    name_en VARCHAR(80) NOT NULL,
    name_bn VARCHAR(80) NOT NULL,
    UNIQUE (institution_id, code)
);

CREATE TABLE IF NOT EXISTS academics.subjects (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    code VARCHAR(30) NOT NULL,
    name_en VARCHAR(120) NOT NULL,
    name_bn VARCHAR(120) NOT NULL,
    paper_type VARCHAR(20) NOT NULL DEFAULT 'SinglePaper' CHECK (paper_type IN ('SinglePaper', 'FirstPaper', 'SecondPaper')),
    evaluation_mode VARCHAR(30) NOT NULL DEFAULT 'NumericMarks' CHECK (evaluation_mode IN ('NumericMarks', 'SymbolCompetency')),
    UNIQUE (institution_id, code)
);

CREATE TABLE IF NOT EXISTS academics.enrollments (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID NOT NULL REFERENCES core.branches(id),
    wing_id UUID NOT NULL REFERENCES core.academic_wings(id),
    student_id UUID NOT NULL REFERENCES people.students(id),
    academic_session_id UUID NOT NULL REFERENCES academics.academic_sessions(id),
    class_id UUID NOT NULL REFERENCES academics.academic_classes(id),
    section_id UUID NOT NULL REFERENCES academics.sections(id),
    subject_group_id UUID REFERENCES academics.subject_groups(id),
    roll_number INT NOT NULL CHECK (roll_number > 0),
    status VARCHAR(30) NOT NULL DEFAULT 'Active' CHECK (status IN ('Active', 'Completed', 'Transferred', 'Withdrawn', 'Repeated')),
    row_version BIGINT NOT NULL DEFAULT 1,
    origin_node_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Guarantees at most ONE active enrollment per student per academic session (STU-007)
CREATE UNIQUE INDEX IF NOT EXISTS ux_one_active_enrollment_per_session
    ON academics.enrollments (student_id, academic_session_id)
    WHERE status = 'Active';

CREATE TABLE IF NOT EXISTS academics.enrollment_subjects (
    id UUID PRIMARY KEY,
    enrollment_id UUID NOT NULL REFERENCES academics.enrollments(id) ON DELETE CASCADE,
    subject_id UUID NOT NULL REFERENCES academics.subjects(id),
    subject_role VARCHAR(30) NOT NULL CHECK (subject_role IN ('Compulsory', 'GroupCompulsory', 'Elective', 'FourthOptional')),
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    effective_from DATE NOT NULL,
    effective_to DATE,
    drop_reason VARCHAR(60)
);

CREATE TABLE IF NOT EXISTS academics.class_group_change_policies (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    academic_session_id UUID NOT NULL REFERENCES academics.academic_sessions(id),
    class_id UUID NOT NULL REFERENCES academics.academic_classes(id),
    cutoff_mode VARCHAR(40) NOT NULL CHECK (cutoff_mode IN ('DaysFromSessionStart', 'SpecificDeadlineDate', 'ClosedPrincipalOverrideOnly')),
    cutoff_days INT,
    deadline_date DATE,
    allow_principal_override BOOLEAN NOT NULL DEFAULT TRUE,
    block_during_active_exam BOOLEAN NOT NULL DEFAULT TRUE,
    UNIQUE (institution_id, academic_session_id, class_id)
);

CREATE TABLE IF NOT EXISTS academics.group_change_requests (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL,
    branch_id UUID NOT NULL,
    enrollment_id UUID NOT NULL REFERENCES academics.enrollments(id),
    from_group_id UUID REFERENCES academics.subject_groups(id),
    to_group_id UUID NOT NULL REFERENCES academics.subject_groups(id),
    target_section_id UUID NOT NULL REFERENCES academics.sections(id),
    effective_date DATE NOT NULL,
    reason TEXT NOT NULL,
    is_override BOOLEAN NOT NULL DEFAULT FALSE,
    status VARCHAR(30) NOT NULL CHECK (status IN ('Applied', 'Rejected')),
    processed_by UUID NOT NULL,
    processed_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS academics.teacher_assignments (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL,
    branch_id UUID NOT NULL,
    academic_session_id UUID NOT NULL REFERENCES academics.academic_sessions(id),
    employee_id UUID NOT NULL REFERENCES people.employees(id),
    section_id UUID NOT NULL REFERENCES academics.sections(id),
    subject_id UUID NOT NULL REFERENCES academics.subjects(id),
    is_class_teacher BOOLEAN NOT NULL DEFAULT FALSE,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    UNIQUE (academic_session_id, employee_id, section_id, subject_id)
);
