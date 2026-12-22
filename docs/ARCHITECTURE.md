# 岚桥 LANQIAO · 隧道模型 v2（主隧道 + 多端口映射）

> 本文档描述岚桥 v2 的数据模型、API 契约、frps 集成与前端信息架构。
> 部署/运维见 [DEPLOY.md](DEPLOY.md)、[OPERATIONS.md](OPERATIONS.md)。

## 1. 需求与模型变化

用户要的形态：

1. **域名可自定义**：HTTP 映射可以填任意域名（如 `nas.example.com`），不再只限平台域名子域；
   填平台域名（`*.frp.example.com`）时仍走子域名。
2. **主隧道 = 一台服务器**：创建「隧道」就是创建一个**主隧道**，它专门服务一台服务器（一个 frpc 实例），
   拥有**专属的 frp 配置文件**和**专属接入凭证**。
3. **一个主隧道内可以有多个端口映射**（`规则`/`Rule`）：HTTP（带域名）、TCP（远程端口）、UDP（远程端口），
   每条映射指向该服务器上的一个本地端口。
4. **保存即生效**：新建/修改/删除映射后，该主隧道的 `frpc.toml` 自动重新生成；
   服务器上的同步器（20 秒轮询哈希）检测到变化后自动重启 frpc。

数据模型（两级）：

```
隧道 Tunnel（主隧道，1 台服务器）
  id (t_xxx)  name  note  agent_key  enabled  created_at  updated_at
  └── 规则 Rule（N 条端口映射）
        id (r_xxx)  tunnel_id  name  type(http|tcp|udp)  domain
        local_ip  local_port  remote_port(tcp/udp)  enabled  created_at  updated_at
```

**取消独立的「节点」页**：主隧道即服务器。README/导航调整为：总览 / 隧道 / 动态 / 设置。

## 2. 数据库

`nodes`、旧 `tunnels` 表停用（改名 `legacy_nodes` / `legacy_tunnels` 保留数据，不删）。
新表：

```sql
CREATE TABLE IF NOT EXISTS tunnels (
  id         TEXT PRIMARY KEY,
  name       TEXT NOT NULL,
  note       TEXT NOT NULL DEFAULT '',
  agent_key  TEXT NOT NULL,
  enabled    INTEGER NOT NULL DEFAULT 1,
  created_at TEXT NOT NULL,
  updated_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS rules (
  id          TEXT PRIMARY KEY,
  tunnel_id   TEXT NOT NULL REFERENCES tunnels(id) ON DELETE CASCADE,
  name        TEXT NOT NULL,
  type        TEXT NOT NULL,                 -- http | tcp | udp
  domain      TEXT NOT NULL DEFAULT '',      -- 仅 http：完整主机名
  local_ip    TEXT NOT NULL,
  local_port  INTEGER NOT NULL,
  remote_port INTEGER NOT NULL DEFAULT 0,    -- 仅 tcp/udp
  enabled     INTEGER NOT NULL DEFAULT 1,
  created_at  TEXT NOT NULL,
  updated_at  TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_rules_tunnel ON rules(tunnel_id);
CREATE UNIQUE INDEX IF NOT EXISTS uq_rules_domain ON rules(domain) WHERE domain <> '';
CREATE UNIQUE INDEX IF NOT EXISTS uq_rules_port ON rules(type, remote_port) WHERE remote_port > 0;
```

样本/审计/设置/事件表沿用：`samples.tunnel_id` 现在存**规则 ID**（`r_xxx`），按规则统计流量再汇总到主隧道。

**一次性迁移**（服务启动时，幂等）：

- 若 `nodes` 存在且新 `tunnels` 为空：每个 node → 一个主隧道（沿用 node 名称/密钥/创建时间），
  其下每个旧 tunnel → 一条规则；旧 HTTP 子域 `nas` → 规则 domain = `nas.<settings.domain>`；
  旧 TCP/UDP 保留 remote_port。迁移后记录 setting `schema_version=2`，并把旧表改名。
- 已迁移过则跳过。

## 3. 规则校验

- `name`：1–64 字符。
- `type`：`http|tcp|udp`。
- `local_ip`：非空、无空白、≤64 字符（默认 `127.0.0.1`）。
- `local_port`：1–65535。
- HTTP `domain`：
  - 规范化：去 `http(s)://`、去路径、去尾部 `.`、转小写。
  - 格式：`^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)+$`，总长 ≤253，至少两段。
  - 全平台唯一（忽略大小写）。
  - 若以 `.<平台域名>` 结尾，取前缀段做 `subdomain`（前缀只允许单段、小写字母数字连字符，且不能是保留词）；
    前缀含 `.` 时按自定义域名处理（frp 的 subdomain 只支持单段）。
  - 否则写 `customDomains`，域名必须已在 DNS 解析到服务器（只是提示，不阻断）。
