import { Activity, ArrowUpRight, CircleGauge, Clock3, Cpu, HardDrive, MemoryStick, Plus, RefreshCw, Server, Waypoints } from 'lucide-react';
import { useCallback, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import TopologyGraph from '../components/TopologyGraph';
import TrafficChart from '../components/TrafficChart';
import { Button, EmptyState, ErrorState, IconButton, LoadingBlock, PageHeader, Panel, PanelHeader, StatusDot, TextLink } from '../components/ui';
import { useAuth } from '../context/AuthContext';
import { useApiData } from '../hooks/useApiData';
import { api } from '../lib/api';
import { actionLabel, formatBytes, formatDate, formatDuration, formatNumber, greeting, relativeTime } from '../lib/format';
import type { Overview } from '../types';

type Range = '24h' | '7d' | '30d';
const rangeLabels: Array<{ value: Range; label: string }> = [{ value: '24h', label: '24 小时' }, { value: '7d', label: '7 天' }, { value: '30d', label: '30 天' }];

function HostMeter({ icon: Icon, label, used, total, value }: { icon: typeof Cpu; label: string; used: number; total?: number; value: string }) {
  const percentage = total ? Math.min(100, Math.max(0, used / total * 100)) : Math.min(100, Math.max(0, used));
  return <div className="host-meter"><div className="host-meter-label"><span><Icon />{label}</span><strong>{value}</strong></div><div className="meter-track" role="progressbar" aria-label={label} aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(percentage)}><span style={{ width: `${percentage}%` }} /></div></div>;
}

