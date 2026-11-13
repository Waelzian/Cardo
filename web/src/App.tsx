import { useEffect } from 'react';
import { Navigate, Route, Routes, useLocation, useNavigate } from 'react-router-dom';
import { Spin } from 'antd';
import { useSession, useSetupStatus } from './hooks';
import SetupPage from './pages/SetupPage';
import LoginPage from './pages/LoginPage';
import AdminLayout from './pages/AdminLayout';
import DashboardPage from './pages/DashboardPage';
import SettingsPage from './pages/SettingsPage';

export default function App() {
  const location = useLocation();
  const navigate = useNavigate();
  const setup = useSetupStatus();
  const session = useSession();

  useEffect(() => {
    if (!setup.data) {
      return;
    }

    if (!setup.data.initialized && location.pathname !== '/setup') {
      navigate('/setup', { replace: true });
      return;
    }

    if (setup.data.initialized && location.pathname === '/setup') {
      navigate(session.data ? '/admin' : '/login', { replace: true });
    }
  }, [setup.data, session.data, location.pathname, navigate]);

  if (setup.isLoading || session.isLoading) {
    return (
      <div className="centered-page">
        <Spin size="large" />
      </div>
    );
  }

  const fallback = setup.data?.initialized
    ? session.data
      ? '/admin'
      : '/login'
    : '/setup';

  return (
    <Routes>
      <Route path="/setup" element={<SetupPage />} />
      <Route path="/login" element={<LoginPage />} />
      <Route
        path="/admin"
        element={session.data ? <AdminLayout /> : <Navigate to="/login" replace />}
      >
        <Route index element={<DashboardPage />} />
        <Route path="settings" element={<SettingsPage />} />
      </Route>
      <Route path="*" element={<Navigate to={fallback} replace />} />
    </Routes>
  );
}
