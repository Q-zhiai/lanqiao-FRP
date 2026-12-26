import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { CircleAlert, Crop, ImagePlus, LoaderCircle, RefreshCw, RotateCcw, Save, Send, Sparkles, Trash2, Upload, X } from 'lucide-react';
import { ADMIN_THEME_EVENT } from '../lib/studioTheme';

interface Field { path: string; label: string; type: string; group: string; hint?: string; min?: number; max?: number }
interface SiteMeta { name: string; title: string; description: string; fields: Field[]; defaults: Record<string, unknown>; draftUpdatedAt?: string; publishedAt?: string }
interface DocResp extends SiteMeta { draft: Record<string, any>; published: Record<string, any>; history: string[] }
interface MediaItem { name: string; url: string; size?: number; width?: number; height?: number }

async function jfetch<T>(url: string, init?: RequestInit): Promise<T> {
  const r = await fetch(url, { credentials: 'include', ...init, headers: { ...(init?.body instanceof FormData ? {} : { 'Content-Type': 'application/json' }), ...(init?.headers || {}) } });
  const text = await r.text();
  if (!r.ok) { let msg = text; try { msg = JSON.parse(text)?.error?.message || text; } catch { /* keep text */ } throw new Error(msg || ('HTTP ' + r.status)); }
  return text ? JSON.parse(text) : ({} as T);
}

function getPath(obj: any, path: string): any { return path.split('.').reduce((o, k) => (o == null ? undefined : o[k]), obj); }
function setPath(obj: any, path: string, value: any): any {
  const keys = path.split('.'); const next = Array.isArray(obj) ? [...obj] : { ...(obj || {}) }; let cur = next;
  keys.forEach((k, i) => { if (i === keys.length - 1) cur[k] = value; else { cur[k] = Array.isArray(cur[k]) ? [...cur[k]] : { ...(cur[k] || {}) }; cur = cur[k]; } });
  return next;
}
function fmtTime(s?: string) { if (!s) return '—'; const d = new Date(s); return isNaN(d.getTime()) ? s : d.toLocaleString('zh-CN', { hour12: false }); }
const fieldDomId = (path: string) => 'st-' + path.replace(/[^a-zA-Z0-9_-]/g, '-');