- TCP/UDP `remote_port`：20000–29999；同类型唯一（TCP 与 UDP 可各用一次）。
- 一个主隧道内允许混合类型、任意条数（软上限 50 条，超出返回 400）。

## 4. frpc 配置（每个主隧道一份，动态生成）

```
serverAddr = "<settings.public_host>"
serverPort = 7000
user = "lq-<tunnelID>"
loginFailExit = false
auth.method = "token"
auth.token = "<frps token>"
transport.tls.enable = true
log.level = "info"

[[proxies]]
name = "lq-<tunnelID>--<ruleID>"
type = "http"
localIP = "127.0.0.1"
localPort = 8080
subdomain = "nas"                  # 平台域名子域时
# 或
customDomains = ["nas.example.com"] # 自定义域名时

[[proxies]]
name = "lq-<tunnelID>--<ruleID>"
type = "tcp"
localIP = "127.0.0.1"
localPort = 22
remotePort = 20022
```

- 只包含 `enabled=1` 的规则；主隧道 `enabled=0` 时只输出头部（无代理，节点仍可连）。
- 返回值 `text/plain; charset=utf-8`，`X-Config-Hash` 为内容 sha256；`GET /api/tunnels/{id}/config` 下载时
  `Content-Disposition: attachment; filename="frpc-<name>.toml"`。
- 生成逻辑集中在 `internal/agentcfg`，管理端预览与 agent 下发共用同一函数，保证一致。

## 5. frps 侧匹配与状态

- 客户端 `user = lq-<tunnelID>`；代理名 `lq-<tunnelID>--<ruleID>`（frps 实际会加 `user.` 前缀）。
- 匹配：`proxy.user == "lq-"+tunnelID` 且 `proxy.name` 包含 `lq-<tunnelID>--<ruleID>`。
- 主隧道在线 = `/api/clients` 中存在该 user 且 online；状态：`online|offline|disabled|unknown`（10 秒无成功轮询 → unknown）。
- 规则状态 = 主隧道在线 && 代理 online（主隧道或规则禁用 → disabled）。
- 流量：按规则从 `todayTrafficIn/Out` 增量入小时桶（沿用现有逻辑，键为规则 ID），主隧道流量 = 其规则之和。

## 6. HTTP API v2

统一响应与错误格式沿用（`{error:{code,message}}`）。时间 UTC RFC3339，流量字节。

```
GET    /api/tunnels                        -> {items:[TunnelView], total}
POST   /api/tunnels        {name,note?}    -> 201 TunnelView（含 agent_key/install_url/config_url）
GET    /api/tunnels/{id}                   -> TunnelView（含 rules:[RuleView]）
PATCH  /api/tunnels/{id}   {name?,note?,enabled?} -> TunnelView
DELETE /api/tunnels/{id}                   -> {ok:true}（级联删除规则与样本保留）
POST   /api/tunnels/{id}/rotate-key        -> TunnelView（含新 agent_key/install_url/config_url）
GET    /api/tunnels/{id}/access            -> {agent_key, install_url, config_url}
GET    /api/tunnels/{id}/config            -> text/plain frpc.toml（附件下载）

POST   /api/tunnels/{id}/rules             -> 201 RuleView
PATCH  /api/tunnels/{id}/rules/{ruleID}    -> RuleView
DELETE /api/tunnels/{id}/rules/{ruleID}    -> {ok:true}

GET    /api/agent/config?id=&key=          -> text/plain + X-Config-Hash（免登录，校验 key）
GET    /api/agent/install.sh?id=&key=      -> shell 脚本（免登录）
GET    /api/agent/install.ps1?id=&key=     -> PowerShell 脚本（免登录）
GET    /api/tls/ask?domain=                -> 200/404（任意启用 http 规则命中即可）
```

视图：

