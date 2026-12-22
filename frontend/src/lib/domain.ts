import type { RuleType, RuleView, Settings } from '../types';

const domainPattern = /^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)+$/;

export function sanitizeDomainInput(value: string): string {
  let host = value.trim().toLowerCase().replace(/^https?:\/\//, '').split(/[/?#]/, 1)[0];
  host = host.slice(host.lastIndexOf('@') + 1);
  const port = host.match(/^(.*):(\d+)$/);
  return port ? port[1] : host;
}

export function normalizeDomain(value: string): string {
  const host = sanitizeDomainInput(value).replace(/\.$/, '');
  return host.length <= 253 && domainPattern.test(host) ? host : '';
}

export function ruleNameSuggestion(type: RuleType, domain = '', remotePort?: number): string {
  if (type !== 'http') return `${type.toUpperCase()} ${remotePort || ''}`.trim();
  const firstLabel = normalizeDomain(domain).split('.')[0];
  return `${firstLabel ? firstLabel.toUpperCase() : 'HTTP'} 服务`;
}

export function publicAddressPreview({ type, domain = '', publicHost, remotePort, domainReady = false }: {
  type: RuleType; domain?: string; publicHost: string; remotePort?: number; domainReady?: boolean;
}): string {
  if (type !== 'http') {
    const host = normalizeDomain(domain) || publicHost || 'PUBLIC_HOST';
    return `${host}:${remotePort || '20000'}`;
  }
  const normalized = normalizeDomain(domain);
  return `${domainReady ? 'https' : 'http'}://${normalized || 'nas.example.com'}`;
}

export function pickAvailablePort(rules: Array<Pick<RuleView, 'id' | 'type' | 'remote_port'>>, type: RuleType, editingId: string | null, random: () => number = Math.random): number {
  const used = new Set(rules.filter((rule) => rule.id !== editingId && rule.type === type).map((rule) => rule.remote_port));
  const start = 20000 + Math.floor(random() * 10000);
  for (let offset = 0; offset < 10000; offset += 1) {
    const port = 20000 + ((start - 20000 + offset) % 10000);
    if (!used.has(port)) return port;
  }
  return 0;
}

export function configSyncState(tunnel: Pick<import('../types').TunnelView, 'status' | 'config_updated_at' | 'last_seen_at'>): { state: 'synced' | 'pending'; label: string; hint: string } {
  const seen = tunnel.last_seen_at ? new Date(tunnel.last_seen_at).getTime() : 0;
  const updated = new Date(tunnel.config_updated_at).getTime();
  const synced = tunnel.status === 'online' && seen >= updated;
  return synced
    ? { state: 'synced', label: '配置已同步', hint: '服务器已接收最新配置' }
    : { state: 'pending', label: '等待服务器同步', hint: '在线服务器将在 20 秒内自动同步' };
}

export function rootDomainsFrom(settings: Settings | null | undefined): string[] {
  const roots = settings?.gateway.root_domains;
  if (Array.isArray(roots) && roots.length) return roots.filter((item) => typeof item === 'string' && item.trim());
  const domain = settings?.gateway.domain;
  return domain ? [domain] : [];
}

/** Split "nas.example.com" into { label: "nas", root: "example.com" } using the configured root list (longest root wins). */
export function splitDomainByRoots(domain: string, roots: string[]): { label: string; root: string } | null {
  const host = normalizeDomain(domain);
  if (!host || !roots.length) return null;
  const sorted = [...roots].map((item) => normalizeDomain(item)).filter(Boolean).sort((a, b) => b.length - a.length);
  for (const root of sorted) {
    if (host.endsWith(`.${root}`)) {
      const label = host.slice(0, -(root.length + 1));
      if (label && !label.includes('.')) return { label, root };
    }
  }
  return null;
}
