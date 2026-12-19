import { useEffect } from 'react';
import { Routes, Route, useNavigate } from 'react-router-dom';
import { Capacitor } from '@capacitor/core';
import { App as CapApp } from '@capacitor/app';
import { useSettings } from './hooks/useSettings';
import { AuthProvider } from './context/AuthContext';
import ProtectedRoute from './components/ProtectedRoute';
import Layout from './components/Layout';
import LoginPage from './pages/LoginPage';
import DashboardPage from './pages/DashboardPage';
import AccountDetailPage from './pages/AccountDetailPage';
import UsersPage from './pages/UsersPage';
import LogsPage from './pages/LogsPage';
import SchedulePage from './pages/SchedulePage';
import LinkAccountPage from './pages/LinkAccountPage';
import LinkCallbackPage from './pages/LinkCallbackPage';
import PrivacyPage from './pages/PrivacyPage';
import TermsPage from './pages/TermsPage';
import ChangePasswordPage from './pages/ChangePasswordPage';
import CompaniesPage from './pages/CompaniesPage';
import SetPasswordPage from './pages/SetPasswordPage';
import SsoPage from './pages/SsoPage';
import SettingsPage from './pages/SettingsPage';
import ChangelogPage from './pages/ChangelogPage';
import CategoryRulesPage from './pages/CategoryRulesPage';
import HealthPage from './pages/HealthPage';
import ReportsPage from './pages/ReportsPage';
import PlanningPage from './pages/PlanningPage';

// Atalhos do ícone e links livingbank://... abrem a rota correspondente.
const DEEP_LINK_ROUTES: Record<string, string> = {
  accounts: '/',
  settings: '/settings',
};

function useDeepLinks() {
  const navigate = useNavigate();
  useEffect(() => {
    if (!Capacitor.isNativePlatform()) return;
    const handle = (url: string) => {
      const target = DEEP_LINK_ROUTES[url.replace(/^livingbank:\/\//, '').replace(/\/$/, '')];
      if (target) navigate(target);
    };
    const listener = CapApp.addListener('appUrlOpen', ({ url }) => handle(url));
    CapApp.getLaunchUrl().then((result) => {
      if (result?.url) handle(result.url);
    });
    return () => {
      listener.then((l) => l.remove());
    };
  }, [navigate]);
}

// Aplica o modo de leitura (tamanho de letra e contraste) a toda a app.
function useReadingMode() {
  const { settings } = useSettings();
  useEffect(() => {
    const root = document.documentElement;
    root.style.fontSize = { normal: '16px', large: '18px', xlarge: '21px' }[settings.fontScale];
    root.dataset.contrast = settings.highContrast ? 'high' : 'normal';
  }, [settings.fontScale, settings.highContrast]);
}

export default function App() {
  useReadingMode();
  useDeepLinks();
  return (
    <AuthProvider>
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route path="/privacy" element={<PrivacyPage />} />
        <Route path="/terms" element={<TermsPage />} />
        <Route path="/set-password" element={<SetPasswordPage />} />
        <Route path="/sso" element={<SsoPage />} />
        <Route
          element={
            <ProtectedRoute>
              <Layout />
            </ProtectedRoute>
          }
        >
          <Route path="/" element={<DashboardPage />} />
          <Route path="/change-password" element={<ChangePasswordPage />} />
          <Route path="/settings" element={<SettingsPage />} />
          <Route path="/changelog" element={<ChangelogPage />} />
          <Route path="/reports" element={<ReportsPage />} />
          <Route path="/planning" element={<PlanningPage />} />
          <Route
            path="/health"
            element={
              <ProtectedRoute roles={['Admin']}>
                <HealthPage />
              </ProtectedRoute>
            }
          />
          <Route
            path="/category-rules"
            element={
              <ProtectedRoute roles={['Admin']}>
                <CategoryRulesPage />
              </ProtectedRoute>
            }
          />
          <Route path="/accounts/:id" element={<AccountDetailPage />} />
          <Route
            path="/link"
            element={
              <ProtectedRoute roles={['Admin']}>
                <LinkAccountPage />
              </ProtectedRoute>
            }
          />
          <Route
            path="/link/callback"
            element={
              <ProtectedRoute roles={['Admin']}>
                <LinkCallbackPage />
              </ProtectedRoute>
            }
          />
          <Route
            path="/companies"
            element={
              <ProtectedRoute roles={['Admin', 'Manager']}>
                <CompaniesPage />
              </ProtectedRoute>
            }
          />
          <Route
            path="/users"
            element={
              <ProtectedRoute roles={['Admin']}>
                <UsersPage />
              </ProtectedRoute>
            }
          />
          <Route
            path="/logs"
            element={
              <ProtectedRoute roles={['Admin']}>
                <LogsPage />
              </ProtectedRoute>
            }
          />
          <Route
            path="/schedule"
            element={
              <ProtectedRoute roles={['Admin']}>
                <SchedulePage />
              </ProtectedRoute>
            }
          />
        </Route>
      </Routes>
    </AuthProvider>
  );
}
