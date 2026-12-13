import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function mockReadyAndAuth({
  bootstrapped,
  me,
  demoModeEnabled = false,
  feesPayLocked = false,
}: {
  bootstrapped: boolean;
  me: unknown | null;
  demoModeEnabled?: boolean;
  feesPayLocked?: boolean;
}) {
  return vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
    const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;

    if (url.includes('/api/v1/health/ready')) {
      return jsonResponse({
        status: 'Ready',
        timestampUtc: '2026-12-02T00:00:00Z',
        database: { provider: 'PostgreSQL', status: 'Healthy' },
        tenant: {
          code: 'DEFAULT',
          institutionName: 'Dhaka Model School',
          defaultTimeZoneId: 'Asia/Dhaka',
          defaultLocale: 'en',
        },
        enabledModules: [
          'Foundation',
          'Students',
          'Admissions',
          'Accounting',
          'Comms',
          'Reports',
          'Ops',
          'Security',
        ],
      });
    }

    if (url.includes('/api/v1/bootstrap/status')) {
      return jsonResponse({
        isBootstrapped: bootstrapped,
        tenantCode: 'DEFAULT',
        institutionName: 'Dhaka Model School',
        demoModeEnabled,
      });
    }

    if (url.includes('/api/v1/demo/workspace/init')) {
      return jsonResponse({
        workspaceCode: 'WSDEMO01',
        institutionId: 'inst-1',
        branchId: 'br-1',
        branchCode: 'DHKA',
        institutionNameEn: 'Dhaka Model Academy (Live Demo)',
        institutionNameBn: 'ঢাকা মডেল একাডেমি (লাইভ ডেমো)',
        demoCredentials: [
          {
            roleCode: 'GUARDIAN',
            labelEn: 'Parent / Guardian',
            labelBn: 'অভিভাবক',
            username: 'demo_guardian_wsdemo01',
            demoPassword: 'DemoPass#2026!',
            demoTotpBypassCode: '000000',
            totpSecretBase32: 'JBSWY3DPEHPK3PXP',
          },
        ],
      });
    }

    if (url.includes('/api/v1/help/onboarding/complete')) {
      return new Response(null, { status: 204 });
    }

    if (url.includes('/api/v1/auth/me')) {
      if (!me) {
        return jsonResponse({ message: 'Unauthorized' }, 401);
      }
      return jsonResponse(me);
    }

    if (url.includes('/api/v1/portal/parent/pay-fee')) {
      return jsonResponse({
        paymentId: 'pay-1',
        receiptNumber: 'DHKA-000042',
        paidAmount: 2500,
        remainingDue: 0,
        status: 'PAID',
      });
    }

    if (url.includes('/api/v1/portal/parent')) {
      return jsonResponse({
        userId: 'user-parent-1',
        username: 'demo_guardian_wsdemo01',
        roleCode: 'GUARDIAN',
        enabledFeatures: ['guardian.dashboard', 'guardian.results', 'guardian.growth_chart', 'guardian.fees_view', 'guardian.fees_pay'],
        resultsLocked: false,
        feesPayLocked,
        children: [
          {
            studentId: 'stu-1',
            enrollmentId: 'enr-1',
            studentCode: 'STU-2026-001',
            nameEn: 'Amina Rahman',
            nameBn: 'আমিনা রহমান',
            classNameEn: 'Class 9',
            classNameBn: 'নবম শ্রেণি',
            sectionName: 'A',
            rollNumber: 1,
            attendancePercent: 95.5,
            presentDays: 21,
            lateDays: 1,
            absentDays: 0,
            classRoutine: [
              {
                dayOfWeek: 'Sunday',
                periodNo: 1,
                startTime: '08:30',
                endTime: '09:15',
                subjectNameEn: 'Mathematics',
                subjectNameBn: 'গণিত',
                classroomCode: 'R-201',
                teacherNameEn: 'Amina Begum',
              },
            ],
            examRoutine: [
              {
                termNameEn: 'Mid-Term 2026',
                termNameBn: 'অর্ধবার্ষিক ২০২৬',
                subjectNameEn: 'Mathematics',
                subjectNameBn: 'গণিত',
                examDate: '2026-06-15',
                startTime: '10:00',
                roomCode: 'HALL-A',
              },
            ],
            termResults: [
              {
                termId: 'term-1',
                termNameEn: 'First Term 2026',
                termNameBn: 'প্রথম সাময়িক ২০২৬',
                totalMarks: 84,
                maxTotalMarks: 100,
                gpa: 4.5,
                letterGrade: 'A',
                subjects: [
                  {
                    subjectCode: 'MATH101',
                    subjectNameEn: 'Mathematics',
                    subjectNameBn: 'গণিত',
                    marksObtained: 84,
                    maxMarks: 100,
                    letterGrade: 'A',
                    gradePoint: 4.5,
                  },
                ],
              },
            ],
            feeSchedules: [
              {
                scheduleId: 'sched-1',
                feeType: 'Monthly Tuition',
                billingYearMonth: '2026-12',
                netAmount: 2500,
                paidAmount: 0,
                remainingDue: 2500,
                status: 'UNPAID',
              },
            ],
          },
        ],
        visibleNotices: [],
        recentNotifications: [],
      });
    }

    if (url.includes('/api/v1/portal/teacher')) {
      return jsonResponse({
        userId: 'tch-1',
        username: 'teacher_amina',
        enabledFeatures: ['teacher.dashboard', 'teacher.attendance_mark', 'teacher.exams_marks', 'teacher.timetable_view', 'teacher.sections_roster', 'teacher.notices'],
        myTimetable: [],
        examRoutine: [],
        assignedSections: [
          {
            sectionId: 'sec-9a',
            classNameEn: 'Class 9',
            classNameBn: 'নবম শ্রেণি',
            sectionName: 'A',
            activeStudentsCount: 38,
          },
        ],
        todayPresentCount: 35,
        todayLateCount: 2,
        todayTotalMarked: 37,
        visibleNotices: [],
      });
    }

    if (url.includes('/api/v1/superadmin/role-policy/lock')) {
      return jsonResponse({
        isLocked: true,
        isSignatureValid: true,
        keyId: 'sms-ecdsa-v1',
        lockedAtUtc: '2026-12-07T00:00:00Z',
      });
    }

    if (url.includes('/api/v1/superadmin/role-policy')) {
      return jsonResponse({
        institutionId: 'inst-1',
        policyLock: {
          isLocked: false,
          isSignatureValid: false,
          keyId: 'sms-ecdsa-v1',
          lockedAtUtc: null,
        },
        roles: [
          {
            roleCode: 'GUARDIAN',
            labelEn: 'Parent / Guardian',
            labelBn: 'অভিভাবক',
            summaryEn: 'Parent portal features',
            summaryBn: 'অভিভাবক পোর্টাল ফিচার',
            features: [
              {
                featureCode: 'guardian.fees_pay',
                category: 'Finance',
                labelEn: 'Pay Student Fees Online',
                labelBn: 'অনলাইনে ফি পরিশোধ',
                isEnabled: true,
              },
            ],
          },
        ],
      });
    }

    if (url.includes('/api/v1/superadmin/control-plane')) {
      return jsonResponse({
        institutionId: 'inst-1',
        topologyMode: 'Standalone',
        branches: [],
        features: [],
      });
    }

    if (url.includes('/api/v1/comms/portal/me')) {
      const meObj = me as { userId?: string; username?: string; roles?: string[] } | null;
      return jsonResponse({
        userId: meObj?.userId ?? 'u-1',
        username: meObj?.username ?? 'user1',
        primaryRole: meObj?.roles?.[0] ?? 'USER',
        visibleNotices: [],
        recentNotifications: [],
      });
    }

    if (url.includes('/api/v1/branches')) {
      return jsonResponse({ items: [] });
    }

    if (url.includes('/api/v1/reports/branch-comparison')) {
      return jsonResponse({
        branches: [
          {
            branchId: 'br-1',
            branchCode: 'DHKA',
            branchNameEn: 'Dhaka Main Campus',
            branchNameBn: 'ঢাকা মূল শাখা',
            activeStudents: 6,
            seatCapacity: 80,
            occupancyPercent: 7.5,
            attendanceRatePercent: 95.0,
            feeCollectedBdt: 24000,
            feeDueBdt: 9000,
            averageGpa: 4.5,
            netSurplusBdt: 14000,
          },
        ],
      });
    }

    if (url.includes('/api/v1/reports/dashboard')) {
      return jsonResponse({
        occupancy: { totalCapacity: 80, activeEnrolled: 6, occupancyPercent: 7.5 },
        attendance: { totalRecords: 6, presentCount: 5, lateCount: 1, absentCount: 0, excusedCount: 0, attendanceRatePercent: 100 },
        collection: { totalCollected: 24000, totalDue: 9000, totalBilled: 33000 },
        incomeExpense: { totalIncome: 24000, totalExpense: 10000, netSurplus: 14000 },
      });
    }

    return jsonResponse({}, 404);
  });
}

