export type RuleType = 'http' | 'tcp' | 'udp';
export type TunnelStatus = 'online' | 'offline' | 'disabled' | 'unknown';
export type ActivityCategory = 'tunnel' | 'system' | 'auth' | 'gateway';

export interface RuleView {
  id: string;
  tunnel_id: string;
  name: string;
  type: RuleType;
  domain: string;
  local_ip: string;
  local_port: number;
  remote_port: number;
  public_url: string;
  enabled: boolean;
  status: TunnelStatus;
  status_reason?: string;
  cur_conns: number;
  traffic_today_in: number;
  traffic_today_out: number;
  traffic_today: number;
  last_start_time?: string | null;
  created_at: string;
  updated_at: string;
}

export interface TunnelView {
  id: string;
  name: string;
  note: string;
  enabled: boolean;
  online: boolean;
  status: TunnelStatus;
  status_reason?: string;
  rules_count: number;
  active_rules: number;
  http_count: number;
  tcp_count: number;
  udp_count: number;
  traffic_today_in: number;
  traffic_today_out: number;
  traffic_today: number;
  cur_conns: number;
  remote_addr?: string;
  hostname?: string;
  version?: string;
  last_seen_at?: string | null;
  config_hash: string;
  config_updated_at: string;
  agent_key_masked: string;
  agent_key?: string;
  install_url?: string;
  config_url?: string;
  rules?: RuleView[];
  created_at: string;
  updated_at: string;
}

export interface TunnelAccess {
  agent_key: string;
  install_url: string;
  config_url: string;
}

export interface Activity {
  id: string | number;
  ts: string;
  category: ActivityCategory;
  action: string;
  target: string;
  detail: string;
}

export interface TrafficPoint { ts: string; in: number; out: number }

export interface Overview {
  server: {
    online: boolean;
    version: string;
    public_host: string;
    panel_url: string;
    domain_ready: boolean;
    domain: string;
    updated_at?: string;
  };
  stats: {
    tunnels_total: number;
    tunnels_online: number;
    rules_total: number;
    rules_active: number;
    conns: number;
    traffic_today_in: number;
    traffic_today_out: number;
    traffic_today_total: number;
    traffic_rate_in: number;
    traffic_rate_out: number;
  };
  series: TrafficPoint[];
  host: {
    cpu_pct: number;
    mem_used: number;
    mem_total: number;
    disk_used: number;
    disk_total: number;
    uptime_sec: number;
    load1: number;
    cores: number;
  };
  topology: {
    gateway: { label: string; host: string; ready: boolean };
    nodes: Array<{ id: string; name: string; online: boolean; rules: number; traffic_today: number }>;
  };
  recent: Activity[];
  tunnels: TunnelView[];
}

export interface Settings {
  admin: { name: string };
  gateway: {
    public_host: string;
    panel_url: string;
    domain: string;
    domain_ready: boolean;
    frps_version: string;
    frps_port: number;
    remote_port_range: string;
    frps_token_masked?: string;
    root_domains?: string[];
  };
  client: { frpc_download_url?: string; server_timezone?: string };
}

export interface ListResponse<T> { items: T[]; total: number }

export interface TunnelInput { name: string; note?: string; enabled?: boolean }

export interface RuleInput {
  name: string;
  type: RuleType;
  domain?: string;
  local_ip: string;
  local_port: number;
  remote_port?: number;
  enabled: boolean;
}
