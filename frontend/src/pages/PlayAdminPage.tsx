import { Activity, Gamepad2, Megaphone, RefreshCw, Search, Upload, Users } from 'lucide-react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { Button, PageHeader, Panel, PanelHeader } from '../components/ui';

const BASE = '/api/play-admin';

interface PlayUpdate { id: number; version: string; file_name: string; size: number; sha256: string; notes: string; created_at: string }
interface PlayOverview { users: number; banned: number; online: number; open_rooms: number; total_rooms: number; active_relays: number; connections_total: number; connections_served_total: number; bytes_total: number; latest_update: PlayUpdate | null; time: string }
interface PlayUser { id: number; email: string; nickname: string; friend_code: string; created_at: string; banned: boolean; online: boolean; last_seen: string; connections: number; connections_served: number; rooms_created: number; bytes_up: number; bytes_down: number; bytes_served: number; bytes_total: number }
interface PlayRoom { code: string; name: string; game: string; max_players: number; host_id: number; host_nickname: string; host_email: string; created_at: string; closed: boolean; members: number; relay_online: boolean }

type Tab = 'users' | 'rooms' | 'updates';

async function playApi<T>(path: string, opts: RequestInit = {}): Promise<T> {
  const headers = new Headers(opts.headers);
  if (opts.body && typeof opts.body === 'string') headers.set('Content-Type', 'application/json');
  let res: Response;
  try { res = await fetch(BASE + path, { ...opts, headers, credentials: 'same-origin' }); }
  catch { throw new Error('无法连接联机管理接口（请检查 lanqiao-play 服务是否运行）'); }
  const text = await res.text();
  let payload: unknown = null;
  if (text) { try { payload = JSON.parse(text); } catch { payload = text; } }
  if (!res.ok) {
    const p = payload as { error?: string | { message?: string }; message?: string } | string | null;
    const msg = typeof p === 'string' ? p : typeof p?.error === 'string' ? p.error : p?.error?.message || p?.message || `请求失败（${res.status}）`;
    throw new Error(msg);
  }
  return payload as T;
}

const fmtSize = (n: number) => {
  const v = Number(n || 0);
  if (v >= 1073741824) return (v / 1073741824).toFixed(2) + ' GB';
  if (v >= 1048576) return (v / 1048576).toFixed(1) + ' MB';
  if (v >= 1024) return (v / 1024).toFixed(1) + ' KB';
  return v + ' B';
};
const fmtTime = (s?: string) => {
  if (!s) return '—';
  try { const d = new Date(s); if (isNaN(d.getTime())) return s; return d.toLocaleString('zh-CN', { hour12: false }); } catch { return s; }
};

/** 仅移动端显示的手账风提示：表格可左右滑动；桌面端由 CSS display:none 隐藏，不影响表格结构与数据 */
function SwipeHint() {
  return <div className="playadmin-swipe-hint" aria-hidden="true"><i>←</i><span>左右滑动查看完整表格</span><i>→</i></div>;
}