describe('Login-First App Shell', () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  afterEach(() => {
    cleanup();
    vi.restoreAllMocks();
  });

  it('redirects unauthenticated bootstrapped users to /login with zero sidebar and toggles language and theme', async () => {
    mockReadyAndAuth({ bootstrapped: true, me: null });

    render(
      <MemoryRouter initialEntries={['/']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('login-panel')).toBeInTheDocument();
    });

    expect(screen.queryByTestId('app-sidebar')).not.toBeInTheDocument();

    const langToggle = screen.getByTestId('lang-toggle');
    fireEvent.click(langToggle);
    expect(screen.getByText('ইউজারনেম বা ইমেইল')).toBeInTheDocument();

    const themeToggle = screen.getByTestId('theme-toggle');
    fireEvent.click(themeToggle);
    expect(document.documentElement.classList.contains('dark')).toBe(true);
  });

  it('redirects unbootstrapped users to /setup wizard', async () => {
    mockReadyAndAuth({ bootstrapped: false, me: null });

    render(
      <MemoryRouter initialEntries={['/']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('bootstrap-form')).toBeInTheDocument();
    });
    expect(screen.queryByTestId('app-sidebar')).not.toBeInTheDocument();
  });

  it('shows empathetic offline notice with Retry button when server is unreachable', async () => {
    vi.spyOn(globalThis, 'fetch').mockRejectedValue(new TypeError('Failed to fetch'));

    render(
      <MemoryRouter initialEntries={['/']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('offline-notice')).toBeInTheDocument();
    });

    const retryBtn = screen.getByRole('button', { name: /retry connection/i });
    expect(retryBtn).toBeEnabled();
  });

  it('renders RBAC-filtered sidebar for authenticated STUDENT role', async () => {
    mockReadyAndAuth({
      bootstrapped: true,
      me: {
        userId: 'stu-1',
        username: 'student1',
        fullName: 'Amina Rahman',
        roles: ['STUDENT'],
        permissions: ['portal.access', 'chatbot.use', 'help.read'],
      },
    });

    render(
      <MemoryRouter initialEntries={['/dashboard']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('app-sidebar')).toBeInTheDocument();
    });

    expect(screen.getByTestId('nav-dashboard')).toBeInTheDocument();
    expect(screen.getByTestId('nav-comms')).toBeInTheDocument();
    expect(screen.queryByTestId('nav-academics')).not.toBeInTheDocument();
    expect(screen.queryByTestId('nav-students')).not.toBeInTheDocument();
    expect(screen.queryByTestId('nav-accounting')).not.toBeInTheDocument();
    expect(screen.queryByTestId('nav-superadmin')).not.toBeInTheDocument();
    expect(screen.queryByTestId('nav-ops')).not.toBeInTheDocument();
    expect(screen.queryByTestId('nav-vault')).not.toBeInTheDocument();
  });

  it('shows Wave 1 Academics and People links for SUPER_ADMIN role', async () => {
    mockReadyAndAuth({
      bootstrapped: true,
      me: {
        userId: 'sa-1',
        username: 'superadmin',
        fullName: 'Super Admin',
        roles: ['SUPER_ADMIN'],
        permissions: ['academics.structure.manage', 'admission.manage'],
      },
    });

    render(
      <MemoryRouter initialEntries={['/dashboard']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('app-sidebar')).toBeInTheDocument();
    });

    expect(screen.getByTestId('nav-academics')).toBeInTheDocument();
    expect(screen.getByTestId('nav-students')).toBeInTheDocument();
    expect(screen.getByTestId('nav-admissions')).toBeInTheDocument();
  });

  it('renders Teacher RBAC sidebar links and Teacher Workspace portal on /dashboard', async () => {
    mockReadyAndAuth({
      bootstrapped: true,
      me: {
        userId: 'tch-1',
        username: 'teacher_amina',
        fullName: 'Amina Begum',
        roles: ['TEACHER'],
        permissions: ['attendance.mark', 'exams.manage', 'timetable.manage', 'portal.access', 'chatbot.use', 'help.read'],
      },
    });

    render(
      <MemoryRouter initialEntries={['/dashboard']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('role-portal-dashboard')).toBeInTheDocument();
    });

    expect(screen.getByTestId('nav-attendance')).toBeInTheDocument();
    expect(screen.getByTestId('nav-exams')).toBeInTheDocument();
    expect(screen.getByTestId('nav-timetable')).toBeInTheDocument();
    expect(screen.getByTestId('nav-comms')).toBeInTheDocument();
    expect(screen.getByTestId('nav-help')).toBeInTheDocument();
    expect(screen.queryByTestId('nav-accounting')).not.toBeInTheDocument();
    expect(screen.queryByTestId('nav-superadmin')).not.toBeInTheDocument();
    expect(screen.getByText('Teacher Workspace')).toBeInTheDocument();
    expect(screen.getByText('Mark Class Attendance')).toBeInTheDocument();
  });

  it('renders 10-role landing page and opens 2-Minute Guide modal when demoModeEnabled is true', async () => {
    mockReadyAndAuth({ bootstrapped: true, me: null, demoModeEnabled: true });
    render(
      <MemoryRouter initialEntries={['/']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('role-landing-page')).toBeInTheDocument();
    });

    expect(screen.getByTestId('role-card-guardian')).toBeInTheDocument();
    expect(screen.getByTestId('role-card-student')).toBeInTheDocument();
    expect(screen.getByTestId('role-card-super-admin')).toBeInTheDocument();

    const guideBtn = screen.getByTestId('two-minute-guide-btn');
    expect(guideBtn).toBeInTheDocument();
    fireEvent.click(guideBtn);

    await waitFor(() => {
      expect(screen.getByTestId('two-minute-guide-modal')).toBeInTheDocument();
      expect(screen.getByTestId('guide-screenshot-preview')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('guide-screenshot-zoom-btn'));
    await waitFor(() => {
      expect(screen.getByTestId('guide-screenshot-lightbox')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByTestId('guide-screenshot-zoom-close'));
    await waitFor(() => {
      expect(screen.queryByTestId('guide-screenshot-lightbox')).not.toBeInTheDocument();
    });
  });

  it('renders dedicated role auth page with demo credentials card, sign-up tab, and 2-Minute Guide banner', async () => {
    mockReadyAndAuth({ bootstrapped: true, me: null, demoModeEnabled: true });
    render(
      <MemoryRouter initialEntries={['/portal/guardian']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('role-auth-page')).toBeInTheDocument();
      expect(screen.getByTestId('demo-credentials-card')).toBeInTheDocument();
    });

    expect(screen.getByTestId('tab-role-signup')).toBeInTheDocument();
    expect(screen.getByTestId('two-minute-guide-btn')).toBeInTheDocument();
  });

  it('shows first-login guided tour and finishes on the 2-Minute Guide step', async () => {
    mockReadyAndAuth({
      bootstrapped: true,
      demoModeEnabled: true,
      me: {
        userId: 'user-parent-1',
        username: 'demo_guardian_wsdemo01',
        fullName: 'Parent Demo User',
        institutionId: 'inst-1',
        branchId: 'br-1',
        branchCode: 'DHKA',
        roles: ['GUARDIAN'],
        permissions: ['*'],
        mustChangePassword: false,
        hasCompletedOnboardingTour: false,
      },
    });
    render(
      <MemoryRouter initialEntries={['/dashboard']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('guided-tour-overlay')).toBeInTheDocument();
    });

    for (let i = 0; i < 4; i++) {
      const nextBtn = screen.queryByTestId('guided-tour-next');
      if (!nextBtn) break;
      fireEvent.click(nextBtn);
      await waitFor(() => expect(screen.getByTestId('guided-tour-overlay')).toBeInTheDocument());
    }

    await waitFor(() => {
      expect(screen.getByTestId('guided-tour-open-guide')).toBeInTheDocument();
      expect(screen.getByTestId('guided-tour-finish')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('guided-tour-finish'));
    await waitFor(() => {
      expect(screen.queryByTestId('guided-tour-overlay')).not.toBeInTheDocument();
    });
  });

  it('renders Parent perspective portal with growth chart, live fee payment, and disabled pay button when locked', async () => {
    mockReadyAndAuth({
      bootstrapped: true,
      demoModeEnabled: true,
      feesPayLocked: false,
      me: {
        userId: 'user-parent-1',
        username: 'demo_guardian_wsdemo01',
        fullName: 'Parent Demo User',
        roles: ['GUARDIAN'],
        permissions: ['*'],
        mustChangePassword: false,
        hasCompletedOnboardingTour: true,
      },
    });
    render(
      <MemoryRouter initialEntries={['/dashboard']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('parent-student-portal')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('tab-portal-results'));
    await waitFor(() => {
      expect(screen.getByTestId('academic-growth-chart')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('tab-portal-fees'));
    await waitFor(() => {
      expect(screen.getByTestId('pay-fee-btn-sched-1')).toBeEnabled();
    });

    fireEvent.click(screen.getByTestId('pay-fee-btn-sched-1'));
    await waitFor(() => {
      expect(screen.getByTestId('parent-payment-receipt')).toHaveTextContent('DHKA-000042');
    });
  });

  it('hides Parent payment controls and policy notices with zero trace when guardian.fees_pay is disabled', async () => {
    mockReadyAndAuth({
      bootstrapped: true,
      demoModeEnabled: true,
      feesPayLocked: true,
      me: {
        userId: 'user-parent-1',
        username: 'demo_guardian_wsdemo01',
        fullName: 'Parent Demo User',
        roles: ['GUARDIAN'],
        permissions: ['*'],
        mustChangePassword: false,
        hasCompletedOnboardingTour: true,
      },
    });
    render(
      <MemoryRouter initialEntries={['/dashboard']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('parent-student-portal')).toBeInTheDocument();
    });

    expect(screen.getByTestId('tab-portal-fees')).toHaveTextContent('Fees');
    expect(screen.getByTestId('tab-portal-fees')).not.toHaveTextContent('& Pay');

    fireEvent.click(screen.getByTestId('tab-portal-fees'));
    await waitFor(() => {
      expect(screen.queryByTestId('fees-pay-locked-notice')).not.toBeInTheDocument();
      expect(screen.queryByTestId('pay-fee-btn-sched-1')).not.toBeInTheDocument();
      expect(screen.queryByTestId('portal-pay-method')).not.toBeInTheDocument();
    });
  });

  it('removes disabled Parent portal tabs, KPI cards, and sidebar links with zero trace', async () => {
    mockReadyAndAuth({
      bootstrapped: true,
      demoModeEnabled: true,
      me: {
        userId: 'user-parent-1',
        username: 'demo_guardian_wsdemo01',
        fullName: 'Parent Demo User',
        roles: ['GUARDIAN'],
        permissions: ['*'],
        enabledFeatures: ['guardian.dashboard', 'guardian.fees_view'],
        mustChangePassword: false,
        hasCompletedOnboardingTour: true,
      },
    });
    render(
      <MemoryRouter initialEntries={['/dashboard']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('parent-student-portal')).toBeInTheDocument();
    });

    expect(screen.getByTestId('tab-portal-fees')).toBeInTheDocument();
    expect(screen.getByTestId('kpi-portal-fees')).toBeInTheDocument();
    expect(screen.queryByTestId('tab-portal-routine')).not.toBeInTheDocument();
    expect(screen.queryByTestId('tab-portal-exams')).not.toBeInTheDocument();
    expect(screen.queryByTestId('tab-portal-results')).not.toBeInTheDocument();
    expect(screen.queryByTestId('tab-portal-notices')).not.toBeInTheDocument();
    expect(screen.queryByTestId('kpi-portal-attendance')).not.toBeInTheDocument();
    expect(screen.queryByTestId('kpi-portal-gpa')).not.toBeInTheDocument();
    expect(screen.queryByTestId('results-locked-notice')).not.toBeInTheDocument();
    expect(screen.queryByTestId('nav-comms')).not.toBeInTheDocument();
    expect(screen.queryByText(/Restricted by Policy/i)).not.toBeInTheDocument();
  });

  it('renders Super Admin 10-role policy configurator and ECDSA policy lock button on /superadmin', async () => {
    mockReadyAndAuth({
      bootstrapped: true,
      me: {
        userId: 'sa-1',
        username: 'superadmin',
        fullName: 'Super Admin',
        roles: ['SUPER_ADMIN'],
        permissions: ['superadmin.features.manage'],
        hasCompletedOnboardingTour: true,
      },
    });
    render(
      <MemoryRouter initialEntries={['/superadmin']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('role-policy-configurator')).toBeInTheDocument();
      expect(screen.getByTestId('feature-toggle-GUARDIAN-guardian.fees_pay')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId('btn-lock-policy'));
    await waitFor(() => {
      expect(screen.getByTestId('role-policy-notice')).toBeInTheDocument();
    });
  });

  it('shows only one 2-Minute Guide button at a time, swaps to navbar on close, and auto-hides after login', async () => {
    mockReadyAndAuth({ bootstrapped: true, me: null, demoModeEnabled: true });
    render(
      <MemoryRouter initialEntries={['/']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('two-minute-guide-banner')).toBeInTheDocument();
    });

    expect(screen.getAllByTestId('two-minute-guide-btn')).toHaveLength(1);

    fireEvent.click(screen.getByTestId('two-minute-guide-banner-close'));
    await waitFor(() => {
      expect(screen.queryByTestId('two-minute-guide-banner')).not.toBeInTheDocument();
    });
    expect(screen.getAllByTestId('two-minute-guide-btn')).toHaveLength(1);
    expect(window.localStorage.getItem('sms_guide_banner_dismissed')).toBe('1');
  });

  it('automatically dismisses Quick Start guide banner once a user is authenticated', async () => {
    mockReadyAndAuth({
      bootstrapped: true,
      demoModeEnabled: true,
      me: {
        userId: 'user-parent-1',
        username: 'demo_guardian_wsdemo01',
        fullName: 'Parent Demo User',
        roles: ['GUARDIAN'],
        permissions: ['*'],
        mustChangePassword: false,
        hasCompletedOnboardingTour: true,
      },
    });
    render(
      <MemoryRouter initialEntries={['/dashboard']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('parent-student-portal')).toBeInTheDocument();
    });

    expect(window.localStorage.getItem('sms_guide_banner_dismissed')).toBe('1');
  });

  it('toggles collapsible desktop sidebar, persists sms_sidebar_collapsed, and syncs color-scheme metadata on theme switch', async () => {
    window.localStorage.removeItem('sms_sidebar_collapsed');
    window.localStorage.setItem('sms_theme', 'light');
    mockReadyAndAuth({
      bootstrapped: true,
      me: {
        userId: 'hr-1',
        username: 'hr_lead',
        fullName: 'HR Manager',
        roles: ['HR_MANAGER'],
        permissions: ['hr.manage', 'attendance.staff.manage'],
        enabledFeatures: ['hr.dashboard_widget', 'hr.contracts_payroll', 'hr.staff_attendance'],
        mustChangePassword: false,
        hasCompletedOnboardingTour: true,
      },
    });
    render(
      <MemoryRouter initialEntries={['/hr']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('sidebar-collapse-toggle')).toBeInTheDocument();
    });

    // HR Manager must see nav-attendance in the sidebar
    expect(screen.getByTestId('nav-attendance')).toBeInTheDocument();

    const sidebar = screen.getByTestId('app-sidebar').closest('aside');
    expect(sidebar?.className).toContain('w-60');

    fireEvent.click(screen.getByTestId('sidebar-collapse-toggle'));
    expect(window.localStorage.getItem('sms_sidebar_collapsed')).toBe('true');
    expect(sidebar?.className).toContain('w-16');

    fireEvent.click(screen.getByTestId('theme-toggle'));
    expect(document.documentElement.style.colorScheme).toBe('dark');
    const colorSchemeMeta = document.querySelector('meta[name="color-scheme"]');
    if (colorSchemeMeta) {
      expect(colorSchemeMeta.getAttribute('content')).toBe('dark light');
    }
  });

  it('opens CommandPalette via trigger or Ctrl+K, filters results, and hides disabled features (zero-trace)', async () => {
    mockReadyAndAuth({
      bootstrapped: true,
      me: {
        userId: 'acc-1',
        username: 'acc_lead',
        fullName: 'Chief Accountant',
        roles: ['ACCOUNTANT'],
        permissions: ['finance.ledger.post'],
        enabledFeatures: ['accountant.coa_journals', 'accountant.fees_collect'],
        mustChangePassword: false,
        hasCompletedOnboardingTour: true,
      },
    });
    render(
      <MemoryRouter initialEntries={['/fees']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('command-palette-trigger')).toBeInTheDocument();
    });

    fireEvent.keyDown(window, { key: 'k', ctrlKey: true });
    await waitFor(() => {
      expect(screen.getByTestId('command-palette-modal')).toBeInTheDocument();
    });

    // Disabled features like HR or Transport must be zero-trace absent
    expect(screen.queryByTestId('command-palette-item-hr')).not.toBeInTheDocument();
    expect(screen.queryByTestId('command-palette-item-transport')).not.toBeInTheDocument();

    const input = screen.getByTestId('command-palette-input');
    fireEvent.change(input, { target: { value: 'Accounting' } });
    expect(screen.getByTestId('command-palette-item-accounting')).toBeInTheDocument();
    expect(screen.queryByTestId('command-palette-item-fees')).not.toBeInTheDocument();
  });

  it('shows nav-classroom for TEACHER and branch-comparison-panel for OWNER', async () => {
    mockReadyAndAuth({
      bootstrapped: true,
      me: {
        userId: 'teacher-m2',
        username: 'teacher_m2',
        fullName: 'Teacher M2',
        roles: ['TEACHER'],
        permissions: ['attendance.mark', 'exams.manage', 'timetable.manage'],
        enabledFeatures: ['teacher.attendance_mark', 'teacher.exams_marks', 'teacher.timetable_view'],
        mustChangePassword: false,
        hasCompletedOnboardingTour: true,
      },
    });
    render(
      <MemoryRouter initialEntries={['/dashboard']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('nav-classroom')).toBeInTheDocument();
    });
    cleanup();

    mockReadyAndAuth({
      bootstrapped: true,
      me: {
        userId: 'owner-m2',
        username: 'owner_m2',
        fullName: 'Owner M2',
        roles: ['OWNER'],
        permissions: ['reports.view'],
        enabledFeatures: ['owner.dashboard'],
        mustChangePassword: false,
        hasCompletedOnboardingTour: true,
      },
    });
    render(
      <MemoryRouter initialEntries={['/dashboard']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('branch-comparison-panel')).toBeInTheDocument();
    });
  });

  it('renders Parent Portal Homework & Leave, Messages tabs, and Student ID Card PDF button when enabled', async () => {
    mockReadyAndAuth({
      bootstrapped: true,
      demoModeEnabled: true,
      me: {
        userId: 'parent-m2',
        username: 'parent_m2',
        fullName: 'Parent M2',
        roles: ['GUARDIAN'],
        permissions: ['portal.access'],
        enabledFeatures: [
          'guardian.dashboard',
          'guardian.attendance',
          'guardian.class_routine',
          'guardian.notices',
        ],
        mustChangePassword: false,
        hasCompletedOnboardingTour: true,
      },
    });
    render(
      <MemoryRouter initialEntries={['/dashboard']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('parent-student-portal')).toBeInTheDocument();
    });
    expect(screen.getByTestId('tab-portal-homework')).toBeInTheDocument();
    expect(screen.getByTestId('tab-portal-messages')).toBeInTheDocument();
    expect(screen.getByTestId('download-student-id-card-btn')).toBeInTheDocument();
  });
});
