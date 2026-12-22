# 岚桥 LANQIAO · 控制面后端（Go）

单二进制 Go 控制面：认证、主隧道/端口映射管理、活动与流量观测、官方 frps v0.72.1 Admin API 轮询、frpc 配置/安装脚本生成、静态前端托管。只使用标准库 `net/http`（Go 1.22+ method+path 路由）+ `modernc.org/sqlite`（纯 Go，无 CGO）+ `golang.org/x/crypto/bcrypt`。

v2 数据模型：**主隧道（一台服务器）= 一个 frpc 实例**，其下有多条**端口映射（规则）**；每个主隧道拥有专属的 frpc 配置与接入凭证，保存映射即自动更新配置。

## 目录结构

```
backend/
├── cmd/lanqiao/main.go        入口：环境变量/flag、初始化管理员、启动轮询与 HTTP 服务
├── internal/
│   ├── store/                 SQLite（WAL / busy_timeout / foreign_keys），主隧道、规则、设置、audit、samples、events、persist + v1→v2 迁移
│   ├── frps/                  Admin API 客户端 + 5s 轮询器（快照匹配、状态推导、流量采样、事件）
│   ├── api/                   HTTP 路由、认证/会话/限流/Origin 校验、各资源 handler、静态托管
│   ├── agentcfg/              frpc.toml 生成（主隧道 + 规则）、install.sh、install.ps1
│   └── host/                  /proc 指标（Windows 下优雅降级为 0）
├── go.mod / go.sum
└── README.md
```

## 构建与运行

需要 Go 1.24+。国内网络建议设置 `GOPROXY=https://goproxy.cn,direct`。

```powershell
$env:GOPROXY='https://goproxy.cn,direct'; $env:GOTOOLCHAIN='local'
cd backend
go build -o bin\lanqiao.exe ./cmd/lanqiao      # Linux: go build -o bin/lanqiao ./cmd/lanqiao
go test ./...
go vet ./...
```

```bash
# 生产（systemd 下全部走环境变量）
/opt/lanqiao/bin/lanqiao
# 可选 flag 覆盖环境变量：-addr 127.0.0.1:8088  -data-dir ./data  -web-dir ./web
```

首次启动时数据库没有管理员：

- 设置了 `LQ_ADMIN_PASSWORD` → 以该值创建 `admin`（**仅首次**；之后修改密码不会被执行环境变量覆盖）。
- 未设置 → 随机生成 16 位强密码写入 `<LQ_DATA_DIR>/initial-admin.txt`（0600），并在日志打印文件路径。
- `LQ_DEMO=1` 且未设置 `LQ_ADMIN_PASSWORD` → 使用契约约定的演示密码 `lanqiao-demo`（仅演示/本地）。

## 数据模型与迁移

新表 `tunnels`（主隧道）与 `rules`（端口映射）：

```sql
tunnels(id, name, note, agent_key, enabled, created_at, updated_at)
rules(id, tunnel_id REFERENCES tunnels(id) ON DELETE CASCADE, name, type(http|tcp|udp),
      domain, local_ip, local_port, remote_port, enabled, created_at, updated_at)
```

- `samples.tunnel_id` 现在存**规则 ID**（`r_xxx`），按规则统计流量再汇总到主隧道。
- `events.node_id` 存主隧道 ID、`events.tunnel_id` 存规则 ID（上下线事件文案为「主隧道/映射」）。
- 域名全平台唯一（唯一索引 `uq_rules_domain`，存储时已规范化为小写）；TCP/UDP 远程端口按类型唯一（`uq_rules_port`）。

**一次性迁移**（`store.Open` 时自动执行，幂等）：

- 若存在 v1 的 `nodes` 表且新 `tunnels` 为空：把 `nodes`→`legacy_nodes`、旧 `tunnels`→`legacy_tunnels`（改名保留数据，不删），
  再生成新 `tunnels`/`rules` 表；
- 每个 node → 一个主隧道（**沿用 node id/名称/密钥/创建时间**，因此 `user = lq-<id>` 与代理名对已部署的 frpc 保持不变，无需重新安装）；
- 每个旧 tunnel → 一条规则（**沿用旧 tunnel id**），旧 HTTP 子域 `nas` → 规则 domain = `nas.<settings.domain>`，旧 TCP/UDP 保留 remote_port；
- 迁移后写 `settings.schema_version=2`；`samples`/audit/events 等旧数据原样保留。

