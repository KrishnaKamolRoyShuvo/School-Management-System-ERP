import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import {
  ApiClientError,
  erpApi,
  fetchSystemReadiness,
  translations,
  type BootstrapSetupResponse,
  type BootstrapStatusResponse,
  type DemoWorkspaceInfoDto,
  type Language,
  type ReadinessResponse,
  type SuperAdminControlPlaneDto,
  type ThemeMode,
  type UserProfileDto,
} from '@sms/shared';

const rawEnabledModules = (import.meta.env.VITE_ENABLED_MODULES ?? '').trim();
const enabledModuleSet = rawEnabledModules
  ? new Set(rawEnabledModules.split(',').map((m: string) => m.trim().toUpperCase()).filter(Boolean))
  : null;

export function isModuleCompiled(code: string): boolean {
  return enabledModuleSet === null || enabledModuleSet.has(code.toUpperCase());
}

export function toApiError(err: unknown): ApiClientError {
  return err instanceof ApiClientError
    ? err
    : new ApiClientError(0, 'REQUEST_FAILED', err instanceof Error ? err.message : 'Request failed');
}

interface AppContextValue {
  apiBase: string | undefined;
  language: Language;
  setLanguage: (lang: Language) => void;
  toggleLanguage: () => void;
  theme: ThemeMode;
  toggleTheme: () => void;
  t: (typeof translations)[Language];
  readiness: ReadinessResponse | null;
  serverUnreachable: boolean;
  loadingReadiness: boolean;
  bootstrapStatus: BootstrapStatusResponse | null;
  demoModeEnabled: boolean;
  demoWorkspace: DemoWorkspaceInfoDto | null;
  demoWorkspaceLoading: boolean;
  demoWorkspaceError: string | null;
  initDemoWorkspace: (forceNew?: boolean) => Promise<DemoWorkspaceInfoDto | null>;
  resetDemoWorkspace: () => Promise<DemoWorkspaceInfoDto | null>;
  lastBootstrapResult: BootstrapSetupResponse | null;
  setLastBootstrapResult: (res: BootstrapSetupResponse | null) => void;
  prefilledUsername: string;
  setPrefilledUsername: (u: string) => void;
  currentUser: UserProfileDto | null;
  setCurrentUser: (u: UserProfileDto | null) => void;
  markOnboardingComplete: () => void;
  authChecked: boolean;
  controlPlane: SuperAdminControlPlaneDto | null;
  activeBranchId: string | undefined;
  setActiveBranchId: (id: string | undefined) => void;
  refreshAll: () => Promise<void>;
  refreshControlPlane: () => Promise<SuperAdminControlPlaneDto | null>;
  signOut: () => Promise<void>;
  hasPermission: (code?: string) => boolean;
  hasFeature: (code?: string) => boolean;
  guideOpen: boolean;
  guideRoleCode: string | undefined;
  openGuide: (roleCode?: string) => void;
  closeGuide: () => void;
  showGuideBanner: boolean;
  dismissGuideBanner: () => void;
}

const AppContext = createContext<AppContextValue | null>(null);

