import { Check, Copy, Download, ExternalLink, Gauge, Globe2, Info, KeyRound, LockKeyhole, Plus, Save, Server, ShieldCheck, X } from 'lucide-react';
import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { Button, CopyButton, ErrorState, Field, LoadingBlock, PageHeader, Panel, PanelHeader, StatusBadge, Toggle } from '../components/ui';
import { useToast } from '../context/ToastContext';
import { useApiData } from '../hooks/useApiData';
import { api, errorMessage, jsonBody } from '../lib/api';
import { normalizeDomain, sanitizeDomainInput } from '../lib/domain';
import type { Settings } from '../types';

export default function SettingsPage() {
  const { show } = useToast();
  const loader = useCallback(() => api<Settings>('/api/settings'), []);
  const { data, error, loading, reload } = useApiData(loader);
  const [publicHost, setPublicHost] = useState(''); const [domain, setDomain] = useState('');
  const [domainReady, setDomainReady] = useState(false); const [downloadUrl, setDownloadUrl] = useState('');
  const [rootDomains, setRootDomains] = useState<string[]>([]); const [rootInput, setRootInput] = useState('');
  const [saving, setSaving] = useState(false); const [settingsError, setSettingsError] = useState('');
  const [currentPassword, setCurrentPassword] = useState(''); const [newPassword, setNewPassword] = useState(''); const [confirmPassword, setConfirmPassword] = useState('');
  const [passwordSaving, setPasswordSaving] = useState(false); const [passwordError, setPasswordError] = useState('');
  useEffect(() => {
    if (!data) return;
    setPublicHost(data.gateway.public_host || ''); setDomain(data.gateway.domain || 'frp.example.com');
    setDomainReady(Boolean(data.gateway.domain_ready)); setDownloadUrl(data.client?.frpc_download_url || '');
    setRootDomains(data.gateway.root_domains?.length ? data.gateway.root_domains : [data.gateway.domain || 'example.com']); setRootInput('');
  }, [data]);
  const addRootDomain = () => {
    const cleaned = normalizeDomain(sanitizeDomainInput(rootInput));
    if (!cleaned) { setSettingsError('根域名格式不合法：请输入类似 example.com 的域名，不要带协议、路径或 * 通配符。'); return; }
    if (rootDomains.includes(cleaned)) { setSettingsError(`根域名 ${cleaned} 已在列表中。`); return; }
    if (rootDomains.length >= 20) { setSettingsError('根域名最多 20 个。'); return; }
    setRootDomains((current) => [...current, cleaned]); setRootInput(''); setSettingsError('');
  };
  const removeRootDomain = (root: string) => {
    setRootDomains((current) => (current.length <= 1 ? current : current.filter((item) => item !== root)));
    setSettingsError('');
  };
  const saveSettings = async (event: FormEvent) => {
    event.preventDefault();
    if (!publicHost.trim()) { setSettingsError('公网主机不能为空，可填写公网 IP 或已解析的主机名。'); return; }
    if (!/^[a-z0-9.-]+\.[a-z]{2,}$/i.test(domain.trim())) { setSettingsError('请输入有效域名，例如 frp.example.com。'); return; }
    const cleanedRoots = Array.from(new Set(rootDomains.map((item) => normalizeDomain(item)).filter(Boolean)));
    if (cleanedRoots.length === 0) { setSettingsError('至少保留一个根域名。'); return; }
    setSaving(true); setSettingsError('');
    try { await api('/api/settings', { method: 'PATCH', ...jsonBody({ public_host: publicHost.trim(), domain: domain.trim().toLowerCase(), domain_ready: domainReady, client_download_url: downloadUrl.trim(), root_domains: cleanedRoots }) }); show('网关设置已保存', 'success'); await reload(); }
    catch (reason) { setSettingsError(errorMessage(reason, '设置保存失败，请检查输入。')); }
    finally { setSaving(false); }
  };
  const changePassword = async (event: FormEvent) => {
    event.preventDefault();
    if (!currentPassword || !newPassword) { setPasswordError('请填写当前密码与新密码。'); return; }
    if (newPassword.length < 8) { setPasswordError('新密码至少需要 8 个字符。'); return; }
    if (newPassword !== confirmPassword) { setPasswordError('两次输入的新密码不一致。'); return; }
    if (currentPassword === newPassword) { setPasswordError('新密码应与当前密码不同。'); return; }
    setPasswordSaving(true); setPasswordError('');
    try { await api('/api/auth/password', { method: 'POST', ...jsonBody({ current_password: currentPassword, new_password: newPassword }) }); setCurrentPassword(''); setNewPassword(''); setConfirmPassword(''); show('管理员密码已更新；若会话失效，请用新密码重新登录', 'success'); }
    catch (reason) { setPasswordError(errorMessage(reason, '密码修改失败，请重试。')); }
    finally { setPasswordSaving(false); }
  };
  if (loading && !data) return <div className="page"><PageHeader title="设置" /><LoadingBlock rows={6} /></div>;
  if (!data) return <div className="page"><PageHeader title="设置" /><ErrorState error={error} retry={() => void reload()} /></div>;
  return <div className="page settings-page">
    <PageHeader eyebrow="系统校准" title="设置" description="管理管理员凭据、公网入口与客户端下载，不改变官方 frps 数据面。" />
    <div className="settings-layout"><div className="settings-main">
      <Panel className="settings-section"><PanelHeader title="管理员账号" meta={data.admin.name} action={<span className="section-icon"><LockKeyhole /></span>} />
        <form className="password-form" onSubmit={changePassword} noValidate>{passwordError && <div className="form-alert">{passwordError}</div>}
          <Field label="当前密码" htmlFor="current-password" required><input id="current-password" type="password" autoComplete="current-password" value={currentPassword} onChange={(event) => setCurrentPassword(event.target.value)} /></Field>
          <div className="form-grid-2"><Field label="新密码" htmlFor="new-password" hint="至少 8 位" required><input id="new-password" type="password" autoComplete="new-password" value={newPassword} onChange={(event) => setNewPassword(event.target.value)} /></Field><Field label="确认新密码" htmlFor="confirm-password" required><input id="confirm-password" type="password" autoComplete="new-password" value={confirmPassword} onChange={(event) => setConfirmPassword(event.target.value)} /></Field></div>
          <div className="settings-form-foot"><p><ShieldCheck />修改后当前会话通常保持有效，其他会话按服务端策略失效。</p><Button type="submit" variant="secondary" loading={passwordSaving}>更新密码</Button></div>
        </form>
      </Panel>
      <Panel className="settings-section"><PanelHeader title="公网入口与域名" meta="修改会应用于后续生成的 frpc 配置" action={<span className="section-icon"><Globe2 /></span>} />
        <div className={`domain-stage ${data.gateway.domain_ready ? 'is-ready' : ''}`}><span>{data.gateway.domain_ready ? <Check /> : <Info />}</span><div><strong>{data.gateway.domain_ready ? '域名入口已启用' : '当前阶段：IP / HTTP'}</strong><p>{data.gateway.domain_ready ? 'Caddy 可为已启用的 HTTP 隧道按需申请 HTTPS 证书。' : '域名与自动 HTTPS 仍处于规划阶段。只有完成 DNS 与 Caddy 配置后，才应开启域名就绪标记。'}</p></div></div>
        <form className="gateway-form" onSubmit={saveSettings} noValidate>{settingsError && <div className="form-alert">{settingsError}</div>}
          <div className="form-grid-2"><Field label="公网主机" htmlFor="public-host" hint="公网 IP 或主机名" required><input id="public-host" className="mono" value={publicHost} onChange={(event) => setPublicHost(event.target.value)} /></Field><Field label="隧道根域名" htmlFor="domain" required><input id="domain" className="mono" value={domain} onChange={(event) => setDomain(event.target.value)} /></Field></div>
          <Field label="可选根域名" htmlFor="root-domain-input" hint="添加映射时输入名字再选根域名：nas + example.com → nas.example.com。可添加多个。">
            <div className="root-domain-editor">
              <div className="root-domain-chips" aria-label="已添加的根域名">
                {rootDomains.map((root) => <span className="root-domain-chip" key={root}><span className="mono">{root}</span><button type="button" aria-label={`移除根域名 ${root}`} onClick={() => removeRootDomain(root)} disabled={rootDomains.length <= 1}><X /></button></span>)}
              </div>
              <div className="input-action">
                <input id="root-domain-input" className="mono" value={rootInput} onChange={(event) => setRootInput(event.target.value)} placeholder="example.com" autoComplete="off" onKeyDown={(event) => { if (event.key === 'Enter') { event.preventDefault(); addRootDomain(); } }} />
                <Button type="button" variant="secondary" size="small" icon={Plus} onClick={addRootDomain}>添加根域名</Button>
              </div>
            </div>
          </Field>
          <div className="enabled-row"><div><strong>域名入口已就绪</strong><span>仅在 DNS 泛解析和 Caddy on-demand TLS 配置完成后开启。</span></div><Toggle checked={domainReady} onChange={setDomainReady} label="域名入口已就绪" /></div>
          <Field label="frpc 客户端下载地址" htmlFor="download-url" hint="可选"><div className="input-with-action"><Download /><input id="download-url" className="mono" type="url" value={downloadUrl} onChange={(event) => setDownloadUrl(event.target.value)} placeholder="https://example.com/frpc.exe" /></div></Field>
          <div className="settings-warning"><Info /><p>修改公网主机会影响新生成的接入命令与 frpc.toml。已运行服务器会在下一次同步时接收新配置，请先确认新地址可达。</p></div>
          <div className="settings-form-foot"><span /><Button type="submit" icon={Save} loading={saving}>保存网关设置</Button></div>
        </form>
      </Panel>
      <Panel className="settings-section">
        <PanelHeader title="迁移与备份" meta="换服务器时一键搬家" action={<span className="section-icon"><Download /></span>} />
        <div className="migration-box">
          <div>
            <strong>导出迁移包</strong>
            <p>打包数据库（隧道 / 映射 / 设置 / 流量与审计记录）、frps 密钥与域名信息。新服务器上运行 <code>install.sh --bundle 迁移包</code> 即可恢复；HTTPS 证书会在新机按域名自动重新签发。建议在低峰时段导出，导出后旧面板的写入不会进入迁移包。</p>
          </div>
          <a className="button button-secondary" href="/api/migration/export" download><Download /><span>下载迁移包</span></a>
        </div>
        <p className="migration-note">迁移步骤：① 旧机点「下载迁移包」→ ② 新机（Ubuntu 22.04+ / Debian 12、amd64）上传迁移包并执行 <code>sudo bash install.sh --bundle &lt;迁移包&gt; --cf-token &lt;Cloudflare API Token&gt;</code> → ③ 脚本恢复数据、配好 HTTPS，并把 Cloudflare 上指向旧 IP 的 A 记录改成新 IP → ④ 客户端自动连上新机（已使用域名接入 + 自动同步）。</p>
      </Panel>
    </div>
    <aside className="settings-aside">
      <Panel className="settings-summary"><PanelHeader title="运行参数" meta="只读摘要" /><dl>
        <div><dt>面板地址</dt><dd><span className="mono">{data.gateway.panel_url || '未配置'}</span>{data.gateway.panel_url && <CopyButton value={data.gateway.panel_url} label="复制面板地址" />}</dd></div>
        <div><dt>frps 版本</dt><dd><StatusBadge status="online" label={data.gateway.frps_version || '未知'} /></dd></div>
        <div><dt>frps 端口</dt><dd className="mono">{data.gateway.frps_port || 7000}</dd></div>
        <div><dt>远程端口范围</dt><dd className="mono">{data.gateway.remote_port_range || '20000-29999'}</dd></div>
        <div><dt>可选根域名</dt><dd className="mono">{(data.gateway.root_domains?.length ? data.gateway.root_domains : [data.gateway.domain]).join(', ')}</dd></div>
        <div><dt>frps Token</dt><dd className="mono">{data.gateway.frps_token_masked || '••••••••••••'}</dd></div>
        <div><dt>服务时区</dt><dd>{data.client?.server_timezone || '跟随服务器'}</dd></div>
      </dl></Panel>
      {data.client?.frpc_download_url && <a className="client-download-card" href={data.client.frpc_download_url} target="_blank" rel="noreferrer"><Download /><div><strong>获取官方 frpc</strong><span>使用当前配置的客户端下载地址</span></div><ExternalLink /></a>}
      <Panel className="budget-card"><div className="budget-heading"><Gauge /><div><strong>岚桥引擎</strong><span>为 2C2G 私人服务器而生</span></div></div><div className="budget-numbers"><div><strong>≤ 40</strong><span>MB 控制面 RSS</span></div><div><strong>≤ 40</strong><span>MB frps RSS</span></div></div><p>Go 控制面、官方 frps、SQLite WAL。没有 Redis，也没有常驻 Node 服务。</p><div className="budget-foot"><Server /><span>控制面不转发业务流量</span><Copy /></div></Panel>
      <div className="settings-about"><KeyRound /><p>所有写操作都会留下审计记录。请妥善保管初始密码文件与主隧道密钥。</p></div>
    </aside></div>
  </div>;
}