## 环境变量

| 变量 | 默认值 | 说明 |
|---|---|---|
| `LQ_ADDR` | `127.0.0.1:8088` | 监听地址。阶段一 IP 直连请设 `0.0.0.0:8088`；兼容别名 `LQ_LISTEN_ADDR` |
| `LQ_DATA_DIR` | `./data` | 数据目录（`lanqiao.db`、`initial-admin.txt`） |
| `LQ_WEB_DIR` | 空 | 前端 dist 目录；未设时依次尝试 `./web`、`./frontend/dist`；不存在则根路径给提示 |
| `LQ_DEMO` | 关 | `1` 开启演示模式（`/api/auth/me` 返回 `demo:true`，允许默认演示密码；不产生任何假数据） |
| `LQ_ADMIN_PASSWORD` | 空 | 首次初始化管理员密码 |
| `LQ_FRPS_API_URL` | `http://127.0.0.1:17500` | frps Admin API 地址 |
| `LQ_FRPS_API_USER` / `LQ_FRPS_API_PASSWORD` | `admin` / 空 | Admin API Basic Auth 凭据 |
| `LQ_FRPS_TOKEN` | 空 | 写入 frpc 配置的 `auth.token` |
| `LQ_FRPS_CONFIG` | 空 | 可选，指向 `frps.toml`：未显式设置的 admin 用户/密码/token 从此读取 |
| `LQ_PUBLIC_HOST` | `203.0.113.10` | `settings.public_host` 默认值（frpc `serverAddr`、TCP/UDP 公网地址） |
| `LQ_PANEL_URL` | 空 | `settings.panel_url` 默认值；为空时由请求 `Host` + `X-Forwarded-Proto`/TLS 推断 |
| `LQ_DOMAIN` | `frp.example.com` | `settings.domain` 默认值（平台域名后缀、`/api/tls/ask`） |
| `LQ_DOMAIN_READY` | `false` | 域名阶段是否就绪（HTTP 规则 `public_url` 用 https） |
| `LQ_CLIENT_DOWNLOAD_URL` | 空 | `settings.client_download_url`（兼容别名 `LQ_FRPC_DOWNLOAD_URL`）；为空时安装脚本回退 GitHub v0.72.1 release |
| `LQ_SERVER_TIMEZONE` | `Asia/Shanghai` | `settings.client.server_timezone` |
| `LQ_FRPS_SERVER_PORT` | `7000` | **本地联调专用**：写入 frpc 配置的 `serverPort`；生产保持默认 7000 |
| `DEBUG` | 关 | `1` 时以 debug 级别输出 API 请求日志（默认不刷请求日志） |

## 认证与安全

- 密码 bcrypt cost 10；会话为 32 字节随机令牌，存内存，HttpOnly Cookie `lq_session`，`SameSite=Lax`，12 小时过期，HTTPS（TLS 或 `X-Forwarded-Proto: https`）时带 `Secure`；重启后端需重新登录。
- 登录限流：同一 IP 连续失败 5 次锁定 60 秒，之后每次再失败退避 +60 秒（上限 6 分钟），成功登录清零。
- 所有写方法（POST/PATCH/PUT/DELETE）校验 `Origin` 同源（无 `Origin` 的非浏览器客户端放行）；带 JSON 请求体的写接口要求 `Content-Type: application/json`（否则 415）。请求体上限 1 MiB。
- 所有 SQL 参数化；`UpdateTunnel`/`UpdateRule` 的动态列名仅来自代码内固定集合。
- 错误统一 `{"error":{"code","message"}}`，中文可读；500 不返回内部细节。
- 静态文件用 `http.Dir` + SPA fallback（不吞 `/api`）；`/api/*` 未匹配返回 JSON 404。
- `agent_key` 为 32 hex 随机串，DB 存明文（数据目录 0700、数据库文件 0600，仅服务用户可读）；管理 API 列表只返回掩码，仅创建/轮换/access 响应返回一次明文；DB 不存任何明文密码。
- frps token 仅在 `/api/agent/config`（需 tunnel id+key）与生成的 frpc.toml 中出现；`/api/settings` 只返回掩码。

## frps 集成（v0.72.1）

