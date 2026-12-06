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
}: {
  bootstrapped: boolean;
  me: unknown | null;
  demoModeEnabled?: boolean;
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

    if (url.includes('/api/v1/reports/dashboard')) {
      return jsonResponse({
        activeEnrolled: 0,
        totalCapacity: 0,
        attendanceRatePercent: 0,
        totalCollected: 0,
        totalDue: 0,
        netSurplus: 0,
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
});
