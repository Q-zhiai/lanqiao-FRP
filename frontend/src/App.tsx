import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import AppShell from './components/AppShell';
import { BrandMark } from './components/ui';
import { AuthProvider, useAuth } from './context/AuthContext';
import { ToastProvider } from './context/ToastContext';
import ActivityPage from './pages/ActivityPage';
import LoginPage from './pages/LoginPage';
import PlayAdminPage from './pages/PlayAdminPage';
import NodesPage from './pages/NodesPage';
import OverviewPage from './pages/OverviewPage';
import SettingsPage from './pages/SettingsPage';
import StudioPage from './pages/StudioPage';
import TunnelDetailPage from './pages/TunnelDetailPage';
import TunnelsPage from './pages/TunnelsPage';

function SessionLoading() {
  return <div className="session-loading"><BrandMark /><div className="session-loading-line"><span /></div><p>正在校准你的控制台</p></div>;
}

function Protected() {
  const { username, loading } = useAuth();
  if (loading) return <SessionLoading />;
  return username ? <AppShell /> : <Navigate to="/login" replace />;
}

function LoginRoute() {
  const { username, loading } = useAuth();
  if (loading) return <SessionLoading />;
  return username ? <Navigate to="/" replace /> : <LoginPage />;
}

export default function App() {
  return <BrowserRouter><ToastProvider><AuthProvider><Routes>
    <Route path="/login" element={<LoginRoute />} />
    <Route element={<Protected />}>
      <Route path="/" element={<OverviewPage />} />
      <Route path="/tunnels" element={<TunnelsPage />} />
      <Route path="/tunnels/:id" element={<TunnelDetailPage />} />
      <Route path="/activity" element={<ActivityPage />} />
      <Route path="/settings" element={<SettingsPage />} />
      <Route path="/play-admin" element={<PlayAdminPage />} />
      <Route path="/nodes" element={<NodesPage />} />
      <Route path="/studio" element={<StudioPage />} />
    </Route>
    <Route path="*" element={<Navigate to="/" replace />} />
  </Routes></AuthProvider></ToastProvider></BrowserRouter>;
}
