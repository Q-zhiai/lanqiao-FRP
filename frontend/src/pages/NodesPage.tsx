import { useCallback, useState } from 'react';
import { Cloud, Plus, RadioTower, RefreshCw, Server, ShieldCheck, Sparkles, SquareTerminal, Trash2 } from 'lucide-react';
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
/** 主题色状态胶囊：粉蓝底 + 深色文字，保证小字号也清楚可读 */
const statusTone: Record<string, string> = {
  pending: 'node-status-pending', installed: 'node-status-installed', online: 'node-status-online', offline: 'node-status-offline',
};

const guideSteps = [
  { tone: 'pink', icon: SquareTerminal, step: 'STEP 01', title: '生成安装命令', text: '点右上「添加节点」，填好公网 IP 与端口，再复制生成的安装命令。' },
  { tone: 'blue', icon: ShieldCheck, step: 'STEP 02', title: '去云安全组放行', text: '登录云厂商控制台 → 安全组 → 入方向，放行页面提示的 TCP / UDP 端口。' },
  { tone: 'lilac', icon: RadioTower, step: 'STEP 03', title: '自动探测上线', text: '在新服务器以 root 运行命令，本页每 4 秒探测一次，通过后自动亮起「在线」。' },
];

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

  if (loading && !data) return <div className="page nodes-page"><PageHeader eyebrow="平台设施" title="节点管理" description="正在读取节点…" /><LoadingBlock rows={4} /></div>;
  if (!data) return <div className="page nodes-page"><PageHeader eyebrow="平台设施" title="节点管理" /><ErrorState error={error} retry={() => void reload()} /></div>;

  return <div className="page nodes-page">
    <PageHeader eyebrow="平台设施" title="节点管理" description="云服务器只做 FRP 节点：输入公网 IP 生成安装命令 → 新机运行 → 去云厂商安全组放行 → 自动探测上线。"
      actions={<>
        <IconButton icon={RefreshCw} label="刷新节点" onClick={() => void reload()} />
        <Button icon={Plus} onClick={() => { setOpen((v) => !v); setCreated(null); }}>{open ? '收起表单' : '添加节点'}</Button>
      </>} />

    {open && <Panel className="node-form">
      <PanelHeader title="添加节点" meta="填公网 IP 与端口（默认即可）→ 生成命令 → 在新服务器上以 root 运行" />
      <div className="node-form-grid">
        <div><label className="node-label" htmlFor="node-name">节点名称</label><input id="node-name" className="node-input" value={form.name} placeholder="如 node2 · 华东" onChange={(e) => setField('name', e.target.value)} /></div>
        <div><label className="node-label" htmlFor="node-host">公网 IP *</label><input id="node-host" className="node-input" value={form.host} placeholder="如 1.2.3.4" onChange={(e) => setField('host', e.target.value)} /></div>
        <div><label className="node-label" htmlFor="node-domain">节点域名（可选，自动加 DNS 之前先手填）</label><input id="node-domain" className="node-input" value={form.domain} placeholder="如 node2.example.com" onChange={(e) => setField('domain', e.target.value)} /></div>
        <div><label className="node-label" htmlFor="node-bind">FRP 控制端口</label><input id="node-bind" className="node-input" type="number" value={form.bind_port} onChange={(e) => setField('bind_port', Number(e.target.value))} /></div>
        <div><label className="node-label" htmlFor="node-vhost">HTTP 隧道端口</label><input id="node-vhost" className="node-input" type="number" value={form.vhost_port} onChange={(e) => setField('vhost_port', Number(e.target.value))} /></div>
        <div><label className="node-label" htmlFor="node-admin">管理 API 端口</label><input id="node-admin" className="node-input" type="number" value={form.admin_port} onChange={(e) => setField('admin_port', Number(e.target.value))} /></div>
        <div><label className="node-label" htmlFor="node-relay">Relay 端口</label><input id="node-relay" className="node-input" type="number" value={form.relay_port} onChange={(e) => setField('relay_port', Number(e.target.value))} /></div>
        <div><label className="node-label" htmlFor="node-port-start">远程端口段 起</label><input id="node-port-start" className="node-input" type="number" value={form.port_start} onChange={(e) => setField('port_start', Number(e.target.value))} /></div>
        <div><label className="node-label" htmlFor="node-port-end">远程端口段 止</label><input id="node-port-end" className="node-input" type="number" value={form.port_end} onChange={(e) => setField('port_end', Number(e.target.value))} /></div>
      </div>
      {formError && <p className="node-error" role="alert">{formError}</p>}
      <div className="node-form-foot"><Button onClick={() => void create()} loading={busy === 'create'}>生成安装命令</Button></div>
    </Panel>}

    {created && <Panel className="node-created">
      <PanelHeader title={'节点已创建：' + created.name + '（' + created.host + '）'} meta="把下面这条命令粘贴到新服务器上（root）运行" action={<CopyButton value={created.install_cmd || ''} label="复制安装命令" showText />} />
      <pre className="node-cmd">{created.install_cmd}</pre>
      <p className="node-created-note">运行前先去云厂商控制台 → 安全组 → 入方向放行：<b>TCP {created.bind_port}、TCP {created.vhost_port}、TCP {created.port_start}-{created.port_end}、UDP {created.port_start}-{created.port_end}</b>。放行后本页每 4 秒自动探测，通了会自动变「在线」。</p>
    </Panel>}

    {data.nodes.length === 0 ? <Panel className="nodes-empty"><p>还没有节点。点右上「添加节点」开始，下面的三步小贴士会带你走完上线流程。</p></Panel> :
      <div className="nodes-list">
        {data.nodes.map((n) => (
          <Panel key={n.id} className={'node-card node-' + n.status}>
            <div className="node-card-main">
              <span className="node-ico"><Server size={19} /></span>
              <div className="node-id">
                <b>{n.name}</b>
                <div className="node-addr mono">{n.host}:{n.bind_port}{n.domain ? ' · ' + n.domain : ''}</div>
              </div>
              <span className={'node-status ' + (statusTone[n.status] || '')}><i aria-hidden="true" />{statusLabel[n.status] || n.status}</span>
              <div className="node-actions">
                <Button variant="ghost" className="node-probe" onClick={() => void probe(n.id)} loading={busy === 'probe:' + n.id}>立即探测</Button>
                <IconButton icon={Trash2} label="删除节点" onClick={() => void del(n.id)} />
              </div>
            </div>
            <div className="node-meta">
              <span>控制端口 <b className="mono">{n.bind_port}</b></span>
              <span>HTTP 端口 <b className="mono">{n.vhost_port}</b></span>
              <span>管理 <b className="mono">{n.admin_port}</b></span>
              <span>Relay <b className="mono">{n.relay_port}</b></span>
              <span>端口段 <b className="mono">{n.port_start}-{n.port_end}</b></span>
              <span>最后探测：{n.last_probe || '—'}</span>
              {n.last_error && n.status !== 'online' && <span className="node-err">探测：{n.last_error}</span>}
            </div>
            {n.status === 'pending' && <p className="node-pending">等待：在新服务器上运行安装命令 → 并到云安全组放行 TCP {n.bind_port} / {n.vhost_port} / {n.port_start}-{n.port_end}（UDP 同段）。放行后会自动探测上线。</p>}
          </Panel>
        ))}
      </div>}

    {data.nodes.length <= 2 && <section className="nodes-guide" aria-labelledby="nodes-guide-title">
      <div className="ng-head">
        <span className="ng-cloud" aria-hidden="true"><Cloud size={20} /></span>
        <div>
          <b id="nodes-guide-title">节点小贴士</b>
          <span>新节点从 0 到上线，只差这三步 ♪</span>
        </div>
        <em className="ng-tag"><Sparkles size={11} /> 手账 · 新手指引</em>
      </div>
      <ol className="ng-steps">
        {guideSteps.map(({ tone, icon: Icon, step, title, text }) => (
          <li className={'ng-step ng-step-' + tone} key={step}>
            <span className="ng-ico" aria-hidden="true"><Icon size={18} /></span>
            <div><i>{step}</i><b>{title}</b><p>{text}</p></div>
          </li>
        ))}
      </ol>
      <p className="ng-foot"><Sparkles size={13} />放行后无需手动刷新，探测通过会自动变「在线」；节点超过 2 个时这张小贴士会自动收起。</p>
    </section>}

    {formError && <p className="node-error" role="alert">{formError}</p>}
    <p className="nodes-refresh">{refreshing ? '刷新中…' : '每 4 秒自动刷新'}</p>
  </div>;
}
