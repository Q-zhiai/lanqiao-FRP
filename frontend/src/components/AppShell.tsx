import { Activity, Gamepad2, LayoutDashboard, LogOut, Menu, Plus, Server, Settings, Waypoints, X, Sparkles, StickyNote, HeartPulse, Palette } from 'lucide-react';
import { useCallback, useEffect, useState } from 'react';
import { NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import { useApiData } from '../hooks/useApiData';
import { api } from '../lib/api';
import { ADMIN_THEME_EVENT, ADMIN_THEME_STYLE_ID, applyAdminTheme } from '../lib/studioTheme';
import type { Overview } from '../types';
import { BrandMark, IconButton } from './ui';

const navGroups = [
  { label: '概览 · OVERVIEW', items: [{ to: '/', label: '概览', icon: LayoutDashboard, end: true }] },
  { label: '监控 · MONITOR', items: [{ to: '/tunnels', label: '隧道管理', icon: Waypoints, end: false }, { to: '/nodes', label: '节点管理', icon: Server, end: false }] },
  { label: '运营 · OPERATE', items: [{ to: '/activity', label: '活动日志', icon: Activity, end: false }, { to: '/play-admin', label: '游戏管理', icon: Gamepad2, end: false }, { to: '/studio', label: '设计工作室', icon: Palette, end: false }, { to: '/settings', label: '系统设置', icon: Settings, end: false }] },
];

const pageNames: Record<string, string> = { '/': '概览', '/tunnels': '隧道管理', '/activity': '活动日志', '/settings': '系统设置', '/play-admin': '游戏管理', '/nodes': '节点管理', '/studio': '设计工作室' };

/** 星云控制台外壳：粉蓝手账侧栏（E 稿）+ 分组导航 + 云朵健康度 / 便签 / 快捷操作 / 小云值班 */
export default function AppShell() {
  const { username, logout } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [menuOpen, setMenuOpen] = useState(false);
  const [now, setNow] = useState(new Date());
  const [site, setSite] = useState<any>(null);
  const loader = useCallback(() => api<Overview>('/api/overview?range=24h'), []);
  const { data } = useApiData(loader, 30000);

  useEffect(() => { setMenuOpen(false); }, [location.pathname]);
  useEffect(() => {
    const timer = window.setInterval(() => setNow(new Date()), 60000);
    return () => window.clearInterval(timer);
  }, []);
  useEffect(() => {
    let alive = true;
    if (!document.getElementById(ADMIN_THEME_STYLE_ID)) applyAdminTheme(undefined);
    const loadSite = () => {
      fetch('/api/studio/public/admin', { credentials: 'omit', cache: 'no-store' })
        .then((r) => (r.ok ? r.json() : null))
        .then((c) => { if (!alive || !c || typeof c !== 'object') return; applyAdminTheme(c.theme); setSite(c); })
        .catch(() => undefined);
    };
    loadSite();
    // 设计工作室发布 / 回滚管理端内容后即时重取主题色；刷新页面也会重新走这里
    window.addEventListener(ADMIN_THEME_EVENT, loadSite);
    return () => { alive = false; window.removeEventListener(ADMIN_THEME_EVENT, loadSite); };
  }, []);
  const sb = site?.sidebar || {};

  const handleLogout = async () => {
    await logout();
    navigate('/login', { replace: true });
  };

  const online = Boolean(data?.server.online);
  const pageTitle = location.pathname.startsWith('/tunnels/') ? '隧道配置' : pageNames[location.pathname] || '岚桥';
  return <div className="app-shell">
    <div className="nb-decor" aria-hidden="true"><span className="nb-cloud c1" /><span className="nb-cloud c2" /><span className="nb-cloud c3" /><span className="nb-star s1">✦</span><span className="nb-star s2">✧</span><span className="nb-star s3">♡</span><span className="nb-star s4">✦</span><span className="nb-petal p1" /><span className="nb-petal p2" /><span className="nb-petal p3" /></div>
    {menuOpen && <button className="mobile-scrim" aria-label="关闭导航" onClick={() => setMenuOpen(false)} />}
    <aside className={`sidebar ${menuOpen ? 'is-open' : ''}`}>
      <div className="sidebar-brand"><BrandMark /><IconButton className="sidebar-close" icon={X} label="关闭导航" onClick={() => setMenuOpen(false)} /></div>
      <nav className="main-nav" aria-label="主导航">
        {navGroups.map((group) => <div className="nav-group" key={group.label}>
          <div className="nav-group-label"><span>{group.label}</span></div>
          {group.items.map(({ to, label, icon: Icon, end }) => <NavLink key={to} to={to} end={end} className={({ isActive }) => isActive ? 'active' : ''}>
            <Icon strokeWidth={1.7} /><span>{label}</span><i aria-hidden="true" />
          </NavLink>)}
        </div>)}
      </nav>
      <div className={`nb-health ${online ? 'is-online' : ''}`}>
        <div className="nb-health-head"><b><CloudIcon /> {sb.healthTitle || '云朵健康度'}</b><em>LIVE</em></div>
        <div className="nb-health-main"><strong>{online ? '在线' : '等待'}</strong><span>{online ? '星云引擎运行正常' : '正在读取引擎状态'}<br />frps {data?.server.version || '—'}</span></div>
        <div className="nb-bar"><i style={{ width: online ? '96%' : '22%' }} /></div>
        <div className="nb-health-mini"><div><span>引擎状态</span><b>{online ? '运行中' : '未确认'}</b></div><div><span>当前连接</span><b>{data ? data.stats.conns : '—'}</b></div></div>
      </div>
      <div className="nb-sticky"><b><StickyNote size={13} /> 今日值班小贴士</b>{sb.tip || '高峰时段记得关注主节点的带宽～ 晚安前备份一次配置哦 ♪'}</div>
      <div className="nb-quick"><div className="nb-quick-title"><b><Sparkles size={13} /> 快捷操作</b><em>QUICK</em></div><div><button onClick={() => navigate('/tunnels?new=1')}>＋ 新建隧道</button><button onClick={() => navigate('/nodes')}>＋ 节点</button><button onClick={() => navigate('/activity')}>日志</button></div></div>
      <div className="nb-mascot"><span><img src="/nebula/anime-chibi2.jpg" alt="" /></span><p><b>{sb.mascotName || '小云在值班 ♪'}</b>{sb.mascotText || '有问题就点我哦～'}</p></div>
      <div className="sidebar-bottom">
        <div className="admin-row"><span className="admin-avatar">{username?.slice(0, 1).toUpperCase() || 'A'}</span><div><strong>{username || '管理员'}</strong><span>超级管理员</span></div><span className="admin-online"><HeartPulse size={11} /> ONLINE</span><IconButton icon={LogOut} label="退出登录" onClick={() => void handleLogout()} /></div>
      </div>
    </aside>
    <div className="workspace">
      <header className="mobile-header"><IconButton icon={Menu} label="打开导航" onClick={() => setMenuOpen(true)} /><BrandMark /><span className="mobile-page-title">{pageTitle}</span></header>
      <div className="workspace-utility">
        <div className="wu-crumb"><span>星云控制台</span><i>/</i><b>{pageTitle}</b></div>
        <div className="wu-search" aria-hidden="true">⌕ 搜索隧道 / 节点 / 日志…</div>
        <div className="wu-right">
          <span className={`wu-chip online ${online ? 'is-on' : ''}`}><i />{online ? '节点在线' : '等待引擎'} · {online ? '正常' : '—'}</span>
          <span className="wu-chip ver">✦ 新版本 v{data?.server.version || '2.22'}</span>
          <span className="wu-user"><b>{username?.slice(0, 1).toUpperCase() || 'A'}</b>{username || 'Admin'}</span>
          <time>{new Intl.DateTimeFormat('zh-CN', { month: 'numeric', day: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false }).format(now)}</time>
          <button className="wu-new" onClick={() => navigate('/tunnels?new=1')}><Plus size={14} />新建隧道</button>
        </div>
      </div>
      <main className="main-content"><Outlet /></main>
    </div>
  </div>;
}

function CloudIcon() {
  return <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="M17.5 19H8a5 5 0 1 1 1.1-9.87A6 6 0 0 1 20 11.5a3.75 3.75 0 0 1-2.5 7.5Z" /></svg>;
}