export default function OverviewPage() {
  const { username } = useAuth();
  const navigate = useNavigate();
  const [range, setRange] = useState<Range>('24h');
  const loader = useCallback(() => api<Overview>(`/api/overview?range=${range}`), [range]);
  const { data, error, loading, refreshing, updatedAt, reload } = useApiData(loader, 10000);

  if (loading && !data) return <div className="page overview-page"><PageHeader title={`${greeting()}，${username || '管理员'}`} description="正在读取主隧道、映射与实时流量。" /><LoadingBlock rows={6} /></div>;
  if (!data) return <div className="page"><PageHeader title="总览" /><ErrorState error={error} retry={() => void reload()} /></div>;

  const { stats, server, host } = data;
  const pulseTunnels = [...data.tunnels].sort((a, b) => Number(b.status === 'online') - Number(a.status === 'online') || b.traffic_today - a.traffic_today).slice(0, 4);
  return <div className="page overview-page">
    <PageHeader eyebrow="网络仪器 / 实时读数" title={`${greeting()}，${username || '管理员'}`} description="所有连接与流量，都在此刻清晰发生。" actions={<>
      <div className={`system-pill ${server.online ? 'is-online' : ''}`}><StatusDot status={server.online ? 'online' : 'offline'} pulse /><span>{server.online ? '系统运行正常' : '数据面待连接'}</span></div>
      <Button icon={Plus} onClick={() => navigate('/tunnels?new=1')}>新建隧道</Button>
    </>} />
    {Boolean(error) && <div className="inline-notice">自动刷新暂未成功，当前显示最近一次数据。<button onClick={() => void reload()}>立即重试</button></div>}
    <div className="overview-grid">
      <div className="overview-primary">
        <section className="metric-strip" aria-label="核心指标">
          <div className="metric-item metric-featured"><div className="metric-label"><Server />在线隧道</div><div className="metric-value">{stats.tunnels_online}<small>/ {stats.tunnels_total}</small></div><span className="metric-foot">{stats.tunnels_total ? `${Math.round(stats.tunnels_online / stats.tunnels_total * 100)}% 可用` : '等待主隧道接入'}</span></div>
          <div className="metric-item"><div className="metric-label"><Waypoints />映射总数</div><div className="metric-value">{stats.rules_total}<small>/ {stats.rules_active} 在线</small></div><span className="metric-foot">{stats.rules_total - stats.rules_active} 条未运行</span></div>
          <div className="metric-item metric-wide"><div className="metric-label"><Activity />今日流量</div><div className="metric-value metric-bytes">{formatBytes(stats.traffic_today_total)}</div><span className="metric-foot">入 {formatBytes(stats.traffic_today_in)} · 出 {formatBytes(stats.traffic_today_out)}</span></div>
          <div className="metric-item"><div className="metric-label"><CircleGauge />当前连接</div><div className="metric-value">{formatNumber(stats.conns)}</div><span className="metric-foot live-reading"><i />实时读数</span></div>
        </section>

        <Panel className="traffic-panel">
          <PanelHeader title="流量轨迹" meta={<span>{rangeLabels.find((item) => item.value === range)?.label}内的入站与出站</span>} action={<div className="segmented" aria-label="流量时间范围">{rangeLabels.map((item) => <button key={item.value} className={range === item.value ? 'active' : ''} onClick={() => setRange(item.value)} aria-pressed={range === item.value}>{item.label}</button>)}</div>} />
          <TrafficChart data={data.series || []} range={range} />
          <div className="chart-footer"><span><i />每 10 秒同步一次，不可见时暂停</span><span>{updatedAt ? `更新于 ${updatedAt.toLocaleTimeString('zh-CN', { hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false })}` : '等待同步'}</span><IconButton icon={RefreshCw} label="刷新总览" size="small" onClick={() => void reload()} className={refreshing ? 'is-refreshing' : ''} /></div>
        </Panel>

        <Panel className="pulse-panel">
          <PanelHeader title="隧道脉搏" meta={`${pulseTunnels.length} / ${data.tunnels.length} 条`} action={<TextLink onClick={() => navigate('/tunnels')}>查看全部</TextLink>} />
          {pulseTunnels.length ? <div className="pulse-list">{pulseTunnels.map((tunnel) => <Link to={`/tunnels/${tunnel.id}`} className="pulse-row" key={tunnel.id}>
            <span className="tunnel-type-icon"><Server /></span><div className="pulse-name"><strong>{tunnel.name}</strong><span className="mono">{tunnel.hostname || tunnel.remote_addr || tunnel.id}</span></div><div className="pulse-node"><span>{tunnel.rules_count} 条映射</span><small>{tunnel.status === 'online' ? '传输中' : tunnel.status === 'disabled' ? '已停用' : '等待连接'}</small></div><div className="pulse-conns"><strong>{formatNumber(tunnel.cur_conns)}</strong><span>连接</span></div><div className="pulse-traffic"><strong>{formatBytes(tunnel.traffic_today)}</strong><span>今日</span></div><StatusDot status={tunnel.status} pulse /><ArrowUpRight className="pulse-arrow" />
          </Link>)}</div> : <EmptyState icon={Waypoints} compact title="还没有隧道脉搏" description="创建第一条隧道，让内网服务在公网拥有清晰入口。" action={<Button size="small" icon={Plus} onClick={() => navigate('/tunnels?new=1')}>新建隧道</Button>} />}
        </Panel>
      </div>
      <aside className="overview-aside">
        <Panel className="topology-panel">
          <PanelHeader title="实时拓扑" meta={<span className="live-label"><i />LIVE</span>} />
          {data.topology.nodes.length ? <TopologyGraph gateway={data.topology.gateway} nodes={data.topology.nodes} /> : <div className="topology-invite"><TopologyGraph gateway={data.topology.gateway} nodes={[]} /><EmptyState icon={Server} compact title="轨道等待主隧道" description="接入第一台服务器后，连接路径会在这里亮起。" action={<Button size="small" variant="secondary" onClick={() => navigate('/tunnels?new=1')}>新建隧道</Button>} /></div>}
          <div className="topology-foot"><span>公网入口</span><i /><span>frps 核心</span><i /><span>{data.topology.nodes.length} 个主隧道</span></div>
        </Panel>

        <Panel className="host-panel">
          <PanelHeader title="主机" meta={`${host.cores} 核 · 已运行 ${formatDuration(host.uptime_sec)}`} action={<span className="host-load">LOAD {host.load1.toFixed(2)}</span>} />
          <div className="host-meters">
            <HostMeter icon={Cpu} label="CPU" used={host.cpu_pct} value={`${host.cpu_pct.toFixed(1)}%`} />
            <HostMeter icon={MemoryStick} label="内存" used={host.mem_used} total={host.mem_total} value={`${formatBytes(host.mem_used)} / ${formatBytes(host.mem_total)}`} />
            <HostMeter icon={HardDrive} label="磁盘" used={host.disk_used} total={host.disk_total} value={`${formatBytes(host.disk_used)} / ${formatBytes(host.disk_total)}`} />
          </div>
          <div className="host-note"><Clock3 /><span>2C2G 资源预算内，轻量控制面持续观测。</span></div>
        </Panel>

        <Panel className="recent-panel">
          <PanelHeader title="最近动态" action={<IconButton icon={ArrowUpRight} label="查看全部动态" size="small" onClick={() => navigate('/activity')} />} />
          {data.recent.length ? <div className="recent-list">{data.recent.slice(0, 4).map((item) => <div className="recent-item" key={item.id}>
            <span className={`recent-symbol category-${item.category}`}><Activity /></span><div><strong>{actionLabel(item.action, item.category)}<time title={formatDate(item.ts, true)}>{relativeTime(item.ts)}</time></strong><p>{item.detail && item.detail !== actionLabel(item.action, item.category) ? item.detail : item.target}</p></div>
          </div>)}</div> : <EmptyState compact icon={Activity} title="还没有动态" description="主隧道与映射变更会记录在这里。" />}
        </Panel>
      </aside>
    </div>
  </div>;
}
