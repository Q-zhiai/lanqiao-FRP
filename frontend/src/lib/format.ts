export function formatBytes(value = 0, precise = false): string {
  if (!Number.isFinite(value) || value <= 0) return '0 B';
  const units = ['B', 'KB', 'MB', 'GB', 'TB', 'PB'];
  const index = Math.min(Math.floor(Math.log(value) / Math.log(1024)), units.length - 1);
  const sized = value / 1024 ** index;
  const digits = precise ? (sized >= 100 ? 1 : 2) : sized >= 100 ? 0 : sized >= 10 ? 1 : 2;
  return `${sized.toFixed(digits)} ${units[index]}`;
}

export function formatNumber(value = 0): string {
  return new Intl.NumberFormat('zh-CN').format(Number.isFinite(value) ? value : 0);
}

export function formatDate(value?: string | null, withYear = false): string {
  if (!value) return '暂无记录';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return '时间未知';
  return new Intl.DateTimeFormat('zh-CN', {
    ...(withYear ? { year: 'numeric' } : {}),
    month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hour12: false,
  }).format(date);
}

export function relativeTime(value?: string | null): string {
  if (!value) return '从未活跃';
  const time = new Date(value).getTime();
  if (Number.isNaN(time)) return '时间未知';
  const seconds = Math.round((time - Date.now()) / 1000);
  const abs = Math.abs(seconds);
  // 服务器与浏览器的时钟可能相差数十秒；把“未来 2 分钟内”显示成“刚刚”，
  // 避免出现「1 分钟后」这种不合常理的读数。
  if (seconds > 0 && abs < 120) return '刚刚';
  const formatter = new Intl.RelativeTimeFormat('zh-CN', { numeric: 'auto' });
  if (abs < 60) return formatter.format(seconds, 'second');
  if (abs < 3600) return formatter.format(Math.round(seconds / 60), 'minute');
  if (abs < 86400) return formatter.format(Math.round(seconds / 3600), 'hour');
  return formatter.format(Math.round(seconds / 86400), 'day');
}

// 后端审计的 action 是稳定的英文动作码；界面统一映射为中文短语。
const actionLabels: Record<string, string> = {
  login: '管理员登录',
  logout: '退出登录',
  change_password: '修改管理员密码',
  create: '创建',
  update: '更新',
  delete: '删除',
  rotate_key: '轮换主隧道密钥',
  view_access: '查看接入命令',
  enable: '启用',
  disable: '停用',
  online: '上线',
  offline: '离线',
  start: '启动',
  stop: '停止',
};

export function actionLabel(action?: string | null, category?: string | null): string {
  if (!action) return '系统事件';
  const label = actionLabels[action];
  if (!label) return action;
  if (category === 'tunnel' && (action === 'create' || action === 'update' || action === 'delete')) {
    return `${label}隧道`;
  }
  return label;
}

export function formatDuration(seconds = 0): string {
  const days = Math.floor(seconds / 86400);
  const hours = Math.floor((seconds % 86400) / 3600);
  const minutes = Math.floor((seconds % 3600) / 60);
  if (days > 0) return `${days} 天 ${hours} 小时`;
  if (hours > 0) return `${hours} 小时 ${minutes} 分`;
  return `${minutes} 分钟`;
}

export function greeting(): string {
  const hour = new Date().getHours();
  if (hour < 6) return '夜深了';
  if (hour < 11) return '早上好';
  if (hour < 14) return '中午好';
  if (hour < 18) return '下午好';
  return '晚上好';
}

export async function copyText(text: string): Promise<void> {
  if (navigator.clipboard && window.isSecureContext) {
    await navigator.clipboard.writeText(text);
    return;
  }
  const input = document.createElement('textarea');
  input.value = text;
  input.setAttribute('readonly', '');
  input.style.position = 'fixed';
  input.style.opacity = '0';
  document.body.appendChild(input);
  input.select();
  const copied = document.execCommand('copy');
  input.remove();
  if (!copied) throw new Error('复制失败，请手动选择并复制。');
}

export function tunnelAddress(rule: { public_url?: string; remote_port?: number; domain?: string; type: string }): string {
  if (rule.public_url) return rule.public_url;
  if (rule.type === 'http') return rule.domain || '等待分配域名';
  return rule.remote_port ? `端口 ${rule.remote_port}` : '地址待生成';
}

export function installCommand(installUrl: string, frpcUrl?: string): string {
  const suffix = frpcUrl ? ` --frpc-url ${frpcUrl}` : '';
  return `curl -fsSL "${installUrl}" | sudo bash -s --${suffix}`;
}
