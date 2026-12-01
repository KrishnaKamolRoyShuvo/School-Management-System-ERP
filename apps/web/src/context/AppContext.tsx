import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import {
  ApiClientError,
  erpApi,
  fetchSystemReadiness,
  translations,
  type BootstrapSetupResponse,
  type BootstrapStatusResponse,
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
  lastBootstrapResult: BootstrapSetupResponse | null;
  setLastBootstrapResult: (res: BootstrapSetupResponse | null) => void;
  prefilledUsername: string;
  setPrefilledUsername: (u: string) => void;
  currentUser: UserProfileDto | null;
  setCurrentUser: (u: UserProfileDto | null) => void;
  authChecked: boolean;
  controlPlane: SuperAdminControlPlaneDto | null;
  activeBranchId: string | undefined;
  setActiveBranchId: (id: string | undefined) => void;
  refreshAll: () => Promise<void>;
  refreshControlPlane: () => Promise<SuperAdminControlPlaneDto | null>;
  signOut: () => Promise<void>;
  hasPermission: (code?: string) => boolean;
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
  const [lastBootstrapResult, setLastBootstrapResult] = useState<BootstrapSetupResponse | null>(null);
  const [prefilledUsername, setPrefilledUsername] = useState('');
  const [currentUser, setCurrentUser] = useState<UserProfileDto | null>(null);
  const [authChecked, setAuthChecked] = useState(false);
  const [controlPlane, setControlPlane] = useState<SuperAdminControlPlaneDto | null>(null);
  const [activeBranchId, setActiveBranchId] = useState<string | undefined>(undefined);

  const apiBase = import.meta.env.VITE_API_BASE_URL as string | undefined;
  const t = translations[language];

  useEffect(() => {
    localStorage.setItem('sms_lang', language);
    document.documentElement.lang = language;
  }, [language]);

  useEffect(() => {
    localStorage.setItem('sms_theme', theme);
    document.documentElement.classList.toggle('dark', theme === 'dark');
  }, [theme]);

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
  }, [apiBase]);

  useEffect(() => {
    void refreshAll();
  }, [refreshAll]);

  const refreshControlPlane = useCallback(async () => {
    if (!currentUser) {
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
      void refreshControlPlane();
    } else {
      setControlPlane(null);
      setActiveBranchId(undefined);
    }
  }, [currentUser, refreshControlPlane]);

  const signOut = useCallback(async () => {
    try {
      await erpApi.logout(apiBase);
    } finally {
      setCurrentUser(null);
      setControlPlane(null);
    }
  }, [apiBase]);

  const hasPermission = useCallback(
    (code?: string) => {
      if (!code) return true;
      if (!currentUser) return false;
      return currentUser.permissions.includes(code);
    },
    [currentUser],
  );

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
        lastBootstrapResult,
        setLastBootstrapResult,
        prefilledUsername,
        setPrefilledUsername,
        currentUser,
        setCurrentUser,
        authChecked,
        controlPlane,
        activeBranchId,
        setActiveBranchId,
        refreshAll,
        refreshControlPlane,
        signOut,
        hasPermission,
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
