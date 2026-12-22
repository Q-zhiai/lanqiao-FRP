import { Gamepad2, Globe2, Network, Radio, Shuffle } from 'lucide-react';
import { useMemo, useRef, useState, type FormEvent } from 'react';
import { api, ApiError, errorMessage, jsonBody } from '../lib/api';
import { normalizeDomain, pickAvailablePort, publicAddressPreview, rootDomainsFrom, ruleNameSuggestion, sanitizeDomainInput, splitDomainByRoots } from '../lib/domain';
import type { RuleInput, RuleType, RuleView, Settings, TunnelView } from '../types';
import { Button, Drawer, Field, Toggle } from './ui';

interface Props {
  tunnel: TunnelView;
  rule: RuleView | null;
  settings: Settings | null;
  onClose: () => void;
  onSaved: () => void;
}

type Errors = Partial<Record<'name' | 'local_ip' | 'local_port' | 'domain' | 'remote_port', string>>;
const domainErrors = new Set(['DOMAIN_TAKEN', 'DOMAIN_EXISTS', 'INVALID_DOMAIN', 'RESERVED_DOMAIN', 'SUBDOMAIN_RESERVED', 'INVALID_SUBDOMAIN', 'SUBDOMAIN_EXISTS']);
const portErrors = new Set(['PORT_TAKEN', 'PORT_EXISTS', 'INVALID_PORT', 'INVALID_REMOTE_PORT']);
const labelPattern = /^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$/;

interface GamePreset {
  id: string;
  name: string;
  type: RuleType;
  local_port: number;
  remote_port?: number;
  label?: string;
  note: string;
}

// 常见联机游戏默认端口（远程端口需在 20000–29999；游戏默认端口在范围内就直接沿用，方便玩家不用记端口）。
const GAME_PRESETS: GamePreset[] = [
  { id: 'minecraft-java', name: 'Minecraft Java 版', type: 'tcp', local_port: 25565, remote_port: 25565, label: 'mc', note: 'Java 版默认 TCP 25565；玩家连接 域名:25565。' },
  { id: 'minecraft-bedrock', name: 'Minecraft 基岩版', type: 'udp', local_port: 19132, label: 'mcbe', note: '基岩版默认 UDP 19132；远程端口用 20000+ 的回退口，客户端填 域名:端口。' },
  { id: 'palworld', name: 'Palworld 幻兽帕鲁', type: 'udp', local_port: 8211, label: 'palworld', note: 'Palworld 默认 UDP 8211。' },
  { id: 'terraria', name: 'Terraria 泰拉瑞亚', type: 'tcp', local_port: 7777, label: 'terraria', note: 'Terraria 默认 TCP 7777。' },
  { id: 'valheim', name: 'Valheim 英灵神殿', type: 'udp', local_port: 2456, label: 'valheim', note: 'Valheim 默认 UDP 2456（常用入口端口）。' },
  { id: 'cs2', name: 'Counter-Strike 2', type: 'udp', local_port: 27015, remote_port: 27015, label: 'cs2', note: 'CS2 默认 UDP 27015。' },
  { id: 'rust', name: 'Rust', type: 'udp', local_port: 28015, remote_port: 28015, label: 'rust', note: 'Rust 默认 UDP 28015。' },
  { id: 'factorio', name: 'Factorio 异星工厂', type: 'udp', local_port: 34197, label: 'factorio', note: 'Factorio 默认 UDP 34197。' },
  { id: 'sevendays', name: '7 Days to Die', type: 'udp', local_port: 26900, remote_port: 26900, label: '7dtd', note: '7 Days to Die 默认 UDP 26900。' },
  { id: 'dst', name: "Don't Starve Together 饥荒联机", type: 'udp', local_port: 10999, label: 'dst', note: 'DST 默认 UDP 10999。' },
  { id: 'gmod', name: "Garry's Mod", type: 'udp', local_port: 27015, remote_port: 27015, label: 'gmod', note: "Garry's Mod 默认 UDP 27015。" },
  { id: 'ark', name: 'ARK: Survival Evolved', type: 'udp', local_port: 7777, label: 'ark', note: 'ARK 默认 UDP 7777。' },
];