- 只读轮询 `GET /api/serverinfo`、`/api/clients`、`/api/proxy/{http,tcp,udp}`（Basic Auth，单次超时 4s）。frps 不可达只记录错误，管理 API 照常 200。
- 主隧道在线：`clients` 中存在 `user == "lq-"+tunnelID` 且 `online == true`。
- 规则匹配：`proxy.user == "lq-"+tunnelID` 且 `proxy.name` **包含** `lq-<tunnelID>--<ruleID>`（frps 实际注册名为 `lq-<tunnelID>.lq-<tunnelID>--<ruleID>`）。
- 主隧道状态：`disabled`（未启用）→ `unknown`（最近 10s 无成功轮询）→ `offline` → `online`。
- 规则状态：`disabled`（规则或主隧道禁用）→ `unknown`（数据延迟）→ `offline`（主隧道离线）→ `online` → `pending`（主隧道在线、代理未注册）。
- `lastStartTime` 为 frps 本地时间 `MM-DD HH:MM:SS`（无年份），按当前年份补全并处理跨年，转 UTC RFC3339。
- 流量采样：每 15 秒把每条在线代理的当日计数增量写入 `samples`（键为规则 ID），同时写 `persist.traffic_counters` 防重启重复/漏算；主隧道流量 = 其规则之和。主隧道/规则上下线写 `events`；控制面重启后首个成功轮询只建立基线、不重复写事件。
- `overview.series`：`24h` 按小时（25 个桶）、`7d`/`30d` 按天（8/31 个桶），无数据桶补 0。

## Agent 接入（主隧道 = 一台服务器 = 一个 frpc）

- `GET /api/agent/config?id=&key=` → `text/plain` frpc.toml（免登录，按 tunnel id + agent_key 鉴权），响应头 `X-Config-Hash` 为内容 sha256 hex。
- 每个主隧道一份配置：`serverAddr = settings.public_host`、`serverPort = LQ_FRPS_SERVER_PORT`（默认 7000）、`user = "lq-<tunnelID>"`、
  `auth.method="token"` + `auth.token`、`loginFailExit=false`、`transport.tls.enable=true`、`log.level="info"`；仅包含 `enabled=1` 的规则；主隧道禁用时只输出头部。
  - HTTP 规则：平台域名子域（`*.frp.example.com`）写 `subdomain`；其它写 `customDomains = ["域名"]`。
  - TCP/UDP 规则写 `remotePort`。
- `GET /api/agent/install.sh?id=&key=` → `text/x-shellscript`：root/curl/tar/systemd 检查；下载 frpc 到 `/usr/local/bin/frpc-lanqiao`；写 `/etc/lanqiao-client/frpc.toml`（0600）与 `lanqiao-frpc.service`；写同步器 `lanqiao-sync.sh` + `.timer`（20 秒），同步脚本比较 `X-Config-Hash` 与本地 sha256，变化时原子替换并 `systemctl restart lanqiao-frpc.service`。
- `GET /api/agent/install.ps1?id=&key=` → 简版 PowerShell（UTF-8 BOM）。
- 轮换密钥后旧 key 立即失效（config/install.sh/install.ps1 均 401）。

## 域名与端口校验

- `name` 1–64 字符；`type` http|tcp|udp；`local_ip` 非空、无空白、≤64（默认 `127.0.0.1`）；`local_port` 1–65535。
- HTTP `domain`：规范化（去 `http(s)://`、去路径、去尾部 `.`、转小写）；格式 `^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)+$`、总长 ≤253、至少两段；全平台唯一（忽略大小写）。
  - 以 `.<平台域名>` 结尾 → 取前缀段做 `subdomain`（前缀只允许单段、小写字母数字连字符，且不能是保留词；前缀含 `.` 时按自定义域名处理）。
  - 否则写 `customDomains`（域名需已解析到服务器，仅为提示，不阻断）。
- TCP/UDP `remote_port` 20000–29999；同类型唯一（TCP 与 UDP 可各用一次）。
- 一个主隧道内允许混合类型，软上限 50 条（超出返回 400）。
- 保留词（仅平台子域生效）：www/panel/api/admin/frp/frps/frpc/mail/app/demo/web/... 等。

## API 摘要

全部在 `/api/*`。公开：`POST /api/auth/login`、`GET /api/health`、`GET /api/agent/{config,install.sh,install.ps1}`、`GET /api/tls/ask`。其余需登录：

