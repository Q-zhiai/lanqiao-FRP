import { ArrowLeft, Check, Download, Edit3, Globe2, KeyRound, Network, Plus, Radio, RefreshCw, TerminalSquare, Trash2 } from 'lucide-react';
import { useCallback, useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { useLocation, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import RuleDrawer from '../components/RuleDrawer';
import { TunnelAccessModal, tunnelConfigPath } from '../components/TunnelModals';
import { Button, ConfirmDialog, CopyButton, EmptyState, ErrorState, IconButton, LoadingBlock, Panel, PanelHeader, StatusBadge, Toggle } from '../components/ui';
import { useToast } from '../context/ToastContext';
import { useApiData } from '../hooks/useApiData';
import { api, errorMessage, jsonBody } from '../lib/api';
import { configSyncState } from '../lib/domain';
import { formatBytes, formatDate } from '../lib/format';
import type { RuleView, Settings, TunnelView } from '../types';

interface DetailData { tunnel: TunnelView; settings: Settings | null; config: string }
const syncMessage = '配置已更新，服务器将在 20 秒内自动同步';
const typeLabels = { http: 'HTTP', tcp: 'TCP', udp: 'UDP' };

export default function TunnelDetailPage() {
  const { id = '' } = useParams(); const navigate = useNavigate(); const location = useLocation(); const { show } = useToast();
  const [searchParams, setSearchParams] = useSearchParams();
  const [nameDraft, setNameDraft] = useState(''); const [nameSaving, setNameSaving] = useState(false);
  const [drawerOpen, setDrawerOpen] = useState(false); const [editingRule, setEditingRule] = useState<RuleView | null>(null);
  const [deletingRule, setDeletingRule] = useState<RuleView | null>(null);
  const [access, setAccess] = useState<TunnelView | null>(null); const [rotating, setRotating] = useState(false); const [deleting, setDeleting] = useState(false);
  const [busy, setBusy] = useState(''); const accessHandled = useRef(false);
  const [showToken, setShowToken] = useState(false);
  const loader = useCallback(async (): Promise<DetailData> => {
    const [tunnel, settings, config] = await Promise.all([
      api<TunnelView>(`/api/tunnels/${encodeURIComponent(id)}`), api<Settings>('/api/settings').catch(() => null), api<string>(`/api/tunnels/${encodeURIComponent(id)}/config`),
    ]);
    return { tunnel, settings, config };
  }, [id]);
  const { data, error, loading, reload } = useApiData(loader, 15000);
  useEffect(() => { if (data) setNameDraft(data.tunnel.name); }, [data?.tunnel.name]);
  const closeAccess = () => {
    setAccess(null);
    if (searchParams.has('access')) { const next = new URLSearchParams(searchParams); next.delete('access'); setSearchParams(next, { replace: true }); }
  };
  const openAccess = useCallback(async () => {
    if (!data) return; setBusy('access');
    try {
      const credentials = await api<Pick<TunnelView, 'agent_key' | 'install_url' | 'config_url'>>(`/api/tunnels/${data.tunnel.id}/access`);
      setAccess({ ...data.tunnel, ...credentials });
    } catch (reason) { show(errorMessage(reason, '读取接入命令失败，请稍后重试。'), 'error'); }
    finally { setBusy(''); }
  }, [data, show]);
  useEffect(() => {
    if (!data || searchParams.get('access') !== '1' || accessHandled.current) return;
    accessHandled.current = true;
    const initial = (location.state as { access?: TunnelView } | null)?.access;
    if (initial) setAccess({ ...data.tunnel, ...initial }); else void openAccess();
  }, [data, searchParams, location.state, openAccess]);

  const saveName = async () => {
    if (!data || nameSaving) return;
    const name = nameDraft.trim();
    if (!name) { setNameDraft(data.tunnel.name); show('主隧道名称不能为空', 'error'); return; }
    if (name === data.tunnel.name) { setNameDraft(name); return; }
    setNameSaving(true);
    try { await api(`/api/tunnels/${data.tunnel.id}`, { method: 'PATCH', ...jsonBody({ name }) }); show('主隧道名称已更新', 'success'); await reload(); }
    catch (reason) { setNameDraft(data.tunnel.name); show(errorMessage(reason), 'error'); }
    finally { setNameSaving(false); }
  };
  const nameKeys = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Enter') event.currentTarget.blur();
    if (event.key === 'Escape' && data) { setNameDraft(data.tunnel.name); event.currentTarget.blur(); }
  };
  const rotate = async () => {
    if (!data) return; setBusy('rotate');
    try { const result = await api<TunnelView>(`/api/tunnels/${data.tunnel.id}/rotate-key`, { method: 'POST', ...jsonBody({}) }); setRotating(false); setAccess(result); show('主隧道密钥已轮换，旧接入命令已失效', 'success'); await reload(); }
    catch (reason) { show(errorMessage(reason), 'error'); } finally { setBusy(''); }
  };
  const removeTunnel = async () => {
    if (!data) return; setBusy('delete');
    try { await api(`/api/tunnels/${data.tunnel.id}`, { method: 'DELETE' }); show('主隧道及其映射已删除', 'success'); navigate('/tunnels', { replace: true }); }
    catch (reason) { show(errorMessage(reason), 'error'); setBusy(''); }
  };
  const savedRule = () => { setDrawerOpen(false); setEditingRule(null); show(syncMessage, 'success'); void reload(); };
  const toggleRule = async (rule: RuleView) => {
    if (!data) return; setBusy(rule.id);
    try { await api(`/api/tunnels/${data.tunnel.id}/rules/${rule.id}`, { method: 'PATCH', ...jsonBody({ enabled: !rule.enabled }) }); show(syncMessage, 'success'); await reload(); }
    catch (reason) { show(errorMessage(reason), 'error'); } finally { setBusy(''); }
  };
  const removeRule = async () => {
    if (!data || !deletingRule) return; setBusy(deletingRule.id);
    try { await api(`/api/tunnels/${data.tunnel.id}/rules/${deletingRule.id}`, { method: 'DELETE' }); show(syncMessage, 'success'); setDeletingRule(null); await reload(); }
    catch (reason) { show(errorMessage(reason), 'error'); } finally { setBusy(''); }
  };

  if (loading && !data) return <div className="page"><LoadingBlock rows={7} /></div>;
  if (!data) return <div className="page"><ErrorState error={error} retry={() => void reload()} /></div>;
  const { tunnel } = data; const rules = tunnel.rules || []; const sync = configSyncState(tunnel);
  const previewConfig = showToken ? data.config : data.config.replace(/(auth\.token\s*=\s*)"[^"]*"/, '$1"••••••••••••••••（已隐藏）"');
  return <div className="page tunnel-detail-page">
    <div className="detail-back-row"><button onClick={() => navigate('/tunnels')}><ArrowLeft />返回隧道列表</button><span className="mono">{tunnel.id}</span></div>
    <header className="tunnel-detail-header"><div className="tunnel-detail-identity"><div className="editable-name"><input aria-label="主隧道名称" value={nameDraft} maxLength={64} disabled={nameSaving} onChange={(event) => setNameDraft(event.target.value)} onBlur={() => void saveName()} onKeyDown={nameKeys} /><Edit3 /></div><div><StatusBadge status={tunnel.status} /><span>{tunnel.hostname || tunnel.remote_addr || '等待服务器接入'}</span></div></div><div className="tunnel-detail-actions"><Button variant="secondary" size="small" icon={TerminalSquare} loading={busy === 'access'} onClick={() => void openAccess()}>接入命令</Button><a className="button button-secondary button-small" href={tunnelConfigPath(tunnel)} download="frpc.toml"><Download /><span>下载配置</span></a><IconButton icon={RefreshCw} label="刷新隧道" onClick={() => void reload()} /><IconButton icon={KeyRound} label="轮换主隧道密钥" onClick={() => setRotating(true)} /><IconButton icon={Trash2} label="删除主隧道" className="danger-icon" onClick={() => setDeleting(true)} /></div></header>
    <section className="tunnel-overview-strip" aria-label="主隧道概览"><div><span>规则数</span><strong>{tunnel.rules_count}</strong></div><div><span>在线规则</span><strong>{tunnel.active_rules}</strong></div><div><span>今日流量</span><strong>{formatBytes(tunnel.traffic_today)}</strong></div><div><span>当前连接</span><strong>{tunnel.cur_conns}</strong></div><div className="overview-config-hash"><span>配置哈希</span><strong className="mono">{tunnel.config_hash ? tunnel.config_hash.slice(0, 12) : '生成中'}</strong><CopyButton value={tunnel.config_hash} label="复制完整配置哈希" /></div><div className={`overview-sync is-${sync.state}`}><span>最近更新 · {formatDate(tunnel.config_updated_at, true)}</span><strong>{sync.state === 'synced' ? <Check /> : <RefreshCw />}{sync.label}</strong></div></section>
    <Panel className="rules-panel"><PanelHeader title="端口映射" meta={`${rules.length} 条 · 同一主隧道内可混合 HTTP、TCP 与 UDP`} action={<Button size="small" icon={Plus} onClick={() => { setEditingRule(null); setDrawerOpen(true); }}>添加映射</Button>} />
      {rules.length ? <div className="rule-list"><div className="rule-list-head"><span>映射 / 公网地址</span><span>本地目标</span><span>状态</span><span>连接 / 今日流量</span><span>启用</span><span>操作</span></div>{rules.map((rule) => {
        const Icon = rule.type === 'http' ? Globe2 : rule.type === 'tcp' ? Network : Radio;
        return <article className={`rule-row ${!rule.enabled ? 'is-disabled' : ''}`} key={rule.id}><div className="rule-identity"><span className={`tunnel-type-icon type-${rule.type}`}><Icon /></span><div><div><span className={`type-badge type-badge-${rule.type}`}>{typeLabels[rule.type]}</span><strong>{rule.name}</strong></div><div className="rule-public"><span className="mono" title={rule.public_url}>{rule.public_url || (rule.type === 'http' ? rule.domain : `端口 ${rule.remote_port}`)}</span><CopyButton value={rule.public_url || rule.domain} label={`复制 ${rule.name} 公网地址`} /></div></div></div><div className="rule-local" data-label="本地目标"><span className="mono">{rule.local_ip}:{rule.local_port}</span><small>{rule.type === 'http' ? rule.domain : `远程端口 ${rule.remote_port}`}</small></div><div className="rule-status" data-label="状态"><StatusBadge status={rule.status} />{rule.status_reason && <small title={rule.status_reason}>{rule.status_reason}</small>}</div><div className="rule-readings" data-label="连接 / 今日流量"><strong>{rule.cur_conns} 连接</strong><span>{formatBytes(rule.traffic_today)}</span></div><div className="rule-toggle" data-label="启用"><Toggle checked={rule.enabled} disabled={busy === rule.id} onChange={() => void toggleRule(rule)} label={rule.enabled ? `停用 ${rule.name}` : `启用 ${rule.name}`} /></div><div className="rule-actions"><IconButton icon={Edit3} label={`编辑 ${rule.name}`} size="small" onClick={() => { setEditingRule(rule); setDrawerOpen(true); }} /><IconButton icon={Trash2} label={`删除 ${rule.name}`} size="small" className="danger-icon" onClick={() => setDeletingRule(rule)} /></div></article>;
      })}</div> : <EmptyState compact icon={Network} title="还没有端口映射" description="添加 HTTP 自定义域名、TCP 或 UDP 端口，配置会自动写入下方 frpc.toml。" action={<Button size="small" icon={Plus} onClick={() => setDrawerOpen(true)}>添加第一条映射</Button>} />}
    </Panel>
    <Panel className="config-preview-panel"><PanelHeader title="frpc.toml 预览" meta="当前生成内容 · 仅包含已启用的映射" action={<div className="config-preview-actions"><button type="button" className="button button-ghost button-small" onClick={() => setShowToken((v) => !v)}>{showToken ? '隐藏密钥' : '显示密钥'}</button><CopyButton value={data.config} label="复制 frpc.toml" showText /><a className="button button-secondary button-small" href={tunnelConfigPath(tunnel)} download="frpc.toml"><Download /><span>下载</span></a></div>} /><div className="config-code"><div><span>CONFIG</span><span className="mono">sha256:{tunnel.config_hash.slice(0, 16)}…</span></div><pre><code>{previewConfig || '# 配置生成中'}</code></pre></div><div className="config-preview-foot"><span>保存映射后自动更新</span><span>服务器每 20 秒轮询配置哈希</span></div></Panel>
    {drawerOpen && <RuleDrawer tunnel={tunnel} rule={editingRule} settings={data.settings} onClose={() => { setDrawerOpen(false); setEditingRule(null); }} onSaved={savedRule} />}
    {access && <TunnelAccessModal tunnel={access} settings={data.settings} onClose={closeAccess} />}
    {rotating && <ConfirmDialog title={`轮换「${tunnel.name}」的密钥？`} description="旧接入命令会立即失效。服务器需要执行新命令或更新密钥，才能继续同步配置。" confirmLabel="轮换并生成命令" loading={busy === 'rotate'} onClose={() => setRotating(false)} onConfirm={() => void rotate()} />}
    {deleting && <ConfirmDialog title={`删除主隧道「${tunnel.name}」？`} description={`将同时删除 ${rules.length} 条端口映射，对应公网入口会停止服务。`} confirmLabel="删除主隧道" loading={busy === 'delete'} onClose={() => setDeleting(false)} onConfirm={() => void removeTunnel()} />}
    {deletingRule && <ConfirmDialog title={`删除映射「${deletingRule.name}」？`} description="删除后将从 frpc.toml 中移除，服务器会在 20 秒内自动同步。" loading={busy === deletingRule.id} onClose={() => setDeletingRule(null)} onConfirm={() => void removeRule()}><div className="delete-detail"><span className="mono">{deletingRule.public_url}</span><p>此操作不可撤销，请确认没有业务仍在使用这个入口。</p></div></ConfirmDialog>}
  </div>;
}