export default function RuleDrawer({ tunnel, rule, settings, onClose, onSaved }: Props) {
  const nameEdited = useRef(Boolean(rule));
  const roots = useMemo(() => rootDomainsFrom(settings), [settings]);
  const initialSplit = rule?.domain ? splitDomainByRoots(rule.domain, roots) : null;

  const [form, setForm] = useState<RuleInput>(() => rule ? {
    name: rule.name, type: rule.type, domain: rule.domain, local_ip: rule.local_ip,
    local_port: rule.local_port, remote_port: rule.remote_port || undefined, enabled: rule.enabled,
  } : { name: 'HTTP 服务', type: 'http', domain: '', local_ip: '127.0.0.1', local_port: 0, enabled: true });
  // 域名输入方式：按「名字 + 根域名」拼，或输入完整自定义域名。
  const [labelMode, setLabelMode] = useState<boolean>(roots.length > 0 && !(rule?.domain && !initialSplit));
  const [labelDraft, setLabelDraft] = useState(initialSplit?.label || '');
  const [rootDraft, setRootDraft] = useState(initialSplit?.root || roots[0] || '');
  // TCP/UDP 可选：用域名代替 IP 显示访问地址（域名:远程端口）。
  const [hasDomain, setHasDomain] = useState<boolean>(() => Boolean(rule?.domain));
  const [errors, setErrors] = useState<Errors>({});
  const [topError, setTopError] = useState('');
  const [saving, setSaving] = useState(false);
  const [presetId, setPresetId] = useState('');
  const [presetHint, setPresetHint] = useState('');
  const rules = tunnel.rules || [];
  const publicHost = settings?.gateway.public_host || '';
  const domainReady = settings?.gateway.domain_ready || false;
  const platformDomain = settings?.gateway.domain || 'example.com';
  const isHttp = form.type === 'http';
  const normalized = normalizeDomain(form.domain || '');
  const publicPreview = useMemo(() => publicAddressPreview({ type: form.type, domain: form.domain, publicHost, remotePort: form.remote_port, domainReady }), [form.type, form.domain, form.remote_port, publicHost, domainReady]);
  const isPlatformDomain = Boolean(normalized && normalized.endsWith(`.${platformDomain}`) && !normalized.slice(0, -(platformDomain.length + 1)).includes('.'));

  const set = <K extends keyof RuleInput>(key: K, value: RuleInput[K], suggest = true) => {
    setForm((current) => {
      const next = { ...current, [key]: value };
      if (suggest && !nameEdited.current && key !== 'name') next.name = ruleNameSuggestion(next.type, next.domain, next.remote_port);
      return next;
    });
    setErrors((current) => ({ ...current, [key]: undefined }));
    setTopError('');
  };
  const composeDomain = (label: string, root: string) => {
    const clean = label.trim().toLowerCase();
    return clean && root ? `${clean}.${root}` : '';
  };
  const onLabelChange = (raw: string) => {
    const value = raw.trim().toLowerCase().replace(/[^a-z0-9-]/g, '');
    setLabelDraft(value);
    set('domain', composeDomain(value, rootDraft));
  };
  const onRootChange = (root: string) => {
    setRootDraft(root);
    set('domain', composeDomain(labelDraft, root));
  };
  const switchToFull = () => {
    setLabelMode(false);
    setErrors((current) => ({ ...current, domain: undefined }));
  };
  const switchToLabel = () => {
    const split = splitDomainByRoots(form.domain || '', roots);
    if (split) { setLabelDraft(split.label); setRootDraft(split.root); set('domain', composeDomain(split.label, split.root)); }
    setLabelMode(true);
  };
  const disableDomain = () => {
    setHasDomain(false); setLabelDraft(''); setLabelMode(roots.length > 0);
    set('domain', '');
    setErrors((current) => ({ ...current, domain: undefined }));
  };
  const enableDomain = () => {
    setHasDomain(true); setLabelDraft(''); setLabelMode(roots.length > 0);
    set('domain', '');
    setErrors((current) => ({ ...current, domain: undefined }));
  };
  const applyPreset = (id: string) => {
    const editingId = rule?.id || null;
    if (rule) return;
    setPresetId(id);
    setPresetHint('');
    if (!id) return;
    const preset = GAME_PRESETS.find((item) => item.id === id);
    if (!preset) return;
    const preferred = preset.remote_port;
    const remoteFree = preferred && preferred >= 20000 && preferred <= 29999
      && !rules.some((item) => item.type === preset.type && item.remote_port === preferred && item.id !== editingId);
    const remotePort = remoteFree ? preferred! : pickAvailablePort(rules, preset.type, editingId);
    const root = rootDraft || roots[0] || '';
    const useDomain = Boolean(preset.label && root);
    const domain = useDomain ? composeDomain(preset.label || '', root) : '';
    setForm((current) => ({
      ...current, type: preset.type, local_port: preset.local_port, remote_port: remotePort, domain,
      name: nameEdited.current ? current.name : `${preset.name} 联机`,
    }));
    setHasDomain(useDomain);
    if (useDomain) {
      setLabelDraft(preset.label || ''); setRootDraft(root); setLabelMode(true);
    } else { setLabelDraft(''); setLabelMode(roots.length > 0); }
    setErrors({}); setTopError('');
    setPresetHint(`已套用 ${preset.name}：${preset.type.toUpperCase()} · 本地端口 ${preset.local_port} · 远程端口 ${remotePort}${domain ? ` · 访问地址 ${domain}:${remotePort}` : ''}。${preset.note}`);
  };
  const changeType = (type: RuleType) => {
    setPresetId(''); setPresetHint('');
    if (rule) return;
    const remotePort = type === 'http' ? undefined : form.remote_port || pickAvailablePort(rules, type, null);
    // HTTP→TCP/UDP：清掉 HTTP 的域名，避免误认为这个端口走了域名；
    // TCP/UDP→HTTP：若之前给端口配了域名，保留它（同一个名字可直接作为站点域名）。
    const carryDomain = type === 'http' && form.type !== 'http' && hasDomain && form.domain ? form.domain : '';
    setForm((current) => ({ ...current, type, domain: carryDomain, remote_port: remotePort, name: nameEdited.current ? current.name : ruleNameSuggestion(type, carryDomain, remotePort) }));
    if (type !== 'http') {
      setHasDomain(false); setLabelDraft('');
      if (form.type === 'http') { setLabelMode(roots.length > 0); setErrors({}); setTopError(''); }
    } else {
      setHasDomain(Boolean(carryDomain));
      const split = carryDomain ? splitDomainByRoots(carryDomain, roots) : null;
      if (split) { setLabelDraft(split.label); setRootDraft(split.root); setLabelMode(true); } else { setLabelDraft(''); setLabelMode(roots.length > 0); }
      setErrors({}); setTopError('');
    }
  };
  const validate = () => {
    const next: Errors = {};
    if (!form.name.trim() || form.name.trim().length > 64) next.name = '映射名称应为 1 到 64 个字符。';
    if (!form.local_ip.trim() || /\s/.test(form.local_ip) || form.local_ip.length > 64) next.local_ip = '请输入不含空白的本地 IP 或主机名，最长 64 字符。';
    if (!Number.isInteger(form.local_port) || form.local_port < 1 || form.local_port > 65535) next.local_port = '本地端口应为 1 到 65535 的整数。';
    if (isHttp || hasDomain) {
      if (labelMode) {
        if (!labelDraft) next.domain = '请输入名字（子域名前缀），例如 nas。';
        else if (!labelPattern.test(labelDraft) || labelDraft.length > 63) next.domain = '名字只能使用小写字母、数字和连字符，最长 63 个字符，且不能以连字符开头或结尾。';
        else if (!normalized) next.domain = '请选择根域名（可在设置里添加）。';
      } else if (!normalized) {
        next.domain = '请输入完整域名，例如 nas.example.com；不要保留协议或路径。';
      }
    }
    if (!isHttp && (!Number.isInteger(form.remote_port) || !form.remote_port || form.remote_port < 20000 || form.remote_port > 29999)) next.remote_port = '远程端口应为 20000 到 29999 的整数。';
    setErrors(next);
    return Object.keys(next).length === 0;
  };
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!validate()) return;
    setSaving(true); setTopError('');
    const payload: RuleInput = {
      ...form, name: form.name.trim(), local_ip: form.local_ip.trim(),
      domain: (isHttp || hasDomain) ? normalized : '',
      remote_port: isHttp ? 0 : form.remote_port,
    };
    try {
      await api(rule ? `/api/tunnels/${tunnel.id}/rules/${rule.id}` : `/api/tunnels/${tunnel.id}/rules`, { method: rule ? 'PATCH' : 'POST', ...jsonBody(payload) });
      onSaved();
    } catch (reason) {
      if (reason instanceof ApiError) {
        if (domainErrors.has(reason.code)) setErrors((current) => ({ ...current, domain: errorMessage(reason) }));
        else if (portErrors.has(reason.code)) setErrors((current) => ({ ...current, remote_port: errorMessage(reason) }));
      }
      setTopError(errorMessage(reason, '映射保存失败，输入内容已保留。'));
    } finally { setSaving(false); }
  };

  const domainLabel = isHttp ? '域名' : '访问域名（可选）';
  const domainHint = isHttp ? '输入名字并选择根域名，自动拼成完整域名' : '选填：最终访问地址为 域名:远程端口';

  const domainField = (() => {
    if (!isHttp && !hasDomain) {
      return <div className="domain-optional">
        <span>访问地址：<code className="mono">{publicHost || '公网主机'}:{form.remote_port || '端口'}</code></span>
        <button type="button" className="link-button" onClick={enableDomain}>使用域名访问</button>
        <p className="domain-optional-hint">TCP / UDP 的域名只用于显示访问地址（例如 ssh.example.com:20022），流量仍按远程端口转发，不需要 HTTPS 证书。</p>
      </div>;
    }
    if (labelMode) {
      return <Field label={domainLabel} htmlFor="rule-domain" error={errors.domain} hint={domainHint} required={isHttp}>
        <div className="domain-compose">
          <input id="rule-domain" className="mono" value={labelDraft} onChange={(event) => onLabelChange(event.target.value)} maxLength={63} placeholder="nas" autoComplete="off" aria-label={isHttp ? '域名前缀（名字）' : '访问域名前缀（名字）'} />
          <span className="domain-dot" aria-hidden="true">.</span>
          <select className="mono" aria-label="根域名" value={rootDraft} onChange={(event) => onRootChange(event.target.value)}>
            {roots.map((root) => <option key={root} value={root}>{root}</option>)}
          </select>
        </div>
        <div className="domain-mode-links">
          <span>最终域名：<code className="mono">{normalized || `名字.${rootDraft || '根域名'}`}</code></span>
          <span className="domain-link-group">
            <button type="button" className="link-button" onClick={switchToFull}>输入完整自定义域名</button>
            {!isHttp && <button type="button" className="link-button" onClick={disableDomain}>不设置域名</button>}
          </span>
        </div>
      </Field>;
    }
    return <Field label={isHttp ? '完整域名' : '访问域名（可选）'} htmlFor="rule-domain" error={errors.domain} hint={isHttp ? '自动去除协议与路径' : domainHint} required={isHttp}>
      <input id="rule-domain" className="mono" value={form.domain} onChange={(event) => set('domain', sanitizeDomainInput(event.target.value))} maxLength={320} placeholder="nas.example.com" autoComplete="off" />
      <div className="domain-mode-links">
        <span>{isHttp ? '也可以按名字 + 根域名快速填写。' : '填写完整域名，如 ssh.example.com。'}</span>
        <span className="domain-link-group">
          {roots.length > 0 && <button type="button" className="link-button" onClick={switchToLabel}>使用根域名选择</button>}
          {!isHttp && <button type="button" className="link-button" onClick={disableDomain}>不设置域名</button>}
        </span>
      </div>
    </Field>;
  })();

  return <Drawer title={rule ? '编辑端口映射' : '添加端口映射'} description="保存后写入主隧道 frpc.toml，服务器将在 20 秒内自动同步。" onClose={() => { if (!saving) onClose(); }} footer={<><Button variant="ghost" onClick={onClose} disabled={saving}>取消</Button><Button type="submit" form="rule-form" loading={saving}>{rule ? '保存映射' : '添加映射'}</Button></>}>
    <form id="rule-form" className="drawer-form" onSubmit={submit} noValidate>
      {topError && <div className="form-alert" role="alert">{topError}</div>}
      {!rule && <div className="game-preset-row">
        <div className="game-preset-head"><Gamepad2 /><div><strong>游戏预设</strong><small>选游戏自动填协议、本地端口、远程端口与访问域名，可再手动改</small></div></div>
        <select id="game-preset" aria-label="游戏预设" value={presetId} onChange={(event) => applyPreset(event.target.value)}>
          <option value="">不使用预设 / 自定义映射</option>
          {GAME_PRESETS.map((item) => <option key={item.id} value={item.id}>{item.name}（{item.type.toUpperCase()}）</option>)}
        </select>
        {presetHint && <p className="game-preset-hint">{presetHint}</p>}
      </div>}
      <div className="form-section"><div className="form-section-title"><span>映射类型</span>{rule && <small>编辑时不可更改类型</small>}</div><div className="type-selector">
        {([{ type: 'http', icon: Globe2, title: 'HTTP', text: '自定义域名入口' }, { type: 'tcp', icon: Network, title: 'TCP', text: 'SSH、数据库等' }, { type: 'udp', icon: Radio, title: 'UDP', text: '游戏与实时服务' }] as const).map(({ type, icon: Icon, title, text }) => <button type="button" key={type} disabled={Boolean(rule)} className={form.type === type ? 'selected' : ''} onClick={() => changeType(type)} aria-pressed={form.type === type}><Icon /><strong>{title}</strong><span>{text}</span><i /></button>)}
      </div></div>
      {!isHttp && <Field label="远程端口" htmlFor="remote-port" error={errors.remote_port} hint="20000–29999 · 同类型唯一" required>
        <div className="input-action"><input id="remote-port" className="mono" type="number" min={20000} max={29999} value={form.remote_port || ''} onChange={(event) => set('remote_port', Number(event.target.value))} placeholder="20000" /><Button type="button" variant="secondary" size="small" icon={Shuffle} onClick={() => set('remote_port', pickAvailablePort(rules, form.type, rule?.id || null))}>随机可用端口</Button></div>
      </Field>}
      {domainField}
      <Field label="映射名称" htmlFor="rule-name" error={errors.name} hint="已自动建议，可修改" required><input id="rule-name" value={form.name} onChange={(event) => { nameEdited.current = true; set('name', event.target.value, false); }} maxLength={64} placeholder="例如：NAS 管理后台" /></Field>
      <div className="form-grid-2">
        <Field label="本地 IP" htmlFor="local-ip" error={errors.local_ip} required><input id="local-ip" className="mono" value={form.local_ip} onChange={(event) => set('local_ip', event.target.value)} placeholder="127.0.0.1" /></Field>
        <Field label="本地端口" htmlFor="local-port" error={errors.local_port} required><input id="local-port" className="mono" type="number" min={1} max={65535} value={form.local_port || ''} onChange={(event) => set('local_port', Number(event.target.value))} placeholder="8080" /></Field>
      </div>
      <div className="public-preview"><span>最终公网地址预览</span><strong className="mono">{publicPreview}</strong><p>{isHttp ? (isPlatformDomain ? `使用平台域名 ${platformDomain}，HTTPS 可用性取决于网关域名就绪状态。` : '这是自定义域名。请先将它的 DNS 解析到服务器；此提示不会阻断保存。') : (hasDomain && normalized ? `访问地址使用域名 ${normalized}（需 DNS 指向本机）；流量按远程端口转发，不走 Caddy HTTPS。` : 'TCP 与 UDP 可分别使用相同端口号，最终唯一性由服务端校验。')}</p></div>
      <div className="enabled-row"><div><strong>保存后启用</strong><span>停用会从 frpc 配置中移除这条映射，但保留记录。</span></div><Toggle checked={form.enabled} onChange={(value) => set('enabled', value, false)} label="保存后启用映射" /></div>
    </form>
  </Drawer>;
}