- `POST /api/auth/logout`、`GET /api/auth/me`、`POST /api/auth/password {current_password,new_password}`（新密码 8–128 位）
- `GET /api/overview?range=24h|7d|30d` → `stats`（tunnels_total/tunnels_online/rules_total/rules_active/conns/traffic_*）、`topology`（gateway + nodes 来自主隧道）、`tunnels`（TunnelView[]，不含 rules 明细）、`recent`
- `GET/POST /api/tunnels`、`GET/PATCH/DELETE /api/tunnels/{id}`（GET 含 `rules`）
- `POST /api/tunnels/{id}/rotate-key`、`GET /api/tunnels/{id}/access` → `{agent_key, install_url, config_url}`
- `GET /api/tunnels/{id}/config` → `text/plain` frpc.toml（附件下载，`Content-Disposition: attachment; filename="frpc-<name>.toml"`）
- `POST /api/tunnels/{id}/rules`、`PATCH/DELETE /api/tunnels/{id}/rules/{ruleID}`
- `GET /api/activity?category=&limit=50`、`GET/PATCH /api/settings`

`TunnelView` 含 `rules_count/active_rules/http_count/tcp_count/udp_count/traffic_today*/cur_conns/remote_addr/hostname/version/last_seen_at/config_hash/config_updated_at/agent_key_masked/agent_key?/install_url?/config_url/rules?`。
`RuleView` 含 `tunnel_id/name/type/domain/local_ip/local_port/remote_port/public_url/enabled/status/status_reason?/cur_conns/traffic_today*/last_start_time?/created_at/updated_at`。

删除主隧道级联删除规则，历史样本保留；删除节点路由已移除（v1 `/api/nodes` 不再注册，返回 404）。

## 测试

```powershell
$env:GOPROXY='https://goproxy.cn,direct'; $env:GOTOOLCHAIN='local'
cd backend
go test ./...
go vet ./...
```

- `internal/store`：设置种子不覆盖、主隧道 CRUD、规则 CRUD 与级联删除、域名/端口唯一、样本累加、audit/events、计数器持久化、**v1→v2 迁移**（造 v1 库跑迁移，断言主隧道/规则/legacy 表/schema_version、幂等重开）。
- `internal/agentcfg`：frpc 配置（自定义域名 + 平台子域 + TCP/UDP 混合 + 禁用规则排除 + 禁用主隧道仅头部）、PlatformSubdomain、TOML 转义、sha256、安装脚本关键内容。
- `internal/frps`：主隧道/规则状态推导、ParseStartTime（含跨年）、快照匹配（前缀 name）、流量增量（含计数回退）、frps 不可达。
- `internal/api`（httptest）：登录/登出/me、失败限流 429、主隧道 CRUD + 掩码、规则校验（保留词/非法域名/域名规范化/重复域名/端口范围/重复端口/跨类型同端口/50 条上限）、agent config 鉴权与哈希、配置下载 Content-Disposition、tls ask（平台子域 + 自定义域名）、Origin 校验、settings、overview 的 v2 stats 形状。
- `internal/host`：Windows 下降级不崩溃。

## 本地联调（真实 frps v0.72.1）

Windows 本机的 7000 端口落在系统保留区间，frps 无法绑定，因此提供 `LQ_FRPS_SERVER_PORT` 让生成配置的 `serverPort` 指向测试实例端口；Linux 生产保持默认 7000。联调端口：frps 数据面 17000、Admin API 17500、vhost HTTP 18080。

```powershell
# 1) 测试 frps（transport.tls.force=true，客户端强制 TLS）
#    frps.toml:
#      bindPort = 17000
#      auth.method = "token"; auth.token = "e2e-token-123"
#      webServer.addr="127.0.0.1"; webServer.port=17500; webServer.user="e2eadmin"; webServer.password="e2epass"
#      vhostHTTPPort=18080; subDomainHost="frp.local"
#      allowPorts=[{start=20000,end=29999}]
#      transport.tls.force = true
.\frps.exe -c frps.toml

# 2) 控制面
$env:LQ_ADDR='127.0.0.1:18088'; $env:LQ_DATA_DIR='.\data-e2e'; $env:LQ_ADMIN_PASSWORD='e2e-admin-pass-123'
$env:LQ_FRPS_API_URL='http://127.0.0.1:17500'; $env:LQ_FRPS_API_USER='e2eadmin'; $env:LQ_FRPS_API_PASSWORD='e2epass'
$env:LQ_FRPS_TOKEN='e2e-token-123'; $env:LQ_PUBLIC_HOST='127.0.0.1'; $env:LQ_DOMAIN='frp.local'; $env:LQ_FRPS_SERVER_PORT='17000'
.\bin\lanqiao.exe

# 3) 登录后建主隧道 + 4 条规则（HTTP 自定义域名 / HTTP 平台子域 / TCP / UDP），下载配置并启动 frpc
curl.exe -sS "http://127.0.0.1:18088/api/agent/config?id=<tunnelID>&key=<agent_key>" -o frpc.toml
.\frpc.exe -c frpc.toml
```

