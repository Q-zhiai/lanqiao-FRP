import { Activity, Download, Gamepad2, LayoutDashboard, LogOut, Menu, Plus, Settings, Waypoints, X } from 'lucide-react';
import { useCallback, useEffect, useState } from 'react';
import { NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import { useApiData } from '../hooks/useApiData';
import { api } from '../lib/api';
import type { Overview } from '../types';
import { BrandMark, IconButton, StatusDot } from './ui';

const navigation = [
  { to: '/', label: '总览', icon: LayoutDashboard, end: true },
  { to: '/tunnels', label: '隧道', icon: Waypoints },
  { to: '/activity', label: '动态', icon: Activity },
  { to: '/play', label: '玩家门户', icon: Download },
  { to: '/play-admin', label: '联机管理', icon: Gamepad2 },
  { to: '/settings', label: '设置', icon: Settings },
];

const pageNames: Record<string, string> = { '/': '总览', '/tunnels': '隧道', '/activity': '动态', '/settings': '设置', '/play-admin': '联机管理', '/play': '玩家门户' };

export default function AppShell() {
  const { username, logout } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [menuOpen, setMenuOpen] = useState(false);
  const [now, setNow] = useState(new Date());
  const loader = useCallback(() => api<Overview>('/api/overview?range=24h'), []);
  const { data } = useApiData(loader, 30000);

  useEffect(() => { setMenuOpen(false); }, [location.pathname]);
  useEffect(() => {
    const timer = window.setInterval(() => setNow(new Date()), 60000);
    return () => window.clearInterval(timer);
  }, []);

  const handleLogout = async () => {
    await logout();
    navigate('/login', { replace: true });
  };

  return <div className="app-shell">
    {menuOpen && <button className="mobile-scrim" aria-label="关闭导航" onClick={() => setMenuOpen(false)} />}
    <aside className={`sidebar ${menuOpen ? 'is-open' : ''}`}>
      <div className="sidebar-brand"><BrandMark dark /><span>个人隧道控制台</span><IconButton className="sidebar-close" icon={X} label="关闭导航" onClick={() => setMenuOpen(false)} /></div>
      <div className="sidebar-caption"><span>CONTROL DESK</span><span className="sidebar-caption-line" /></div>
      <nav className="main-nav" aria-label="主导航">
        {navigation.map(({ to, label, icon: Icon, end }) => <NavLink key={to} to={to} end={end} className={({ isActive }) => isActive ? 'active' : ''}>
          <Icon strokeWidth={1.6} /><span>{label}</span><i aria-hidden="true" />
        </NavLink>)}
      </nav>
      <div className="sidebar-instrument" aria-hidden="true">
        <svg viewBox="0 0 190 90"><path d="M8 70C38 70 35 20 72 20s33 50 63 50 26-35 47-35" /><path d="M8 77C48 77 39 30 74 30s32 47 61 47 27-35 47-35" /><circle cx="73" cy="20" r="3" /><circle cx="135" cy="70" r="3" /></svg>
        <span>内网与公网之间，只保留必要的路径。</span>
      </div>
      <div className="sidebar-bottom">
        <div className="engine-status">
          <div><span className="engine-icon"><StatusDot status={data?.server.online ? 'online' : 'unknown'} pulse /></span><div><strong>岚桥引擎</strong><span>{data?.server.online ? `frps ${data.server.version}` : '正在等待状态'}</span></div></div>
          <span className="engine-state">{data?.server.online ? '运行中' : '未确认'}</span>
        </div>
        <div className="admin-row"><span className="admin-avatar">{username?.slice(0, 1).toUpperCase() || 'A'}</span><div><strong>{username || '管理员'}</strong><span>唯一管理员</span></div><IconButton icon={LogOut} label="退出登录" onClick={() => void handleLogout()} /></div>
      </div>
    </aside>
    <div className="workspace">
      <header className="mobile-header"><IconButton icon={Menu} label="打开导航" onClick={() => setMenuOpen(true)} /><BrandMark /><span className="mobile-page-title">{location.pathname.startsWith('/tunnels/') ? '隧道配置' : pageNames[location.pathname]}</span></header>
      <div className="workspace-utility"><span>{location.pathname.startsWith('/tunnels/') ? '隧道配置' : pageNames[location.pathname] || '岚桥'}<i /></span><time>{new Intl.DateTimeFormat('zh-CN', { month: 'long', day: 'numeric', weekday: 'short', hour: '2-digit', minute: '2-digit', hour12: false }).format(now)}</time><button onClick={() => navigate('/tunnels?new=1')}><Plus />新建隧道</button></div>
      <main className="main-content"><Outlet /></main>
    </div>
  </div>;
}