/** 设计工作室：可视化编辑用户端 / 管理端文案、主题、媒体图片与裁剪、发布回滚 */
export default function StudioPage() {
  const [sites, setSites] = useState<SiteMeta[]>([]);
  const [site, setSite] = useState('user');
  const [doc, setDoc] = useState<DocResp | null>(null);
  const [content, setContent] = useState<any>({});
  const [dirty, setDirty] = useState(false);
  const [busy, setBusy] = useState('');
  const [msg, setMsg] = useState('');
  const [err, setErr] = useState('');
  const [media, setMedia] = useState<MediaItem[]>([]);
  const [pickerFor, setPickerFor] = useState<string | null>(null);
  const [cropItem, setCropItem] = useState<MediaItem | null>(null);
  const [version, setVersion] = useState('');
  const msgTimer = useRef<number | null>(null);

  const clearMsgTimer = () => { if (msgTimer.current) { window.clearTimeout(msgTimer.current); msgTimer.current = null; } };
  const flash = (m: string) => { setMsg(m); setErr(''); clearMsgTimer(); msgTimer.current = window.setTimeout(() => { setMsg(''); msgTimer.current = null; }, 3600); };
  const closeMsg = () => { clearMsgTimer(); setMsg(''); };
  const fail = (e: unknown) => { clearMsgTimer(); setMsg(''); setErr(e instanceof Error ? e.message : String(e)); };
  useEffect(() => () => clearMsgTimer(), []);
  useEffect(() => {
    if (!pickerFor) return;
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') setPickerFor(null); };
    document.addEventListener('keydown', onKey);
    return () => document.removeEventListener('keydown', onKey);
  }, [pickerFor]);

  const loadMedia = useCallback(async () => {
    try { const r = await jfetch<{ items: MediaItem[] }>('/api/studio/media'); setMedia(r.items || []); } catch (e) { /* media optional */ }
  }, []);

  const loadDoc = useCallback(async (name: string) => {
    try {
      clearMsgTimer(); setMsg(''); setErr(''); const r = await jfetch<DocResp>('/api/studio/content/' + name);
      setDoc(r); setContent(r.draft || {}); setDirty(false); setVersion('');
    } catch (e) { fail(e); }
  }, []);

  useEffect(() => {
    (async () => {
      try { const r = await jfetch<{ sites: SiteMeta[] }>('/api/studio/sites'); setSites(r.sites || []); } catch (e) { fail(e); }
      loadMedia();
    })();
  }, [loadMedia]);
  useEffect(() => { void loadDoc(site); }, [site, loadDoc]);

  const groups = useMemo(() => {
    const out: { name: string; fields: Field[] }[] = [];
    for (const f of doc?.fields || []) { let g = out.find((x) => x.name === f.group); if (!g) { g = { name: f.group, fields: [] }; out.push(g); } g.fields.push(f); }
    return out;
  }, [doc]);
  /** 当前草稿里与线上版本不同的字段数：发布前一眼看清改了哪些 */
  const changedCount = useMemo(() => {
    if (!doc) return 0;
    return (doc.fields || []).filter((f) => JSON.stringify(getPath(content, f.path)) !== JSON.stringify(getPath(doc.published, f.path))).length;
  }, [doc, content]);
  const isChanged = (path: string) => !!doc && JSON.stringify(getPath(content, path)) !== JSON.stringify(getPath(doc.published, path));

  const updateValue = (path: string, value: any) => { setContent((prev: any) => setPath(prev, path, value)); setDirty(true); };
  /** 移动端分区 chip：平滑滚到对应分组，尊重 prefers-reduced-motion */
  const jumpToGroup = (index: number) => {
    const el = document.getElementById('st-group-' + index);
    if (!el) return;
    const reduce = typeof window.matchMedia === 'function' && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    el.scrollIntoView({ behavior: reduce ? 'auto' : 'smooth', block: 'start' });
  };

  const saveDraft = async (silent = false) => {
    setBusy('save'); setErr('');
    try { const r = await jfetch<DocResp>('/api/studio/content/' + site, { method: 'PUT', body: JSON.stringify({ content }) }); setDoc((d) => d ? { ...d, ...r } : d); setDirty(false); if (!silent) flash('草稿已保存'); }
    catch (e) { fail(e); throw e; } finally { setBusy(''); }
  };
  const publish = async () => {
    setBusy('publish'); setErr('');
    try {
      // 先把草稿落盘，再发布；整个过程 busy 始终为 publish，避免按钮中途“解禁”被连点
      const saved = await jfetch<DocResp>('/api/studio/content/' + site, { method: 'PUT', body: JSON.stringify({ content }) });
      setDoc((d) => d ? { ...d, ...saved } : d); setDirty(false);
      const r = await jfetch<DocResp>('/api/studio/content/' + site + '/publish', { method: 'POST', body: '{}' });
      setDoc((d) => d ? { ...d, ...r, history: r.history || d.history } : d); setContent(r.draft); setDirty(false); flash('已发布上线，刷新对应页面即可看到');
      if (site === 'admin') window.dispatchEvent(new Event(ADMIN_THEME_EVENT));
    } catch (e) { fail(e); } finally { setBusy(''); }
  };
  const rollback = async () => {
    if (!version) { setErr('请先选择一个历史版本'); return; }
    setBusy('rollback'); setErr('');
    try { const r = await jfetch<DocResp>('/api/studio/content/' + site + '/rollback', { method: 'POST', body: JSON.stringify({ version }) }); setDoc((d) => d ? { ...d, ...r } : d); setContent(r.draft); setDirty(false); flash('已回滚到 ' + version); if (site === 'admin') window.dispatchEvent(new Event(ADMIN_THEME_EVENT)); }
    catch (e) { fail(e); } finally { setBusy(''); }
  };
  const onUpload = async (files: FileList | null) => {
    if (!files || !files[0]) return;
    setBusy('upload'); setErr('');
    try { const fd = new FormData(); fd.append('file', files[0]); const r = await jfetch<MediaItem>('/api/studio/media/upload', { method: 'POST', body: fd }); flash('已上传：' + r.name); await loadMedia(); if (pickerFor) { updateValue(pickerFor, r.url); } }
    catch (e) { fail(e); } finally { setBusy(''); }
  };

  const removeMedia = async (m: MediaItem) => {
    if (!window.confirm('确定从媒体库删除「' + m.name + '」吗？已引用它的页面图片会失效。')) return;
    setBusy('delete'); setErr('');
    try {
      await jfetch('/api/studio/media/' + encodeURIComponent(m.name), { method: 'DELETE' });
      setMedia((list) => list.filter((x) => x.name !== m.name));
      if (cropItem && cropItem.name === m.name) setCropItem(null);
      flash('已删除：' + m.name);
    } catch (e) { fail(e); } finally { setBusy(''); }
  };

  return <div className="studio-page">
    <header className="page-header st-head">
      <div><div className="page-eyebrow">STUDIO · VISUAL WEB DESIGNER</div><h1>设计工作室</h1><p>像拼手账一样改网页：文案、主题色、媒体图片与裁剪，草稿预览后一键发布；DSH 可通过 MCP 一起设计。</p></div>
      <div className="page-actions st-head-actions">
        <button type="button" className="button button-secondary button-small" disabled={busy !== ''} onClick={() => { void loadDoc(site); void loadMedia(); }}><RefreshCw size={14} />重新读取</button>
        <button type="button" className={'button button-secondary button-small' + (busy === 'save' ? ' is-busy' : '')} disabled={busy !== ''} aria-busy={busy === 'save'} onClick={() => void saveDraft().catch(() => undefined)}>{busy === 'save' ? <LoaderCircle size={14} className="spin" /> : <Save size={14} />}{busy === 'save' ? '保存中…' : '保存草稿'}</button>
        <button type="button" className={'button button-primary button-small' + (busy === 'publish' ? ' is-busy' : '')} disabled={busy !== ''} aria-busy={busy === 'publish'} onClick={() => void publish()}>{busy === 'publish' ? <LoaderCircle size={14} className="spin" /> : <Send size={14} />}{busy === 'publish' ? '发布中…' : '发布上线'}</button>
      </div>
    </header>

    {msg && <div className="st-toast ok" role="status"><Sparkles size={14} /><span>{msg}</span><button type="button" className="st-toast-close" aria-label="关闭提示" onClick={closeMsg}><X size={13} /></button></div>}
    {err && <div className="st-toast bad" role="alert"><CircleAlert size={14} /><span>{err}</span><button type="button" className="st-toast-close" aria-label="关闭错误提示" onClick={() => setErr('')}><X size={13} /></button></div>}

    <div className="st-tabs">
      {sites.map((s) => <button type="button" key={s.name} className={'st-tab' + (site === s.name ? ' on' : '')} aria-pressed={site === s.name} onClick={() => { if (dirty && !window.confirm('当前草稿有未保存的修改，切换站点会丢失，继续？')) return; setSite(s.name); }}><span className="st-tab-ico">{s.name === 'user' ? '☁' : '✦'}</span><span><b>{s.title}</b><small>{s.description}</small></span></button>)}
      <div className="st-status">
        <span className={'st-dot' + (dirty ? ' dirty' : '')} /><span>{dirty ? '有未保存修改' : changedCount > 0 ? '草稿已保存 · 待发布' : '草稿已同步'}</span>
        {changedCount > 0 && <span className="st-status-note">{changedCount} 项与线上不同</span>}
        <em>草稿更新 {fmtTime(doc?.draftUpdatedAt)} · 上次发布 {fmtTime(doc?.publishedAt)}</em>
      </div>
    </div>

    <div className="st-grid">
      <div className="st-form">
        {groups.length > 0 && <nav className="st-quick-jump" aria-label="表单分区快速跳转">
          {groups.map((g, index) => <button type="button" key={g.name} onClick={() => jumpToGroup(index)}>{g.name}</button>)}
        </nav>}
        {!doc && <div className="panel st-panel"><div className="st-empty">正在读取工作室内容…</div></div>}
        {groups.map((g, index) => <section className="panel st-panel" key={g.name} id={'st-group-' + index}>
          <div className="st-group-title"><b>{g.name}</b><span className="st-group-count">{g.fields.length} 项</span><i /></div>
          <div className="st-fields">
            {g.fields.map((f) => <FieldControl key={f.path} field={f} value={getPath(content, f.path)} changed={isChanged(f.path)} onChange={(v) => updateValue(f.path, v)} onPickImage={() => setPickerFor(f.path)} />)}
          </div>
        </section>)}
        {doc && <section className="panel st-panel">
          <div className="st-group-title"><b>版本历史 · 发布 / 回滚</b><i /></div>
          <div className="st-history">
            <select aria-label="选择要回滚的历史版本" value={version} onChange={(e) => setVersion(e.target.value)}><option value="">选择要回滚的历史版本…</option>{(doc.history || []).map((v) => <option key={v} value={v}>{v}</option>)}</select>
            <button type="button" className="button button-secondary button-small" disabled={!version || busy !== ''} aria-busy={busy === 'rollback'} onClick={() => void rollback()}>{busy === 'rollback' ? <LoaderCircle size={14} className="spin" /> : <RotateCcw size={14} />}回滚并发布</button>
            {(!doc.history || doc.history.length === 0) && <span className="st-muted">还没有发布记录，首次发布后会生成版本快照。</span>}
          </div>
        </section>}
      </div>

      <aside className="st-side">
        <section className="panel st-panel">
          <div className="st-group-title"><b>媒体库 · 图片</b><i /></div>
          <div className="st-upload-row">
            <label className={'button button-primary button-small' + (busy === 'upload' ? ' is-busy' : '')}><Upload size={14} />{busy === 'upload' ? '上传中…' : '上传图片'}<input type="file" accept="image/*" hidden onChange={(e) => { void onUpload(e.target.files); e.target.value = ''; }} /></label>
            <span className="st-muted">JPG / PNG / GIF / WebP，≤12MB</span>
          </div>
          <div className="st-media-grid">
            {media.length === 0 && <div className="st-empty">还没有图片。上传一张，或稍等首次读取。</div>}
            {media.map((m) => <figure className="st-media-item" key={m.name}>
              <div className="st-media-thumb"><img src={m.url} alt={m.name} loading="lazy" /></div>
              <figcaption title={m.name}>{m.name}</figcaption>
              <div className="st-media-actions">
                <button type="button" onClick={() => { if (pickerFor) { updateValue(pickerFor, m.url); flash('已填入图片字段'); } else { void navigator.clipboard?.writeText(m.url).then(() => flash('已复制图片地址：' + m.url)); } }}><ImagePlus size={12} />{pickerFor ? '用它' : '复制地址'}</button>
                <button type="button" onClick={() => setCropItem(m)}><Crop size={12} />裁剪</button>
                <button type="button" className="danger" disabled={busy !== ''} onClick={() => void removeMedia(m)} title="从媒体库删除"><Trash2 size={12} />删除</button>
              </div>
            </figure>)}
          </div>
          <p className="st-tip"><Sparkles size={13} />文案与主题发布后刷新用户端/管理端即可看到；图片地址形如 <code>/studio-media/xxx.jpg</code>，可直接填进图片字段。</p>
        </section>
        <section className="panel st-panel st-mcp-card">
          <div className="st-group-title"><b>DSH · MCP 协作</b><i /></div>
          <p>在 DSH 里把 <code>https://frp.fmjj.top/mcp</code> 添加为 MCP Server（Streamable HTTP），<code>Authorization</code> 用家里的 <code>LQ_MCP_TOKEN</code>，DSH 就能帮你改文案、调主题、裁图并发布。</p>
          <p className="st-mcp-tools"><span>studio_get_content</span><span>studio_update_content</span><span>studio_publish</span><span>studio_crop_media</span><span>studio_rollback</span></p>
        </section>
      </aside>
    </div>

    {pickerFor && <div className="st-modal-mask" onClick={() => setPickerFor(null)}><div className="st-modal" role="dialog" aria-modal="true" aria-label="选择媒体图片" onClick={(e) => e.stopPropagation()}>
      <div className="st-modal-head"><b><ImagePlus size={16} /> 选择媒体图片</b><button type="button" className="ic" aria-label="关闭媒体选择" onClick={() => setPickerFor(null)}><X size={16} /></button></div>
      <div className="st-picker-grid">{media.map((m) => <button type="button" key={m.name} className="st-pick" onClick={() => { updateValue(pickerFor, m.url); setPickerFor(null); flash('已填入图片'); }}><img src={m.url} alt={m.name} /><span>{m.name}</span></button>)}</div>
      {media.length === 0 && <div className="st-empty">媒体库为空，先上传图片。</div>}
    </div></div>}

    {cropItem && <CropDialog item={cropItem} onClose={() => setCropItem(null)} onDone={async (r) => { await loadMedia(); flash('裁剪完成：' + r.name); setCropItem(null); if (pickerFor) updateValue(pickerFor, r.url); }} />}

    {/* 移动端固定底部操作条：桌面端由 CSS display:none 隐藏；弹窗打开时不渲染，且 z-index(60) 低于遮罩(120)，不会盖住媒体库/裁剪弹窗 */}
    {!pickerFor && !cropItem && <div className="st-mbar" role="group" aria-label="保存与发布快捷操作">
      <button type="button" className={'button button-secondary button-small' + (busy === 'save' ? ' is-busy' : '')} disabled={busy !== ''} aria-busy={busy === 'save'} onClick={() => void saveDraft().catch(() => undefined)}>{busy === 'save' ? <LoaderCircle size={15} className="spin" /> : <Save size={15} />}{busy === 'save' ? '保存中…' : '保存草稿'}</button>
      <button type="button" className={'button button-primary button-small' + (busy === 'publish' ? ' is-busy' : '')} disabled={busy !== ''} aria-busy={busy === 'publish'} onClick={() => void publish()}>{busy === 'publish' ? <LoaderCircle size={15} className="spin" /> : <Send size={15} />}{busy === 'publish' ? '发布中…' : '发布上线'}</button>
    </div>}
  </div>;
}

