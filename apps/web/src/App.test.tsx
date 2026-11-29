import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';

describe('P0 Web Foundation Shell', () => {
  beforeEach(() => {
    localStorage.clear();
    document.documentElement.classList.remove('dark');
    vi.restoreAllMocks();
  });

  it('FND_WebShell_RendersReadinessSwitchesToBanglaDigitsAndKeepsDocumentNumberLatin', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce({
      ok: true,
      json: async () => ({
        status: 'Ready',
        topologyMode: 'Hybrid',
        branchCode: 'DHKU',
        businessDateDhaka: '2026-11-30',
        simulationConsoleEnabled: true,
        database: {
          isReachable: true,
          latencyMs: 4,
          verifiedSchemas: [
            'core', 'security', 'people', 'academics', 'admission', 'attendance',
            'exams', 'finance', 'hr', 'comms', 'sync', 'vault',
          ],
        },
        offlineWindow: {
          isOfflineApplicable: false,
          isWarningActive: false,
          isMoneyLocked: false,
          remainingDays: 7,
          remainingHours: 0,
          remainingMinutes: 0,
        },
        timestampUtc: '2026-11-29T18:30:00Z',
      }),
    } as Response);

    const user = userEvent.setup();
    render(<App />);

    await waitFor(() => {
      expect(screen.getByTestId('readiness-panel')).toBeInTheDocument();
    });

    expect(screen.getByTestId('sample-doc-number')).toHaveTextContent('DHKU-000123');
    expect(screen.getByTestId('sample-fee-amount')).toHaveTextContent('৳ 5,000.00');

    // Switch to Bangla: amounts switch to Bangla digits while document number stays Latin (D-004)
    await user.click(screen.getByTestId('lang-toggle'));
    expect(screen.getByTestId('sample-fee-amount')).toHaveTextContent('৳ ৫,০০০.০০');
    expect(screen.getByTestId('sample-doc-number')).toHaveTextContent('DHKU-000123');

    // Switch to Night Mode
    await user.click(screen.getByTestId('theme-toggle'));
    expect(document.documentElement.classList.contains('dark')).toBe(true);
  });

  it('FND_WebShell_ShowsEmpatheticOfflineNoticeWithRetryWhenServerUnreachable', async () => {
    vi.spyOn(globalThis, 'fetch').mockRejectedValueOnce(new Error('Network down'));

    render(<App />);

    await waitFor(() => {
      expect(screen.getByTestId('offline-notice')).toBeInTheDocument();
    });

    expect(screen.getByText(/Unable to Reach the School Server Right Now/i)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Retry Connection/i })).toBeEnabled();
  });
});
