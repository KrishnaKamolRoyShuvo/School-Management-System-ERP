-- =============================================================================
-- School Management System ERP — Phase P14 Notifications, Targeted Notice Board,
-- Portals, Zero-Leak v1 Chatbot & 120-Day Retention DDL
-- Target Engine: PostgreSQL 16+
-- =============================================================================

CREATE TABLE IF NOT EXISTS comms.notices (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID REFERENCES core.branches(id),
    title_en VARCHAR(200) NOT NULL,
    title_bn VARCHAR(200) NOT NULL,
    body_en TEXT NOT NULL,
    body_bn TEXT NOT NULL,
    audience_scope VARCHAR(30) NOT NULL CHECK (audience_scope IN ('General', 'Students', 'Guardians', 'Employees', 'Teachers')),
    target_class_id UUID REFERENCES academics.academic_classes(id),
    target_section_id UUID REFERENCES academics.sections(id),
    target_department VARCHAR(100),
    is_pinned BOOLEAN NOT NULL DEFAULT FALSE,
    is_published BOOLEAN NOT NULL DEFAULT TRUE,
    published_by_user_id UUID NOT NULL,
    published_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS comms.notification_deliveries (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    branch_id UUID REFERENCES core.branches(id),
    channel VARCHAR(20) NOT NULL CHECK (channel IN ('SMS', 'PUSH', 'EMAIL')),
    recipient_user_id UUID REFERENCES security.user_accounts(id),
    recipient_address VARCHAR(180) NOT NULL,
    subject VARCHAR(180) NOT NULL,
    body TEXT NOT NULL,
    is_simulated BOOLEAN NOT NULL DEFAULT TRUE,
    status VARCHAR(30) NOT NULL CHECK (status IN ('SentSimulated', 'DeferredQuietHours', 'RateLimited', 'Failed')),
    provider_reference VARCHAR(120) NOT NULL,
    sent_by_user_id UUID NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS comms.chat_threads (
    id UUID PRIMARY KEY,
    institution_id UUID NOT NULL REFERENCES core.institutions(id),
    owner_user_id UUID NOT NULL REFERENCES security.user_accounts(id) ON DELETE CASCADE,
    title VARCHAR(180) NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    last_interaction_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS comms.chat_messages (
    id UUID PRIMARY KEY,
    thread_id UUID NOT NULL REFERENCES comms.chat_threads(id) ON DELETE CASCADE,
    sender VARCHAR(20) NOT NULL CHECK (sender IN ('User', 'Assistant')),
    content TEXT NOT NULL,
    intent_code VARCHAR(60),
    blocked_by_guard BOOLEAN NOT NULL DEFAULT FALSE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