function FieldControl({ field, value, changed, onChange, onPickImage }: { field: Field; value: any; changed: boolean; onChange: (v: any) => void; onPickImage: () => void }) {
  const id = fieldDomId(field.path);
  const mark = changed ? <em className="st-changed" title="与线上版本不同，发布后生效">已改</em> : null;
  if (field.type === 'switch') return <div className="st-field st-switch-row">
    <div className="st-switch-text"><label id={id + '-lab'} htmlFor={id}><span className="st-label-top"><span>{field.label}</span>{mark}</span>{field.hint && <small>{field.hint}</small>}</label></div>
    <button id={id} type="button" className={'st-switch' + (value ? ' on' : '')} role="switch" aria-checked={!!value} aria-labelledby={id + '-lab'} onClick={() => onChange(!value)}><i /></button>
  </div>;
  return <div className="st-field">
    <label htmlFor={id}><span className="st-label-top"><span>{field.label}</span>{mark}</span>{field.hint && <small>{field.hint}</small>}</label>
    {field.type === 'textarea' && <textarea id={id} rows={3} value={value ?? ''} onChange={(e) => onChange(e.target.value)} />}
    {field.type === 'number' && <input id={id} type="number" min={field.min} max={field.max} step={0.1} value={Number(value ?? 0)} onChange={(e) => onChange(Number(e.target.value))} />}
    {field.type === 'color' && <div className="st-color"><input type="color" aria-label={field.label + ' 取色器'} value={String(value || '#F48FAC')} onChange={(e) => onChange(e.target.value)} /><input id={id} type="text" value={value ?? ''} onChange={(e) => onChange(e.target.value)} /><i aria-hidden="true" style={{ background: String(value || '#F48FAC') }} /></div>}
    {field.type === 'image' && <div className="st-image-field"><input id={id} type="text" value={value ?? ''} onChange={(e) => onChange(e.target.value)} placeholder="/studio-media/xxx.jpg" /><button type="button" className="button button-secondary button-small" onClick={onPickImage}><ImagePlus size={13} />媒体库</button>{value ? <img className="st-image-preview" src={String(value)} alt="" /> : null}</div>}
    {(field.type === 'text' || field.type === 'csv' || !['textarea', 'number', 'color', 'image', 'switch'].includes(field.type)) && <input id={id} type="text" value={Array.isArray(value) ? value.join(',') : (value ?? '')} onChange={(e) => onChange(e.target.value)} />}
  </div>;
}