export default function PlayAdminPage() {
  const [overview, setOverview] = useState<PlayOverview | null>(null);
  const [users, setUsers] = useState<PlayUser[]>([]);
  const [rooms, setRooms] = useState<PlayRoom[]>([]);
  const [updates, setUpdates] = useState<PlayUpdate[]>([]);
  const [tab, setTab] = useState<Tab>('users');
  const [query, setQuery] = useState('');
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);
  const [busy, setBusy] = useState('');
  const [toast, setToast] = useState('');
  const [version, setVersion] = useState('');
  const [notes, setNotes] = useState('');
  const fileRef = useRef<HTMLInputElement | null>(null);
  const toastTimer = useRef<number | null>(null);

  const showToast = (m: string) => { setToast(m); if (toastTimer.current) window.clearTimeout(toastTimer.current); toastTimer.current = window.setTimeout(() => setToast(''), 2600); };

  const loadAll = useCallback(async (silent = false) => {
    if (!silent) setLoading(true);
    try {
      const [ov, us, rm, up] = await Promise.all([
        playApi<PlayOverview>('/overview'),
        playApi<{ users: PlayUser[] }>(`/users?q=${encodeURIComponent(query.trim())}`),
        playApi<{ rooms: PlayRoom[] }>('/rooms'),
        playApi<{ updates: PlayUpdate[] }>('/updates'),
      ]);
      setOverview(ov); setUsers(us.users || []); setRooms(rm.rooms || []); setUpdates(up.updates || []);
      setError('');
    } catch (e) { if (!silent) setError((e as Error).message); }
    finally { if (!silent) setLoading(false); }
  }, [query]);

  useEffect(() => { void loadAll(); }, [loadAll]);
  useEffect(() => {
    const t = window.setInterval(() => { if (document.visibilityState === 'visible') void loadAll(true); }, 15000);
    return () => window.clearInterval(t);
  }, [loadAll]);

  const toggleBan = async (u: PlayUser) => {
    if (!window.confirm(u.banned ? `解封用户 ${u.email}？` : `封禁用户 ${u.email}？封禁后其会话立即失效、无法登录联机。`)) return;
    setBusy('ban' + u.id);
    try { await playApi(`/users/${u.id}/ban`, { method: 'POST', body: JSON.stringify({ banned: !u.banned }) }); showToast(u.banned ? '已解封' : '已封禁'); await loadAll(true); }
    catch (e) { showToast((e as Error).message); }
    finally { setBusy(''); }
  };

  const closeRoom = async (r: PlayRoom) => {
    if (!window.confirm(`关闭房间 ${r.code}（${r.name}）？房间内所有连接会被断开。`)) return;
    setBusy('room' + r.code);
    try { await playApi(`/rooms/${encodeURIComponent(r.code)}/close`, { method: 'POST' }); showToast('房间已关闭'); await loadAll(true); }
    catch (e) { showToast((e as Error).message); }
    finally { setBusy(''); }
  };

  const upload = async () => {
    if (!version.trim()) { showToast('请填写版本号，例如 v0.1.1'); return; }
    const f = fileRef.current?.files?.[0];
    if (!f) { showToast('请选择安装包（zip）'); return; }
    const fd = new FormData();
    fd.append('version', version.trim()); fd.append('notes', notes); fd.append('file', f);
    setBusy('upload');
    try {
      const r = await playApi<{ version: string; size: number }>('/updates', { method: 'POST', body: fd });
      showToast(`已上传 ${r.version}（${fmtSize(r.size)}）`);
      setVersion(''); setNotes(''); if (fileRef.current) fileRef.current.value = '';
      await loadAll(true);
    } catch (e) { showToast((e as Error).message); }
    finally { setBusy(''); }
  };

  const pushUpdate = async () => {
    if (!window.confirm('把最新客户端版本推送给所有在线客户端？')) return;
    setBusy('push');
    try { const r = await playApi<{ version: string; pushed: number }>('/updates/push', { method: 'POST' }); showToast(`已推送 ${r.version} 给 ${r.pushed} 个在线连接`); }
    catch (e) { showToast((e as Error).message); }
    finally { setBusy(''); }
  };

  return <div className="page playadmin-page">
    <PageHeader eyebrow="岚桥联机 · LANQIAO PLAY" title="联机管理" description="管理《我的世界》联机用户、房间与客户端版本推送。数据来自联机服务端 lanqiao-play。"
      actions={<Button variant="secondary" icon={RefreshCw} loading={loading} onClick={() => void loadAll()}>刷新</Button>} />
    {error && <div className="form-alert" role="alert" style={{ marginBottom: 14 }}>{error} <button className="link-button" onClick={() => void loadAll()}>重试</button></div>}

    <div className="playadmin-stats">
      <div><span>注册用户</span><strong>{overview ? overview.users : '–'}</strong></div>
      <div><span>当前在线</span><strong>{overview ? overview.online : '–'}</strong></div>
      <div><span>开放房间</span><strong>{overview ? overview.open_rooms : '–'}</strong></div>
      <div><span>中转中房间</span><strong>{overview ? overview.active_relays : '–'}</strong></div>
      <div><span>累计联机连接</span><strong>{overview ? overview.connections_total : '–'}</strong></div>
      <div><span>累计中转流量</span><strong>{overview ? fmtSize(overview.bytes_total) : '–'}</strong></div>
      <div><span>已封禁</span><strong>{overview ? overview.banned : '–'}</strong></div>
    </div>

    <div className="playadmin-tabs">
      <button type="button" className={tab === 'users' ? 'active' : ''} onClick={() => setTab('users')}><Users size={14} /> 用户</button>
      <button type="button" className={tab === 'rooms' ? 'active' : ''} onClick={() => setTab('rooms')}><Gamepad2 size={14} /> 房间</button>
      <button type="button" className={tab === 'updates' ? 'active' : ''} onClick={() => setTab('updates')}><Megaphone size={14} /> 客户端更新 / 推送</button>
    </div>

    {tab === 'users' && <Panel className="playadmin-panel">
      <PanelHeader title="注册用户与用量" meta="连接 = 成员连入次数；被连 = 作为房主被连接次数" />
      <div className="playadmin-toolbar">
        <div className="search-box"><Search size={14} /><input value={query} onChange={(e) => setQuery(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') void loadAll(); }} placeholder="搜索邮箱 / 昵称 / 好友码" aria-label="搜索联机用户" /></div>
        <Button variant="secondary" size="small" onClick={() => void loadAll()}>搜索</Button>
      </div>
      <SwipeHint />
      <div className="playadmin-table-wrap"><table className="playadmin-table">
        <thead><tr><th>ID</th><th>邮箱</th><th>昵称</th><th>好友码</th><th>状态</th><th>连接</th><th>中转流量</th><th>建房</th><th>最后活跃</th><th>注册时间</th><th></th></tr></thead>
        <tbody>
          {users.length === 0 ? <tr><td colSpan={11} className="muted">还没有注册用户。客户端注册后会出现在这里。</td></tr> : users.map((u) => <tr key={u.id}>
            <td className="mono">{u.id}</td>
            <td className="mono">{u.email}</td>
            <td>{u.nickname}</td>
            <td className="mono">{u.friend_code}</td>
            <td>{u.banned ? <span className="badge off">已封禁</span> : u.online ? <span className="badge">在线</span> : <span className="badge off">离线</span>}</td>
            <td title={`成员连接 ${u.connections} 次 / 作为房主被连 ${u.connections_served} 次`}>{u.connections} <span className="muted">/ {u.connections_served}</span></td>
            <td title={`上传 ${fmtSize(u.bytes_up)} · 下载 ${fmtSize(u.bytes_down)}${u.bytes_served ? ` · 作为房主转发 ${fmtSize(u.bytes_served)}` : ''}`}>{fmtSize(u.bytes_total)}</td>
            <td>{u.rooms_created}</td>
            <td className="muted">{fmtTime(u.last_seen)}</td>
            <td className="muted">{fmtTime(u.created_at)}</td>
            <td><Button variant="secondary" size="small" loading={busy === 'ban' + u.id} onClick={() => void toggleBan(u)}>{u.banned ? '解封' : '封禁'}</Button></td>
          </tr>)}
        </tbody>
      </table></div>
    </Panel>}

    {tab === 'rooms' && <Panel className="playadmin-panel">
      <PanelHeader title="联机房间" meta="最近 100 个（含已关闭）" />
      <SwipeHint />
      <div className="playadmin-table-wrap"><table className="playadmin-table">
        <thead><tr><th>房间码</th><th>房间名</th><th>房主</th><th>人数</th><th>中转</th><th>状态</th><th>创建时间</th><th></th></tr></thead>
        <tbody>
          {rooms.length === 0 ? <tr><td colSpan={8} className="muted">还没有房间。房主在客户端创建房间后会出现在这里。</td></tr> : rooms.map((r) => <tr key={r.code}>
            <td className="mono"><strong>{r.code}</strong></td>
            <td>{r.name}</td>
            <td>{r.host_nickname} <span className="muted">{r.host_email}</span></td>
            <td>{r.members}/{r.max_players}</td>
            <td>{r.relay_online ? <span className="badge">在线</span> : <span className="badge off">离线</span>}</td>
            <td>{r.closed ? <span className="badge off">已关闭</span> : <span className="badge">开放中</span>}</td>
            <td className="muted">{fmtTime(r.created_at)}</td>
            <td>{!r.closed && <Button variant="secondary" size="small" loading={busy === 'room' + r.code} onClick={() => void closeRoom(r)}>关闭</Button>}</td>
          </tr>)}
        </tbody>
      </table></div>
    </Panel>}

    {tab === 'updates' && <>
      <Panel className="playadmin-panel">
        <PanelHeader title="上传客户端新版本" meta="传完可立即推送给在线客户端" />
        <div className="playadmin-upform">
          <label htmlFor="playadmin-ver">版本号 *</label>
          <input id="playadmin-ver" type="text" value={version} onChange={(e) => setVersion(e.target.value)} placeholder="例如 v0.1.1（要大于客户端当前版本才会触发更新提示）" />
          <label htmlFor="playadmin-notes">更新说明</label>
          <textarea id="playadmin-notes" value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="本次更新了什么（可选）" rows={2} />
          <label htmlFor="playadmin-file">客户端安装包 *</label>
          <input id="playadmin-file" ref={fileRef} type="file" accept=".zip,.exe" />
        </div>
        <div className="playadmin-actions">
          <Button icon={Upload} loading={busy === 'upload'} onClick={() => void upload()}>上传版本</Button>
          <Button variant="secondary" icon={Megaphone} loading={busy === 'push'} onClick={() => void pushUpdate()}>推送给在线客户端</Button>
          <span className="muted">更新包需为「内容在根目录」的 zip（解压后即 LanqiaoPlay.exe 等）。</span>
        </div>
      </Panel>
      <Panel className="playadmin-panel">
        <PanelHeader title="已上传版本" meta="最新在上；推送使用最新一条" />
        <SwipeHint />
        <div className="playadmin-table-wrap"><table className="playadmin-table">
          <thead><tr><th>版本</th><th>文件</th><th>大小</th><th>SHA256</th><th>更新说明</th><th>上传时间</th></tr></thead>
          <tbody>
            {updates.length === 0 ? <tr><td colSpan={6} className="muted">还没有上传过客户端版本。</td></tr> : updates.map((u, i) => <tr key={u.id}>
              <td><strong>{u.version}</strong>{i === 0 && <span className="badge" style={{ marginLeft: 6 }}>最新</span>}</td>
              <td className="mono">{u.file_name}</td>
              <td>{fmtSize(u.size)}</td>
              <td className="mono" title={u.sha256}>{u.sha256.slice(0, 12)}…</td>
              <td className="muted" style={{ maxWidth: 280, whiteSpace: 'pre-wrap' }}>{u.notes || '—'}</td>
              <td className="muted">{fmtTime(u.created_at)}</td>
            </tr>)}
          </tbody>
        </table></div>
      </Panel>
    </>}

    {toast && <div className="playadmin-toast" role="status">{toast}</div>}
    <div className="playadmin-foot muted"><Activity size={12} /> 联机服务端：<code>https://play.example.com</code> · 管理接口由主面板服务端代理（/api/play-admin → 127.0.0.1:18090）</div>
  </div>;
}
