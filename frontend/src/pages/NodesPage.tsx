import { useCallback, useState } from 'react';
import { RefreshCw, Server, Trash2, Plus } from 'lucide-react';
import { CopyButton, ErrorState, IconButton, LoadingBlock, PageHeader, Panel, PanelHeader, Button } from '../components/ui';
import { useApiData } from '../hooks/useApiData';
import { api, errorMessage, jsonBody } from '../lib/api';

interface NodeInfo {
  id: string; name: string; host: string; domain: string;
  bind_port: number; vhost_port: number; admin_port: number; relay_port: number;
  port_start: number; port_end: number;
  status: string; installed: boolean; created_at: string; last_seen: string; last_probe: string; last_error: string;
  install_cmd?: string; token?: string;
}
interface NodesData { nodes: NodeInfo[]; defaults: Record<string, any>; }

const statusLabel: Record<string, string> = {
  pending: '待放行', installed: '已安装 · 待探测', online: '在线', offline: '离线',
};
const statusColor: Record<string, string> = {
  pending: '#b7791f', installed: '#2b6cb0', online: '#0b7a56', offline: '#b33a2c',
};

export default function NodesPage() {
  const loader = useCallback(async (): Promise<NodesData> => api<NodesData>('/api/nodes'), []);
  const { data, error, loading, reload, refreshing } = useApiData(loader, 4000);
  const [form, setForm] = useState({ name: '', host: '', domain: '', bind_port: 7000, vhost_port: 18080, admin_port: 17500, relay_port: 18091, port_start: 20000, port_end: 29999 });
  const [created, setCreated] = useState<NodeInfo | null>(null);
  const [busy, setBusy] = useState('');
  const [formError, setFormError] = useState('');
  const [open, setOpen] = useState(false);

  const setField = (k: string, v: string | number) => setForm((f) => ({ ...f, [k]: v }));

  const create = async () => {
    setFormError('');
    setBusy('create');
    try {
      const res = await api<{ node: NodeInfo }>('/api/nodes', { method: 'POST', ...jsonBody({ ...form }) });
      setCreated(res.node);
      setOpen(false);
      setForm((f) => ({ ...f, name: '', host: '', domain: '' }));
      await reload();
    } catch (reason) { setFormError(errorMessage(reason, '创建节点失败')); }
    finally { setBusy(''); }
  };
  const del = async (id: string) => {
    if (!confirm('删除这个节点？（不会关闭云服务器，只是从平台移除）')) return;
    setBusy('del:' + id);
    try { await api('/api/nodes/' + id, { method: 'DELETE' }); if (created?.id === id) setCreated(null); await reload(); }
    catch (reason) { setFormError(errorMessage(reason)); }
    finally { setBusy(''); }
  };
  const probe = async (id: string) => {
    setBusy('probe:' + id);
    try { await api('/api/nodes/' + id + '/probe', { method: 'POST', ...jsonBody({}) }); await reload(); }
    catch (reason) { setFormError(errorMessage(reason)); }
    finally { setBusy(''); }
  };

  if (loading && !data) return <div className="page"><PageHeader eyebrow="平台设施" title="节点管理" description="正在读取节点…" /><LoadingBlock rows={4} /></div>;
  if (!data) return <div className="page"><PageHeader eyebrow="平台设施" title="节点管理" /><ErrorState error={error} retry={() => void reload()} /></div>;

  const inpt: React.CSSProperties = { width: '100%', padding: '9px 11px', border: '1px solid var(--line, rgba(20,60,45,.16))', borderRadius: 10, fontSize: 13, background: '#fff' };
  const lbl: React.CSSProperties = { display: 'block', fontSize: 11.5, color: 'var(--muted, #67857a)', margin: '0 0 4px' };

  return <div className="page nodes-page">
    <PageHeader eyebrow="平台设施" title="节点管理" description="云服务器只做 FRP 节点：输入公网 IP 生成安装命令 → 新机运行 → 去云厂商安全组放行 → 自动探测上线。"
      actions={<>
        <IconButton icon={RefreshCw} label="刷新节点" onClick={() => void reload()} />
        <Button icon={Plus} onClick={() => { setOpen((v) => !v); setCreated(null); }}>{open ? '收起表单' : '添加节点'}</Button>
      </>} />

    {open && <Panel className="node-form">
      <PanelHeader title="添加节点" meta="填公网 IP 与端口（默认即可）→ 生成命令 → 在新服务器上以 root 运行" />
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))', gap: 10 }}>
        <div><label style={lbl}>节点名称</label><input style={inpt} value={form.name} placeholder="如 node2 · 华东" onChange={(e) => setField('name', e.target.value)} /></div>
        <div><label style={lbl}>公网 IP *</label><input style={inpt} value={form.host} placeholder="如 1.2.3.4" onChange={(e) => setField('host', e.target.value)} /></div>
        <div><label style={lbl}>节点域名（可选，自动加 DNS 之前先手填）</label><input style={inpt} value={form.domain} placeholder="如 node2.example.com" onChange={(e) => setField('domain', e.target.value)} /></div>
        <div><label style={lbl}>FRP 控制端口</label><input style={inpt} type="number" value={form.bind_port} onChange={(e) => setField('bind_port', Number(e.target.value))} /></div>
        <div><label style={lbl}>HTTP 隧道端口</label><input style={inpt} type="number" value={form.vhost_port} onChange={(e) => setField('vhost_port', Number(e.target.value))} /></div>
        <div><label style={lbl}>管理 API 端口</label><input style={inpt} type="number" value={form.admin_port} onChange={(e) => setField('admin_port', Number(e.target.value))} /></div>
        <div><label style={lbl}>Relay 端口</label><input style={inpt} type="number" value={form.relay_port} onChange={(e) => setField('relay_port', Number(e.target.value))} /></div>
        <div><label style={lbl}>远程端口段 起</label><input style={inpt} type="number" value={form.port_start} onChange={(e) => setField('port_start', Number(e.target.value))} /></div>
        <div><label style={lbl}>远程端口段 止</label><input style={inpt} type="number" value={form.port_end} onChange={(e) => setField('port_end', Number(e.target.value))} /></div>
      </div>
      {formError && <p style={{ color: '#b33a2c', fontSize: 12 }}>{formError}</p>}
      <div style={{ marginTop: 12 }}><Button onClick={() => void create()} loading={busy === 'create'}>生成安装命令</Button></div>
    </Panel>}

    {created && <Panel className="node-created" style={{ borderColor: '#2fd39a' }}>
      <PanelHeader title={'节点已创建：' + created.name + '（' + created.host + '）'} meta="把下面这条命令粘贴到新服务器上（root）运行" action={<CopyButton value={created.install_cmd || ''} label="复制安装命令" showText />} />
      <pre style={{ background: '#12241e', color: '#d8f5e6', padding: 12, borderRadius: 10, fontSize: 12, overflowX: 'auto', whiteSpace: 'pre-wrap', wordBreak: 'break-all' }}>{created.install_cmd}</pre>
      <p style={{ fontSize: 12, color: 'var(--muted)' }}>运行前先去云厂商控制台 → 安全组 → 入方向放行：<b>TCP {created.bind_port}、TCP {created.vhost_port}、TCP {created.port_start}-{created.port_end}、UDP {created.port_start}-{created.port_end}</b>。放行后本页每 4 秒自动探测，通了会自动变「在线」。</p>
    </Panel>}

    {data.nodes.length === 0 ? <Panel><p style={{ color: 'var(--muted)', fontSize: 13 }}>还没有节点。点右上「添加节点」开始。</p></Panel> :
      <div style={{ display: 'grid', gap: 12 }}>
        {data.nodes.map((n) => (
          <Panel key={n.id} className="node-card">
            <div style={{ display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
              <span style={{ width: 34, height: 34, borderRadius: 10, background: 'var(--mint, #e4f7ee)', display: 'grid', placeItems: 'center' }}><Server size={18} /></span>
              <div style={{ flex: 1, minWidth: 160 }}>
                <b style={{ fontSize: 15 }}>{n.name}</b>
                <div style={{ fontSize: 12, color: 'var(--muted)' }} className="mono">{n.host}:{n.bind_port}{n.domain ? ' · ' + n.domain : ''}</div>
              </div>
              <span style={{ fontSize: 11.5, fontWeight: 700, color: statusColor[n.status] || '#555', border: '1px solid ' + (statusColor[n.status] || '#999'), borderRadius: 99, padding: '2px 10px' }}>{statusLabel[n.status] || n.status}</span>
              <Button variant="ghost" onClick={() => void probe(n.id)} loading={busy === 'probe:' + n.id}>立即探测</Button>
              <IconButton icon={Trash2} label="删除节点" onClick={() => void del(n.id)} />
            </div>
            <div style={{ fontSize: 11.5, color: 'var(--muted)', marginTop: 8, display: 'flex', gap: 16, flexWrap: 'wrap' }}>
              <span>控制端口 <b className="mono">{n.bind_port}</b></span>
              <span>HTTP 端口 <b className="mono">{n.vhost_port}</b></span>
              <span>管理 <b className="mono">{n.admin_port}</b></span>
              <span>Relay <b className="mono">{n.relay_port}</b></span>
              <span>端口段 <b className="mono">{n.port_start}-{n.port_end}</b></span>
              <span>最后探测：{n.last_probe || '—'}</span>
              {n.last_error && n.status !== 'online' && <span style={{ color: '#b7791f' }}>探测：{n.last_error}</span>}
            </div>
            {n.status === 'pending' && <p style={{ fontSize: 12, color: '#b7791f', margin: '8px 0 0' }}>等待：在新服务器上运行安装命令 → 并到云安全组放行 TCP {n.bind_port} / {n.vhost_port} / {n.port_start}-{n.port_end}（UDP 同段）。放行后会自动探测上线。</p>}
          </Panel>
        ))}
      </div>}
    {formError && <p style={{ color: '#b33a2c', fontSize: 12 }}>{formError}</p>}
    <p style={{ fontSize: 11, color: 'var(--muted)', marginTop: 10 }}>{refreshing ? '刷新中…' : '每 4 秒自动刷新'}</p>
  </div>;
}