/** 交互式裁剪：在图片上拖动框选，选比例预设，导出 JPEG 上传到媒体库 */
function CropDialog({ item, onClose, onDone }: { item: MediaItem; onClose: () => void; onDone: (r: MediaItem) => void }) {
  const [sel, setSel] = useState({ x: 0.08, y: 0.08, w: 0.84, h: 0.84 });
  const [aspect, setAspect] = useState(0);
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState('');
  const [natural, setNatural] = useState({ w: 0, h: 0 });
  const imgRef = useRef<HTMLImageElement>(null);
  const dragRef = useRef<{ sx: number; sy: number } | null>(null);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose(); };
    const prevOverflow = document.body.style.overflow;
    document.body.style.overflow = 'hidden';
    document.addEventListener('keydown', onKey);
    return () => { document.body.style.overflow = prevOverflow; document.removeEventListener('keydown', onKey); };
  }, [onClose]);

  const clamp = (v: number, lo: number, hi: number) => Math.min(hi, Math.max(lo, v));
  const applyAspect = (a: number) => {
    setAspect(a);
    const img = imgRef.current; if (!img || !a) return;
    const natW = img.naturalWidth || 1, natH = img.naturalHeight || 1;
    let w = sel.w; let h = (w * natW) / (a * natH);
    if (h > 0.96) { h = 0.96; w = (h * a * natH) / natW; }
    const cx = sel.x + sel.w / 2, cy = sel.y + sel.h / 2;
    setSel({ w, h, x: clamp(cx - w / 2, 0, 1 - w), y: clamp(cy - h / 2, 0, 1 - h) });
  };
  const norm = (e: React.PointerEvent) => { const r = imgRef.current!.getBoundingClientRect(); return { x: clamp((e.clientX - r.left) / r.width, 0, 1), y: clamp((e.clientY - r.top) / r.height, 0, 1) }; };
  const down = (e: React.PointerEvent) => { e.preventDefault(); const p = norm(e); dragRef.current = { sx: p.x, sy: p.y }; setSel({ x: p.x, y: p.y, w: 0.001, h: 0.001 }); (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId); };
  const move = (e: React.PointerEvent) => {
    const d = dragRef.current; if (!d) return; const p = norm(e);
    let x = Math.min(d.sx, p.x), y = Math.min(d.sy, p.y), w = Math.max(0.02, Math.abs(p.x - d.sx)), h = Math.max(0.02, Math.abs(p.y - d.sy));
    if (x + w > 1) w = 1 - x; if (y + h > 1) h = 1 - y;
    setSel({ x, y, w, h });
  };
  const up = () => { dragRef.current = null; };
  const outputSize = () => { const img = imgRef.current; if (!img) return { w: 0, h: 0 }; return { w: Math.max(1, Math.round(img.naturalWidth * sel.w)), h: Math.max(1, Math.round(img.naturalHeight * sel.h)) }; };
  const generate = async () => {
    const img = imgRef.current; if (!img) return;
    setBusy(true); setErr('');
    try {
      const out = outputSize(); const canvas = document.createElement('canvas'); canvas.width = out.w; canvas.height = out.h;
      const ctx = canvas.getContext('2d'); if (!ctx) throw new Error('浏览器不支持 canvas');
      ctx.drawImage(img, img.naturalWidth * sel.x, img.naturalHeight * sel.y, img.naturalWidth * sel.w, img.naturalHeight * sel.h, 0, 0, out.w, out.h);
      const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/jpeg', 0.9));
      if (!blob) throw new Error('导出图片失败');
      const fd = new FormData(); fd.append('file', blob, item.name.replace(/\.[^.]+$/, '') + '-crop-' + Date.now() + '.jpg');
      const r = await jfetch<MediaItem>('/api/studio/media/upload', { method: 'POST', body: fd }); await onDone(r);
    } catch (e) { setErr(e instanceof Error ? e.message : String(e)); } finally { setBusy(false); }
  };
  // 图片真正加载完成后再显示输出尺寸（否则首帧会短暂显示 0 × 0）
  const out = natural.w ? { w: Math.max(1, Math.round(natural.w * sel.w)), h: Math.max(1, Math.round(natural.h * sel.h)) } : { w: 0, h: 0 };
  return <div className="st-modal-mask" onClick={onClose}><div className="st-modal st-crop-modal" role="dialog" aria-modal="true" aria-labelledby="st-crop-title" onClick={(e) => e.stopPropagation()}>
    <div className="st-modal-head"><b id="st-crop-title"><Crop size={16} /> 图片裁剪 · {item.name}</b><button type="button" className="ic" aria-label="关闭裁剪" onClick={onClose}><X size={16} /></button></div>
    <div className="st-crop-body">
      <div className="st-crop-stage" onPointerDown={down} onPointerMove={move} onPointerUp={up} onPointerCancel={up}>
        <img ref={imgRef} src={item.url} alt={item.name} draggable={false} onLoad={(e) => setNatural({ w: e.currentTarget.naturalWidth, h: e.currentTarget.naturalHeight })} />
        <div className="st-crop-box" style={{ left: `${sel.x * 100}%`, top: `${sel.y * 100}%`, width: `${sel.w * 100}%`, height: `${sel.h * 100}%` }}><span>拖动框选区域</span></div>
      </div>
      <div className="st-crop-side">
        <div className="st-crop-label">比例预设</div>
        <div className="st-crop-presets">{[0, 1, 0.8, 16 / 9, 3 / 4, 4 / 3].map((a) => <button type="button" key={a} className={aspect === a ? 'on' : ''} aria-pressed={aspect === a} onClick={() => applyAspect(a)}>{a === 0 ? '自由' : a === 1 ? '1:1 头像' : a === 0.8 ? '4:5 拍立得' : a === 16 / 9 ? '16:9 横幅' : a === 3 / 4 ? '3:4 竖图' : '4:3 卡片'}</button>)}</div>
        <p className="st-muted">在左侧图片上按住并拖动，重新框选保留区域。比例预设会在当前中心自动套用。</p>
        <div className="st-crop-info">裁剪输出：<b>{out.w} × {out.h}</b> px（高质量 JPEG）</div>
        {err && <div className="st-toast bad" role="alert"><CircleAlert size={14} /><span>{err}</span><button type="button" className="st-toast-close" aria-label="关闭错误提示" onClick={() => setErr('')}><X size={13} /></button></div>}
        <div className="st-crop-actions"><button type="button" className="button button-secondary button-small" onClick={onClose}>取消</button><button type="button" className="button button-primary button-small" disabled={busy} aria-busy={busy} onClick={() => void generate()}>{busy ? <LoaderCircle size={14} className="spin" /> : null}{busy ? '生成中…' : '生成裁剪图并入库'}</button></div>
      </div>
    </div>
  </div></div>;
}
