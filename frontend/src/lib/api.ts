export class ApiError extends Error {
  status: number;
  code: string;

  constructor(message: string, status = 0, code = 'NETWORK_ERROR') {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.code = code;
  }
}

const codeMessages: Record<string, string> = {
  INVALID_CREDENTIALS: '账号或密码不正确，请重新输入。',
  UNAUTHORIZED: '登录状态已失效，请重新登录。',
  RATE_LIMITED: '尝试次数过多，请稍后再试。',
  SUBDOMAIN_EXISTS: '这个子域名已被使用，请换一个。',
  PORT_EXISTS: '这个远程端口已被同类型隧道使用。',
  INVALID_SUBDOMAIN: '子域名格式不正确，只能使用小写字母、数字和连字符。',
  INVALID_PORT: '端口超出允许范围，请检查后重试。',
  VALIDATION_ERROR: '提交内容有误，请检查标记的字段。',
  DOMAIN_TAKEN: '这个域名已被其他映射使用，请更换域名。',
  DOMAIN_EXISTS: '这个域名已被其他映射使用，请更换域名。',
  INVALID_DOMAIN: '域名格式不正确，请输入完整主机名，例如 nas.example.com。',
  RESERVED_DOMAIN: '这个域名或子域是系统保留词，请更换。',
  SUBDOMAIN_RESERVED: '这个子域是系统保留词，请更换。',
  TOO_MANY_RULES: '一个主隧道最多配置 50 条端口映射。',
  PORT_TAKEN: '这个远程端口已被同类型映射使用，请更换端口。',
  INVALID_REMOTE_PORT: '远程端口应为 20000 到 29999 的整数。',
  TUNNEL_NOT_FOUND: '主隧道不存在或已删除。',
  RULE_NOT_FOUND: '端口映射不存在或已删除。',
};

export async function api<T>(path: string, options: RequestInit = {}, emitUnauthorized = true): Promise<T> {
  const headers = new Headers(options.headers);
  const method = (options.method || 'GET').toUpperCase();
  if ((options.body || !['GET', 'HEAD'].includes(method)) && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json');
  let response: Response;
  try {
    response = await fetch(path, { ...options, headers, credentials: 'same-origin' });
  } catch {
    throw new ApiError('无法连接岚桥服务，请检查后端是否运行或网络是否正常。');
  }

  const text = await response.text();
  let payload: unknown = null;
  if (text) {
    try {
      payload = JSON.parse(text);
    } catch {
      payload = text;
    }
  }

  if (!response.ok) {
    const body = payload as { error?: { code?: string; message?: string } } | null;
    const code = body?.error?.code || `HTTP_${response.status}`;
    if (response.status === 401 && emitUnauthorized) window.dispatchEvent(new Event('lanqiao:unauthorized'));
    const serverMessage = body?.error?.message;
    throw new ApiError(codeMessages[code] || serverMessage || `请求失败（${response.status}），请稍后重试。`, response.status, code);
  }
  return payload as T;
}

export function errorMessage(error: unknown, fallback = '操作未完成，请稍后重试。'): string {
  if (error instanceof ApiError) return codeMessages[error.code] || error.message || fallback;
  if (error instanceof Error && error.message) return error.message;
  return fallback;
}

export function jsonBody(value: unknown): RequestInit {
  return { body: JSON.stringify(value) };
}