已实测（本机真实 frps v0.72.1 + frpc v0.72.1，`transport.tls.force=true` + `transport.tls.enable=true`）：建主隧道 + HTTP 自定义域名（`customDomains=["nas.example.test"]`）、HTTP 平台子域（`subdomain="nas"`）、TCP、UDP 四条规则 → agent 只下发一个 `frpc.toml`（4 个 proxies）→ 启动 frpc 后 4 条代理 `online`、总览 `tunnels_online=1`、`rules_active=4`、主隧道 `status=online`（remote_addr/version/hostname 来自 frps）→ 改 TCP 规则端口 20022→20023 后 `X-Config-Hash` 变化、重启 frpc 后生效 → 删除规则后配置移除代理 → 删除主隧道级联清空。

## 与契约的偏差 / 补充说明

1. **`LQ_FRPS_SERVER_PORT`（新增，默认 7000）**：仅用于本机 Windows 保留端口冲突时的联调；不设时行为与契约一致（`serverPort = 7000`）。`/api/settings.gateway.frps_port` 返回该值。
2. **`LQ_DEMO`**：按契约 §8，`LQ_DEMO=1` 且未设 `LQ_ADMIN_PASSWORD` 时默认演示密码 `lanqiao-demo`；演示模式不生成任何假数据，仍真实轮询 frps（不可达时照常降级）。
3. **额外环境变量**：`LQ_DOMAIN`、`LQ_DOMAIN_READY`、`LQ_CLIENT_DOWNLOAD_URL`（别名 `LQ_FRPC_DOWNLOAD_URL`）、`LQ_SERVER_TIMEZONE`、`LQ_FRPS_SERVER_PORT`、`LQ_LISTEN_ADDR`（别名）、`DEBUG`；额外 flag `-addr`、`-data-dir`（`-web-dir` 为契约要求）。
4. **Content-Type 校验范围**：对解码 JSON 请求体的写接口严格校验 `application/json`（否则 415）；无请求体的写操作（`POST /api/auth/logout`、`POST /api/tunnels/{id}/rotate-key`）只做 Origin 校验，不强制 Content-Type。
5. **`/api/settings` 的 `gateway.panel_url`**：返回实际生效的面板地址（`settings.panel_url` 为空时由当前请求推断）；`client.frpc_download_url` 返回设置值（可能为空字符串，安装脚本再回退默认地址）。
6. **`install.ps1`** 带 UTF-8 BOM 输出；`Content-Type` 为 `text/plain; charset=utf-8`。
7. **HTTP 规则 `public_url`**：`domain_ready=false` 时 `http://<domain>`，`true` 时 `https://<domain>`；TCP/UDP 为 `<public_host>:<remote_port>`（不含 scheme）。
8. **`GET /api/agent/*` 未带/错误 key** 返回 401 JSON 错误（而非 404），不泄露主隧道是否存在。
9. **`LQ_PUBLIC_HOST` 默认值** `203.0.113.10`；本地/测试请显式设 `127.0.0.1`。
10. **`LQ_ADDR` 默认 `127.0.0.1:8088`**：阶段一直接 IP:8088 访问时部署环境需设 `0.0.0.0:8088`；反代场景保持回环监听并依赖 `X-Forwarded-Proto` 判定 HTTPS Cookie 与面板 URL。
11. **迁移的域名回退**：迁移读 `settings.domain` 拼旧 HTTP 子域的规则域名；若 v1 库从未写入 `domain`（极罕见），回退默认 `frp.example.com`（与 `LQ_DOMAIN` 默认一致）。
12. **`TunnelView.rules` 恒为数组**：列表/总览返回空数组 `[]`（不含明细），单隧道详情返回完整 `RuleView[]`；避免前端对 `null`/缺省做两套判断。
