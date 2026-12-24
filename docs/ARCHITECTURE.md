# 架构简述

## 1. 三个进程 + 一类节点

```
┌──────────────────────────── 云服务器（有公网 IP）───────────────────────────┐
│  Caddy :443   ── panel.example.com ───────────────► lanqiao 127.0.0.1:8088 │
│               ── play.example.com ──► (单机) 127.0.0.1:18090  playd         │
│               ── play.example.com ──► (拆分) 127.0.0.1:18080  frps vhost    │
│               ── *.example.com / 自定义域 ───────► frps 18080               │
│  frps  :7000 控制 / :18080 HTTP vhost / :17500 管理 API / 20000-29999 端口   │
│  lanqiao（Go, SQLite lanqiao.db）= 后台管理端：隧道/映射/节点表/审计          │
└────────────────────────────────────────────────────────────────────────────┘
        ▲ frpc 出站（7000，TLS + token）                       │ 家里 / 内网（无公网 IP）
        │                                                     ▼
   用户电脑/服务器 frpc  ──映射──► 用户的内网服务       playd 127.0.0.1:18090（可放家里）
                                                        = 用户端网页(userweb) + API + 游戏中继 + 下载/更新 + play.db
   FRP 节点（可多台云主机）：只跑 frps；后台「节点管理」生成命令安装、自动探测在线
```

## 2. 各进程职责

### lanqiao（后台管理端控制面，:8088）
- 管理员登录（bcrypt + cookie session）、设置、审计动态
- 主隧道（= 一台服务器/账号）与端口映射规则（HTTP / TCP / UDP），生成 frpc 配置
- 与 frps 管理 API 通信（流量统计、代理状态）
- `/api/tls/ask`：Caddy on-demand TLS 的域名白名单
- 节点管理：`frp_nodes` 表 + `GET/POST /api/nodes`、`DELETE /api/nodes/{id}`、`POST /api/nodes/{id}/probe`、公开 `GET /api/node/install.sh?token=`、`POST /api/node/register`、`POST /api/node/heartbeat`；后台每 15s 探测各节点 bind 端口
- `/api/play-admin/*`：带登录态代理到 playd 管理接口（地址由 `LQ_PLAY_ADMIN_URL` 决定）

### playd（联机服务端 + 用户端网页，127.0.0.1:18090）
- 静态站点：`userweb/`（handbook-v2 手账风用户端，`//go:embed userweb/*`）+ 下载/更新
- 用户系统：注册（邮箱验证码 / 邀请码）、密码登录、**邮箱验证码登录**、**忘记密码（验证码重置）**、会话（30 天）、资料/头像
- 邮件：`mail_template.go` 生成二次元手账风 HTML 验证码邮件（看板娘以 CID 内嵌；纯文本回退）
- 用户 FRP：自建隧道（最多 2 个/人，10 条映射/隧道）、生成 frpc.toml、流量检测（读 frps 管理 API）
- 游戏联机：好友、6 位房间码、`/ws` 在线状态与信令、`/relay` 双向中继（房主/成员各一条 WS）
- 音乐：`/api/user/music/search`、`/api/user/music/url`（公共接口代理）；B 站：`/api/user/bili/search?page=&page_size=`（服务端代理 + 风控重试）、`/api/user/bili/popular`
- 管理接口 `/api/admin/*`（密码登录）与 `/api/internal/tls-ask`

数据：`play.db`（users / sessions / email_codes / auth_codes / friends / rooms / room_members / usage / updates…）、`updates/`。

### Windows 客户端（apps/play-client）
- C# WinForms，.NET Framework 4.8，单文件 exe；服务器地址可切换（命令行/环境变量/界面/`server.txt`/内置默认）
- WebSocket `/ws`（在线）、`/relay`（中继）、`/api/client/update/latest`（更新）

### FRP 节点（frps）
- 独立 frps 实例，仅做流量入口（7000/18080/20000-29999），token 与控制面一致
- 接入脚本由后台内嵌模板 `backend/internal/api/node_install.sh.tmpl` 渲染，装 frps + ufw + 回调 register

## 3. 关键数据流

- **用户建隧道**：浏览器 → playd `/api/user/tunnels*` → 生成 frpc.toml（`serverAddr=PLAY_FRP_SERVER_ADDR`、token、规则）→ 用户在自己机器上跑 frpc → 连云 frps
- **用户 HTTP 映射访问**：浏览器 → `xxx.example.com` → 云 Caddy(443，on-demand TLS 问 lanqiao `/api/tls/ask`) → frps 18080 → 用户 frpc → 用户内网服务
- **联机**：客户端 A/B → `play.example.com/relay`（拆分部署时经云 Caddy → frps → 家里 playd）→ playd 在内存中互转字节
- **节点上线**：后台创建节点 → 新机 `curl install.sh` → frps 启动 + ufw + `POST /api/node/register` → 后台 15s 探测 7000 → `online`

## 4. 设计边界（如实）

- 单节点（主 frps）承载用户隧道；节点管理目前只做到「接入 + 在线探测」，**多节点分配 / 故障切换 / 自动 DNS / 泛域名证书分发未接入**
- playd 的 `/relay` 与网页在同一进程：若 playd 放家里，联机中继流量会经过家里上行；把中继拆到节点的阶段 C 未做
- 邮件验证码依赖你自己的 SMTP；不配置则仅密码登录/注册可用
- 反穿模式所有网页静态资源都走家里上行带宽（大字体/大图首次加载可能慢）