```ts
TunnelView {
  id, name, note, enabled, online,
  status: 'online'|'offline'|'disabled'|'unknown', status_reason?,
  rules_count, active_rules, http_count, tcp_count, udp_count,
  traffic_today_in, traffic_today_out, traffic_today, cur_conns,
  remote_addr?, hostname?, version?, last_seen_at?,
  config_hash, config_updated_at,   // 当前生成配置的哈希与时间（用于“已保存”提示）
  agent_key_masked, agent_key?, install_url?, config_url?,
  rules?: RuleView[],
  created_at, updated_at
}
RuleView {
  id, tunnel_id, name, type, domain,
  local_ip, local_port, remote_port,
  public_url,        // http: https?://domain；tcp/udp: public_host:remote_port
  enabled,
  status, status_reason?, cur_conns,
  traffic_today_in, traffic_today_out, traffic_today,
  last_start_time?, created_at, updated_at
}
```

`overview` 的 `stats` 字段改为：

```json
{"tunnels_total":n,"tunnels_online":n,"rules_total":n,"rules_active":n,
 "conns":n,"traffic_today_in":n,"traffic_today_out":n,"traffic_today_total":n,
 "traffic_rate_in":n,"traffic_rate_out":n}
```

`overview.topology`：

```json
{"gateway":{"label":"公网入口","host":"203.0.113.10","ready":true},
 "nodes":[{"id":"t_x","name":"家里服务器","online":true,"rules":3,"traffic_today":123}]}
```

`overview.tunnels` 返回 `TunnelView[]`（不含 rules 明细），`overview.recent` 仍为 Activity。

`activity` 分类不变（tunnel/node→tunnel/gateway/auth/system；主隧道操作记 category=tunnel，规则操作也记 tunnel）。

## 7. 前端信息架构

- 侧栏：**总览 / 隧道 / 动态 / 设置**（删除「节点」）。
- `/tunnels`：主隧道卡片网格。
  - 卡片：名称、状态徽标、备注、服务器信息（hostname / remote_addr / 最后活跃 / frpc 版本）、
    规则统计（HTTP n · TCP n · UDP n）、今日流量、当前连接、配置哈希短码与「配置已同步/待同步」提示；
    操作：**进入配置**（主链接）、接入命令、下载 frpc.toml、更多（改名/轮换密钥/删除）。
  - 空状态：引导「新建隧道」并解释「一个主隧道 = 一台服务器，可包含多条端口映射」。
  - 新建弹窗：名称 + 备注（可选）→ 创建后进入详情并自动弹出接入命令。
- `/tunnels/:id`：隧道配置页。
  - 头部：返回、名称（可编辑）、状态、接入命令、下载配置、轮换密钥、删除。
  - 概览条：规则数、在线规则、今日流量、连接数、配置哈希（复制）、最近同步提示。
  - 「端口映射」表格/列表：类型徽标、名称、域名或公网地址（可复制）、本地目标、状态、连接、今日流量、
    启停开关、编辑、删除。
  - 「添加映射」抽屉：类型三选（HTTP / TCP / UDP）；
    HTTP：域名输入（提示可填自定义域名，如 `nas.example.com`；也可填平台域名子域，实时预览最终地址）；
    TCP/UDP：远程端口（20000-29999，可「随机可用端口」）；
    公共：名称（自动建议，可改）、本地 IP（默认 127.0.0.1）、本地端口；
    保存后关闭抽屉、刷新列表与配置哈希、提示「配置已更新，服务器将在 20 秒内自动同步」。
  - 「frpc.toml 预览」区块：等宽展示当前生成内容 + 复制 + 下载（仅登录可见）。
- 总览：指标改为「在线隧道 / 映射总数 / 今日流量 / 当前连接」；拓扑节点来自主隧道；
  隧道脉搏列表来自 `overview.tunnels` 的前若干条；其余（流量图、主机、动态）不变。

## 8. 验收

1. `go test ./...` / `go vet ./...` 通过；前端 `npm run build` 通过。
2. 本地真实 frps/frpc：建主隧道 → 加 HTTP(自定义域名 `nas.example.test`)、HTTP(平台子域 `nas`)、TCP、UDP 四条规则 →
   agent 只下发一个 frpc.toml（4 个 proxies）→ 启动后 4 条代理注册、状态 online →
   改一条规则（换端口/禁用）→ 配置哈希变化、重启 frpc 后生效 → 删除规则 → 配置移除 → 删除主隧道。
3. 域名冲突、保留词、端口冲突、超 50 条上限等校验返回 4xx 与中文错误。
4. 迁移：用现有生产数据（1 个 node + 3 条旧 tunnel）启动，主隧道与规则正确生成，旧数据保留在 legacy 表。
5. 生产：部署后旧数据迁移成功、frpc 用新配置能连上、面板可见主隧道与规则、配置预览可下载。
