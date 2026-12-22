import { ArrowUpRight, Download, Edit3, KeyRound, MoreHorizontal, Plus, RefreshCw, Search, Server, TerminalSquare, Trash2, Waypoints } from 'lucide-react';
import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { TunnelAccessModal, TunnelFormModal, tunnelConfigPath } from '../components/TunnelModals';
import { Button, ConfirmDialog, CopyButton, EmptyState, ErrorState, IconButton, LoadingBlock, PageHeader, StatusBadge } from '../components/ui';
import { useToast } from '../context/ToastContext';
import { useApiData } from '../hooks/useApiData';
import { api, errorMessage, jsonBody } from '../lib/api';
import { configSyncState } from '../lib/domain';
import { formatBytes, formatDate, relativeTime } from '../lib/format';
import type { ListResponse, Settings, TunnelView } from '../types';

interface TunnelData { tunnels: TunnelView[]; settings: Settings | null }

export default function TunnelsPage() {
  const navigate = useNavigate(); const { show } = useToast();
  const [searchParams, setSearchParams] = useSearchParams();
  const [search, setSearch] = useState(searchParams.get('search') || '');
  const [formOpen, setFormOpen] = useState(searchParams.get('new') === '1');
  const [editing, setEditing] = useState<TunnelView | null>(null);
  const [access, setAccess] = useState<TunnelView | null>(null);
  const [rotating, setRotating] = useState<TunnelView | null>(null);
  const [deleting, setDeleting] = useState<TunnelView | null>(null);
  const [busy, setBusy] = useState('');
  const loader = useCallback(async (): Promise<TunnelData> => {
    const [result, settings] = await Promise.all([api<ListResponse<TunnelView>>('/api/tunnels'), api<Settings>('/api/settings').catch(() => null)]);
    return { tunnels: result.items, settings };
  }, []);
  const { data, error, loading, reload } = useApiData(loader, 15000);
  useEffect(() => { if (searchParams.get('new') === '1') { setEditing(null); setFormOpen(true); } }, [searchParams]);
  const closeForm = () => {
    setFormOpen(false); setEditing(null);
    if (searchParams.has('new')) { const next = new URLSearchParams(searchParams); next.delete('new'); setSearchParams(next, { replace: true }); }
  };
  const openAccess = async (tunnel: TunnelView) => {
    setBusy(tunnel.id);
    try {
      const credentials = await api<Pick<TunnelView, 'agent_key' | 'install_url' | 'config_url'>>(`/api/tunnels/${tunnel.id}/access`);
      setAccess({ ...tunnel, ...credentials });
    } catch (reason) { show(errorMessage(reason, '读取接入命令失败，请稍后重试。'), 'error'); }
    finally { setBusy(''); }
  };
  const rotate = async () => {
    if (!rotating) return; setBusy(rotating.id);
    try {
      const result = await api<TunnelView>(`/api/tunnels/${rotating.id}/rotate-key`, { method: 'POST', ...jsonBody({}) });
      setRotating(null); setAccess(result); show('主隧道密钥已轮换，旧接入命令已失效', 'success'); await reload();
    } catch (reason) { show(errorMessage(reason), 'error'); }
    finally { setBusy(''); }
  };
  const remove = async () => {
    if (!deleting) return; setBusy(deleting.id);
    try { await api(`/api/tunnels/${deleting.id}`, { method: 'DELETE' }); show(`主隧道「${deleting.name}」已删除`, 'success'); setDeleting(null); await reload(); }
    catch (reason) { show(errorMessage(reason), 'error'); } finally { setBusy(''); }
  };
  const filtered = useMemo(() => (data?.tunnels || []).filter((tunnel) => `${tunnel.name} ${tunnel.note} ${tunnel.hostname || ''} ${tunnel.remote_addr || ''}`.toLowerCase().includes(search.trim().toLowerCase())), [data, search]);
  if (loading && !data) return <div className="page"><PageHeader title="隧道" description="正在读取主隧道与服务器状态。" /><LoadingBlock rows={5} /></div>;
  if (!data) return <div className="page"><PageHeader title="隧道" /><ErrorState error={error} retry={() => void reload()} /></div>;
  return <div className="page tunnels-page tunnels-v2-page">
    <PageHeader eyebrow="服务器入口" title="隧道" description="一台服务器，一份专属配置，多条清晰的端口映射。" actions={<><IconButton icon={RefreshCw} label="刷新主隧道" onClick={() => void reload()} /><Button icon={Plus} onClick={() => { setEditing(null); setFormOpen(true); }}>新建隧道</Button></>} />
    {data.tunnels.length > 0 && <><div className="tunnel-toolbar tunnel-toolbar-v2"><div className="search-box"><Search /><input value={search} onChange={(event) => setSearch(event.target.value)} placeholder="搜索名称、备注或服务器" aria-label="搜索主隧道" />{search && <button onClick={() => setSearch('')} aria-label="清空搜索">×</button>}</div><span className="tunnel-toolbar-note">配置变更后，服务器 20 秒内自动同步</span></div><div className="list-summary"><span><strong>{filtered.length}</strong> 个主隧道{filtered.length !== data.tunnels.length && `，共 ${data.tunnels.length} 个`}</span><span>HTTP / TCP / UDP 可在同一主隧道内混合配置</span></div></>}
    {filtered.length ? <div className="main-tunnel-grid">{filtered.map((tunnel) => {
      const sync = configSyncState(tunnel);
      return <article className={`main-tunnel-card ${tunnel.online ? 'is-online' : ''}`} key={tunnel.id}>
        <div className="main-tunnel-head"><div className="main-tunnel-title"><span className="main-tunnel-icon"><Server /></span><div><Link to={`/tunnels/${tunnel.id}`}><h2>{tunnel.name}</h2></Link><p>{tunnel.hostname || '等待服务器上报主机名'}</p></div></div><StatusBadge status={tunnel.status} /></div>
        {tunnel.note && <p className="main-tunnel-note">{tunnel.note}</p>}
        <div className="server-facts"><span><small>远端地址</small><strong className="mono">{tunnel.remote_addr || '尚未连接'}</strong></span><span><small>frpc 版本</small><strong className="mono">{tunnel.version || '未知'}</strong></span><span><small>最后活跃</small><strong title={formatDate(tunnel.last_seen_at, true)}>{relativeTime(tunnel.last_seen_at)}</strong></span></div>
        <div className="rule-mix" aria-label="映射统计"><span><b>{tunnel.rules_count}</b> 条映射</span><div><i className="rule-mix-http">HTTP {tunnel.http_count}</i><i className="rule-mix-tcp">TCP {tunnel.tcp_count}</i><i className="rule-mix-udp">UDP {tunnel.udp_count}</i></div></div>
        <div className="main-tunnel-readings"><div><strong>{formatBytes(tunnel.traffic_today)}</strong><span>今日流量</span></div><div><strong>{tunnel.cur_conns}</strong><span>当前连接</span></div><div><strong>{tunnel.active_rules}<small> / {tunnel.rules_count}</small></strong><span>在线规则</span></div></div>
        <div className={`config-sync-line is-${sync.state}`}><span className="mono" title={tunnel.config_hash}>#{tunnel.config_hash ? tunnel.config_hash.slice(0, 10) : '生成中'}</span><CopyButton value={tunnel.config_hash} label="复制配置哈希" /><i /><span>{sync.label}</span></div>
        <div className="main-tunnel-actions"><Link className="button button-primary button-small" to={`/tunnels/${tunnel.id}`}>进入配置<ArrowUpRight /></Link><Button variant="secondary" size="small" icon={TerminalSquare} disabled={busy === tunnel.id} onClick={() => void openAccess(tunnel)}>接入命令</Button><a className="icon-button icon-button-normal" aria-label={`下载 ${tunnel.name} frpc.toml`} title="下载 frpc.toml" href={tunnelConfigPath(tunnel)} download="frpc.toml"><Download /></a><details className="more-menu"><summary className="icon-button icon-button-normal" aria-label={`${tunnel.name} 更多操作`} title="更多操作"><MoreHorizontal /></summary><div><button onClick={() => { setEditing(tunnel); setFormOpen(true); }}><Edit3 />改名与备注</button><button onClick={() => setRotating(tunnel)}><KeyRound />轮换密钥</button><button className="danger-text" onClick={() => setDeleting(tunnel)}><Trash2 />删除主隧道</button></div></details></div>
      </article>;
    })}</div> : data.tunnels.length ? <EmptyState icon={Search} title="没有符合条件的主隧道" description="试试其他名称、备注或服务器地址。" action={<Button variant="secondary" onClick={() => setSearch('')}>清除搜索</Button>} /> : <EmptyState icon={Waypoints} title="为第一台服务器建立主隧道" description="一个主隧道 = 一台服务器，可包含多条端口映射。创建后即可获取专属 frpc 配置与接入命令。" action={<Button icon={Plus} onClick={() => setFormOpen(true)}>新建隧道</Button>} />}
    {formOpen && <TunnelFormModal tunnel={editing} onClose={closeForm} onCreated={(tunnel) => { closeForm(); void reload(); navigate(`/tunnels/${tunnel.id}?access=1`, { state: { access: tunnel } }); }} onEdited={() => { show('主隧道信息已更新', 'success'); closeForm(); void reload(); }} />}
    {access && <TunnelAccessModal tunnel={access} settings={data.settings} onClose={() => setAccess(null)} />}
    {rotating && <ConfirmDialog title={`轮换「${rotating.name}」的密钥？`} description="旧接入命令会立即失效。服务器需要执行新命令或更新密钥，才能继续同步配置。" confirmLabel="轮换并生成命令" loading={busy === rotating.id} onClose={() => setRotating(null)} onConfirm={() => void rotate()} />}
    {deleting && <ConfirmDialog title={`删除主隧道「${deleting.name}」？`} description={`将同时删除其下 ${deleting.rules_count} 条端口映射，对应公网入口会停止服务。`} confirmLabel={`删除主隧道与 ${deleting.rules_count} 条映射`} loading={busy === deleting.id} onClose={() => setDeleting(null)} onConfirm={() => void remove()}><div className="delete-detail"><span>{deleting.hostname || deleting.name}</span><p>此操作不可撤销。历史流量与审计记录按服务端策略保留。</p></div></ConfirmDialog>}
  </div>;
}
