import { Activity, Globe2, KeyRound, Pause, Play, RefreshCw, Search, Settings, Waypoints } from 'lucide-react';
import { useCallback, useEffect, useMemo, useState } from 'react';
import { Button, EmptyState, ErrorState, IconButton, LoadingBlock, PageHeader } from '../components/ui';
import { useApiData } from '../hooks/useApiData';
import { api } from '../lib/api';
import { actionLabel, formatDate, relativeTime } from '../lib/format';
import type { Activity as ActivityItem, ActivityCategory, ListResponse } from '../types';

const categories: Array<{ value: string; label: string }> = [{ value: '', label: '全部' }, { value: 'tunnel', label: '隧道' }, { value: 'gateway', label: '网关' }, { value: 'auth', label: '认证' }, { value: 'system', label: '系统' }];
const categoryLabels: Record<ActivityCategory, string> = { tunnel: '隧道', gateway: '网关', auth: '认证', system: '系统' };
const categoryIcons = { tunnel: Waypoints, gateway: Globe2, auth: KeyRound, system: Settings };

export default function ActivityPage() {
  const [category, setCategory] = useState(''); const [search, setSearch] = useState(''); const [auto, setAuto] = useState(true);
  const [visibleCount, setVisibleCount] = useState(20);
  const loader = useCallback(() => api<ListResponse<ActivityItem>>(`/api/activity?category=${encodeURIComponent(category)}&limit=100`), [category]);
  const { data, error, loading, updatedAt, reload } = useApiData(loader, auto ? 15000 : 0);
  const items = useMemo(() => (data?.items || []).filter((item) => `${actionLabel(item.action, item.category)} ${item.action} ${item.target} ${item.detail}`.toLowerCase().includes(search.trim().toLowerCase())), [data, search]);
  useEffect(() => { setVisibleCount(20); }, [category, search]);
  const shown = items.slice(0, visibleCount);
  return <div className="page activity-page">
    <PageHeader eyebrow="审计记录" title="动态" description="每一次配置变更与连接事件，都留下可追溯的时间刻度。" actions={<><Button variant="secondary" icon={auto ? Pause : Play} onClick={() => setAuto((value) => !value)}>{auto ? '暂停刷新' : '自动刷新'}</Button><IconButton icon={RefreshCw} label="刷新动态" onClick={() => void reload()} /></>} />
    <div className="activity-tools"><div className="chip-filter" aria-label="按分类筛选">{categories.map((item) => <button className={category === item.value ? 'active' : ''} onClick={() => setCategory(item.value)} key={item.value} aria-pressed={category === item.value}>{item.label}</button>)}</div><div className="search-box activity-search"><Search /><input value={search} onChange={(event) => setSearch(event.target.value)} placeholder="搜索动作、对象或详情" aria-label="搜索动态" /></div></div>
    <div className="activity-meta"><span>显示 {items.length} 条记录</span><span>{auto ? '每 15 秒自动刷新' : '自动刷新已暂停'}{updatedAt && ` · ${updatedAt.toLocaleTimeString('zh-CN', { hour12: false })} 更新`}</span></div>
    {loading && !data ? <LoadingBlock rows={7} /> : error && !data ? <ErrorState error={error} retry={() => void reload()} /> : items.length ? <><div className="activity-timeline">{shown.map((item) => {
      const Icon = categoryIcons[item.category] || Activity;
      const label = actionLabel(item.action, item.category);
      const internalTarget = /^[tr]_/.test(item.target || '');
      return <article className="activity-entry" key={item.id}><div className="activity-time"><time>{relativeTime(item.ts)}</time><span>{formatDate(item.ts, true)}</span></div><div className={`activity-marker category-${item.category}`}><Icon /></div><div className="activity-card"><div><span className={`category-tag category-${item.category}`}>{categoryLabels[item.category] || item.category}</span><h2>{label}</h2></div>{!internalTarget && item.target && <strong>{item.target}</strong>}{item.detail && item.detail !== label && <p>{item.detail}</p>}</div></article>;
    })}</div>{items.length > visibleCount && <div className="activity-more"><Button variant="secondary" size="small" onClick={() => setVisibleCount((n) => n + 20)}>加载更多 · 还有 {items.length - visibleCount} 条</Button></div>}</> : <EmptyState icon={Activity} title={search || category ? '没有匹配的动态' : '时间线还很安静'} description={search || category ? '调整分类或搜索关键词，查看其他审计记录。' : '登录、主隧道接入与映射变更后，记录会出现在这里。'} action={(search || category) ? <Button variant="secondary" onClick={() => { setSearch(''); setCategory(''); }}>查看全部动态</Button> : undefined} />}
  </div>;
}