export function AppProvider({ children }: { children: ReactNode }) {
  const [language, setLanguage] = useState<Language>(() =>
    localStorage.getItem('sms_lang') === 'bn' ? 'bn' : 'en',
  );
  const [theme, setTheme] = useState<ThemeMode>(() =>
    localStorage.getItem('sms_theme') === 'dark' ? 'dark' : 'light',
  );
  const [readiness, setReadiness] = useState<ReadinessResponse | null>(null);
  const [serverUnreachable, setServerUnreachable] = useState(false);
  const [loadingReadiness, setLoadingReadiness] = useState(true);
  const [bootstrapStatus, setBootstrapStatus] = useState<BootstrapStatusResponse | null>(null);
  const [demoWorkspace, setDemoWorkspace] = useState<DemoWorkspaceInfoDto | null>(null);
  const [demoWorkspaceLoading, setDemoWorkspaceLoading] = useState(false);
  const [demoWorkspaceError, setDemoWorkspaceError] = useState<string | null>(null);
  const [lastBootstrapResult, setLastBootstrapResult] = useState<BootstrapSetupResponse | null>(null);
  const [prefilledUsername, setPrefilledUsername] = useState('');
  const [currentUser, setCurrentUser] = useState<UserProfileDto | null>(null);
  const [authChecked, setAuthChecked] = useState(false);
  const [controlPlane, setControlPlane] = useState<SuperAdminControlPlaneDto | null>(null);
  const [activeBranchId, setActiveBranchId] = useState<string | undefined>(undefined);
  const [guideOpen, setGuideOpen] = useState(false);
  const [guideRoleCode, setGuideRoleCode] = useState<string | undefined>(undefined);
  const [showGuideBanner, setShowGuideBanner] = useState<boolean>(
    () => localStorage.getItem('sms_guide_banner_dismissed') !== '1',
  );

  const dismissGuideBanner = useCallback(() => {
    localStorage.setItem('sms_guide_banner_dismissed', '1');
    setShowGuideBanner(false);
  }, []);

  const apiBase = import.meta.env.VITE_API_BASE_URL as string | undefined;
  const t = translations[language];
  const demoModeEnabled = Boolean(bootstrapStatus?.demoModeEnabled);

  useEffect(() => {
    localStorage.setItem('sms_lang', language);
    document.documentElement.lang = language;
  }, [language]);

  useEffect(() => {
    localStorage.setItem('sms_theme', theme);
    document.documentElement.classList.toggle('dark', theme === 'dark');
    document.documentElement.style.colorScheme = theme;
    const metaColorScheme = document.querySelector('meta[name="color-scheme"]');
    if (metaColorScheme) {
      metaColorScheme.setAttribute('content', theme);
    }
  }, [theme]);

  const initDemoWorkspace = useCallback(
    async (forceNew = false): Promise<DemoWorkspaceInfoDto | null> => {
      setDemoWorkspaceLoading(true);
      setDemoWorkspaceError(null);
      try {
        const storedCode = forceNew ? null : localStorage.getItem('sms_demo_workspace_code');
        const ws = await erpApi.initDemoWorkspace(storedCode, apiBase);
        localStorage.setItem('sms_demo_workspace_code', ws.workspaceCode);
        setDemoWorkspace(ws);
        return ws;
      } catch (err) {
        const msg =
          err instanceof Error && err.message
            ? err.message
            : 'Unable to initialize your private demo sandbox right now.';
        setDemoWorkspaceError(msg);
        return null;
      } finally {
        setDemoWorkspaceLoading(false);
      }
    },
    [apiBase],
  );

  const resetDemoWorkspace = useCallback(async (): Promise<DemoWorkspaceInfoDto | null> => {
    setDemoWorkspaceLoading(true);
    setDemoWorkspaceError(null);
    try {
      const ws = await erpApi.resetDemoWorkspace(demoWorkspace?.workspaceCode ?? null, apiBase);
      localStorage.setItem('sms_demo_workspace_code', ws.workspaceCode);
      setDemoWorkspace(ws);
      return ws;
    } catch (err) {
      const msg =
        err instanceof Error && err.message
          ? err.message
          : 'Unable to reset your private demo sandbox right now.';
      setDemoWorkspaceError(msg);
      return null;
    } finally {
      setDemoWorkspaceLoading(false);
    }
  }, [apiBase, demoWorkspace?.workspaceCode]);

  const refreshAll = useCallback(async () => {
    setLoadingReadiness(true);
    setServerUnreachable(false);
    try {
      const [ready, boot] = await Promise.all([
        fetchSystemReadiness(apiBase),
        erpApi.getBootstrapStatus(apiBase),
      ]);
      setReadiness(ready);
      setBootstrapStatus(boot);
      if (boot.demoModeEnabled) {
        void initDemoWorkspace(false);
      }
    } catch {
      setServerUnreachable(true);
      setReadiness(null);
    } finally {
      setLoadingReadiness(false);
    }

    try {
      const profile = await erpApi.getMe(apiBase);
      setCurrentUser(profile);
    } catch {
      setCurrentUser(null);
    } finally {
      setAuthChecked(true);
    }
  }, [apiBase, initDemoWorkspace]);

  useEffect(() => {
    void refreshAll();
  }, [refreshAll]);

  const refreshControlPlane = useCallback(async () => {
    if (!currentUser || !currentUser.roles.includes('SUPER_ADMIN')) {
      setControlPlane(null);
      return null;
    }
    try {
      const cp = await erpApi.getControlPlane(apiBase);
      setControlPlane(cp);
      if (!activeBranchId && cp.branches.length > 0) {
        setActiveBranchId(cp.branches[0].id);
      }
      return cp;
    } catch {
      setControlPlane(null);
      return null;
    }
  }, [apiBase, currentUser, activeBranchId]);

  useEffect(() => {
    if (currentUser) {
      dismissGuideBanner();
      void refreshControlPlane();
    } else {
      setControlPlane(null);
      setActiveBranchId(undefined);
    }
  }, [currentUser, dismissGuideBanner, refreshControlPlane]);

  const signOut = useCallback(async () => {
    try {
      await erpApi.logout(apiBase);
    } finally {
      setCurrentUser(null);
      setControlPlane(null);
    }
  }, [apiBase]);

  const markOnboardingComplete = useCallback(() => {
    setCurrentUser((prev) => (prev ? { ...prev, hasCompletedOnboardingTour: true } : prev));
  }, []);

  const hasPermission = useCallback(
    (code?: string) => {
      if (!code) return true;
      if (!currentUser) return false;
      return currentUser.permissions.includes(code);
    },
    [currentUser],
  );

  const hasFeature = useCallback(
    (code?: string) => {
      if (!code) return true;
      if (!currentUser) return false;
      if (!currentUser.enabledFeatures || currentUser.enabledFeatures.length === 0) return true;
      return currentUser.enabledFeatures.includes(code);
    },
    [currentUser],
  );

  const openGuide = useCallback((roleCode?: string) => {
    setGuideRoleCode(roleCode);
    setGuideOpen(true);
  }, []);

  const closeGuide = useCallback(() => {
    setGuideOpen(false);
  }, []);

  return (
    <AppContext.Provider
      value={{
        apiBase,
        language,
        setLanguage,
        toggleLanguage: () => setLanguage((p) => (p === 'en' ? 'bn' : 'en')),
        theme,
        toggleTheme: () => setTheme((p) => (p === 'light' ? 'dark' : 'light')),
        t,
        readiness,
        serverUnreachable,
        loadingReadiness,
        bootstrapStatus,
        demoModeEnabled,
        demoWorkspace,
        demoWorkspaceLoading,
        demoWorkspaceError,
        initDemoWorkspace,
        resetDemoWorkspace,
        lastBootstrapResult,
        setLastBootstrapResult,
        prefilledUsername,
        setPrefilledUsername,
        currentUser,
        setCurrentUser,
        markOnboardingComplete,
        authChecked,
        controlPlane,
        activeBranchId,
        setActiveBranchId,
        refreshAll,
        refreshControlPlane,
        signOut,
        hasPermission,
        hasFeature,
        guideOpen,
        guideRoleCode,
        openGuide,
        closeGuide,
        showGuideBanner,
        dismissGuideBanner,
      }}
    >
      {children}
    </AppContext.Provider>
  );
}

export function useApp(): AppContextValue {
  const ctx = useContext(AppContext);
  if (!ctx) throw new Error('useApp must be used within AppProvider');
  return ctx;
}
