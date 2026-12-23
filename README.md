# 岚桥 LANQIAO

> 自托管的个人 FRP 隧道控制台 · 官方 frps 内核 · Go 控制面 · 为 2C2G 小服务器而生

岚桥把「内网穿透」做成一个清晰的个人控制台：**一条主隧道 = 一台服务器 = 一份专属 frpc 配置与接入密钥**；
一条主隧道里可以放任意多条端口映射（HTTP 站点、TCP、UDP）。保存映射即自动更新配置，服务器上的同步器 20 秒内自动生效，无需手动重启 frpc。

支持自定义域名与根域名快捷选择、游戏联机预设（Minecraft Java / 基岩版等）、Caddy 按需自动 HTTPS、实时在线状态与流量观测、审计日志。

当前版本 **v2.9.5** · [Apache License 2.0](LICENSE)

另含 **岚桥联机 LANQIAO PLAY**（Minecraft 好友联机：服务端中转 + Windows 客户端 + Web 管理端）——见 [docs/PLAY.md](docs/PLAY.md)。**平台已统一**：`frp.fmjj.top` 一个入口里管理 FRP 隧道/映射（隧道·动态）与游戏联机（玩家门户·联机管理）；`play.fmjj.top` 继续做联机 API/下载端点。


**一键部署联机服务端（新服务器，root）**：`curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install-play.sh | sudo bash`（按提示填域名/邮箱/管理密码，自动装 playd + Caddy + HTTPS + 客户端 server.txt）。

> 如果 raw.githubusercontent 访问不了，用镜像：`curl -fsSL https://ghproxy.net/https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install-play.sh | sudo bash`客户端服务器地址可自定义（exe 同目录 `server.txt` / `--server` / `LQ_PLAY_SERVER`），换服务器/换域名部署见文档。

GitHub 仓库：<https://github.com/Q-zhiai/lanqiao-FRP>

---

## 特性

- **主隧道 + 多条映射**：一个主隧道对应一台服务器（一个 frpc 实例），HTTP / TCP / UDP 可混合配置。
- **专属 frpc 配置**：每个主隧道一份 `frpc.toml` 与独立 `agent_key`；随时可复制接入命令、下载配置。
- **保存即同步**：映射增删改后配置哈希变化，客户端（官方 frpc + 同步器）20 秒内自动拉取并热重启。
- **域名自由**：HTTP 映射可填任意域名；也可在设置里维护多个「根域名」，添加映射时只填名字 + 下拉选根域名。
- **TCP / UDP 也能命名**：给端口映射配一个访问域名（`ssh.example.com:20022`、`mc.example.com:25565`）。
- **游戏联机预设**：Minecraft Java / 基岩版、Palworld、Terraria、Valheim、CS2、Rust、Factorio 等 12 个预设，一键填好协议/端口/名字/域名。
- **一键迁移**：设置页导出迁移包（DB + 密钥 + 域名信息）→ 新服务器 `install.sh --bundle 包 --cf-token <CF Token>` 一键恢复，自动把 Cloudflare A 记录切到新 IP、按旧域名重签 HTTPS；客户端用域名接入 + 自动同步，DNS 生效后自动连上新机。
- **自动 HTTPS**：Caddy v2 + on-demand TLS（Let's Encrypt，TLS-ALPN-01），按映射域名白名单签发；未知域名拒绝签发。
- **安全默认**：单管理员 bcrypt 密码、HttpOnly + Secure 会话 Cookie（12h）、登录失败限流、写接口 Origin 校验、
  agent key 认证、frps 强制 TLS、systemd 沙箱与内存上限。
- **可观测**：主隧道/映射在线状态、连接数、今日流量、24h/7d/30d 流量曲线、主机 CPU/内存/磁盘/负载、审计动态。
- **轻量**：Go 单二进制 + SQLite（WAL），无 Redis、无 Node 常驻；实测 frps ≈ 20 MB、控制面 ≈ 10–20 MB、Caddy ≈ 50 MB。

---

## 架构

```
                         ┌──────────────────────────── 服务器 47.x.x.x ────────────────────────────┐
  浏览器 ──HTTPS/443──▶  │ Caddy（按需 TLS，/api/tls/ask 白名单）                                  │
                         │   ├─ Host = 面板域名  ──▶ 127.0.0.1:8088  Go 控制面 (SQLite / 静态前端) │
                         │   └─ 其它 Host        ──▶ 127.0.0.1:18080 frps vhost HTTP               │
                         │                                                                    │
  frpc（家里/云上）──TCP/7000（强制 TLS）──▶ frps v0.72.1                                       │
                         │   ├─ vhost HTTP  ──▶ 各 HTTP 映射                                   │
                         │   ├─ TCP/UDP 20000-29999 ──▶ 各 TCP/UDP 映射                        │
                         │   └─ 127.0.0.1:17500 Admin API ◀── 控制面 每 5s 轮询（状态/流量）   │
                         └────────────────────────────────────────────────────────────────────┘
```

- **数据面**：官方 [frps](https://github.com/fatedier/frp) v0.72.1（单独 systemd 单元 `lanqiao-frps`，与控制面解耦）。
- **控制面**：Go 1.24，标准库 `net/http` + `modernc.org/sqlite`（纯 Go，无 CGO）+ bcrypt；静态托管前端。
- **前端**：React 19 + TypeScript + Vite，手写 SVG 图表与设计系统，零重型 UI 库，字体本地打包。
- **TLS**：Caddy v2（单一 `:443` on-demand TLS 站点；面板域名走控制面，其余域名走 frps vhost）。

更多细节：[架构与接口契约](docs/ARCHITECTURE.md)

---

## 快速开始

### 服务器要求

- Ubuntu 22.04+ / Debian 12+，x86_64（amd64），systemd，root 权限
- 内存 ≥ 1 GB（2C2G 很宽裕），磁盘 ≥ 2 GB
- 公网 IP；在云厂商安全组放行：

| 端口 | 协议 | 用途 |
| --- | --- | --- |
| 8088 | TCP | 面板（IP 模式）。走域名 HTTPS 后可关闭 |
| 7000 | TCP | frpc 接入 |
| 20000-29999 | TCP + UDP | TCP / UDP 映射端口（游戏联机需要 UDP） |
| 80 / 443 | TCP | 域名 + 自动 HTTPS 模式 |

> 18080、17500 不要对公网放行（前者只给 Caddy 反代，后者是本机 Admin API）。

### 一键安装

[install.sh](install.sh) 默认从本仓库的 GitHub Releases 下载 `lanqiao-linux-amd64.tar.gz`（`LANQIAO_DEFAULT_REPO="Q-zhiai/lanqiao-FRP"`，可用 `--repo` 覆盖）。

```bash
# IP 模式（只用 http://IP:8088）
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install.sh | sudo bash

# 域名 + 自动 HTTPS 模式（需先把域名 A 记录指向服务器，且安全组放行 80/443）
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install.sh \
  | sudo bash -s -- --domain frp.example.com --email you@example.com
```

DNS 规划（域名模式）：

| 记录 | 类型 | 值 |
| --- | --- | --- |
| `frp.example.com`（面板） | A | 服务器公网 IP |
| `*.frp.example.com`（映射子域） | A | 服务器公网 IP |

Cloudflare 请用「灰云 / 仅 DNS」；橙云会阻断 ACME 校验。

### 本地发布包安装（离线 / 自己构建）

```bash
# 先构建（见下方「从源码构建」），得到 dist/lanqiao-linux-amd64.tar.gz
sudo bash install.sh --release-file ./dist/lanqiao-linux-amd64.tar.gz --yes
```

`install.sh --help` 可查看全部参数（`--domain`、`--tunnel-domain`、`--email`、`--public-host`、`--release-url`、`--no-https`、`--take-over-7000`、`--dry-run` 等）。

### 安装之后

```bash
# 初始管理员密码（只存于 root 可读文件）
grep '^LQ_ADMIN_PASSWORD=' /etc/lanqiao/lanqiao.env | cut -d= -f2-
```

打开面板 → 登录 `admin` → **设置** 里改掉初始密码。

---

## 使用说明

### 1. 主隧道（= 一台服务器）

**隧道 → 新建隧道**，填名称（如 `家里 NAS`）→ 创建后自动弹出**接入命令**：

```bash
curl -fsSL "http://<面板>/api/agent/install.sh?id=<id>&key=<key>" | sudo bash -s --
```

脚本会在那台服务器上安装 frpc 0.72.1，写配置和 systemd 服务 `lanqiao-frpc`，并装一个每 20 秒检查配置哈希的同步器。
之后在面板里改映射，20 秒内自动同步。

### 2. 添加映射

进入主隧道 → **添加映射**：

| 类型 | 填什么 | 访问方式 |
| --- | --- | --- |
| **HTTP** | 域名（名字 + 根域名，或自定义完整域名）、本地 IP:端口 | `https://<域名>`（Caddy 自动证书） |
| **TCP** | 远程端口 20000-29999、本地 IP:端口；可选访问域名 | `<域名或IP>:<远程端口>`，如 `ssh -p 20022 root@ssh.example.com` |
| **UDP** | 同上 | `<域名或IP>:<远程端口>`，如游戏客户端连 `mc.example.com:25565` |

- **根域名快捷选择**：在「设置 → 可选根域名」维护一组根域名（默认是平台域名）。添加 HTTP 映射时
  只需输入名字（如 `nas`）+ 下拉选根域名 → 自动拼出 `nas.example.com`。
- **游戏预设**：添加映射时顶部「游戏预设」下拉，选一个游戏自动填好协议、本地端口、远程端口、映射名称和访问域名，仍可手动修改。
  详见 [游戏联机指南](docs/GAME-SERVERS.md)。
- 每个映射可单独启停；停用会从 `frpc.toml` 移除但不丢记录。
- 隧道详情页底部实时预览 / 复制 / 下载当前 `frpc.toml`（默认隐藏 token，可点「显示密钥」）。

### 3. 域名与 HTTPS

- 面板与映射共用一个 Caddy：`frp.example.com` → 控制面；`*.frp.example.com` 与任意自定义域名 → frps vhost。
- 证书由 Let's Encrypt 按需签发（首次访问某域名时）；仅「面板域名」和「已启用的 HTTP 映射域名」在
  `/api/tls/ask` 白名单内，其它域名拒签，避免被刷证书配额。
- 已有服务器可以后补域名：`sudo bash /opt/lanqiao/deploy/setup-https.sh --email you@example.com --panel-domain frp.example.com --tunnel-domain example.com`。
  之后到「设置 → 可选根域名」把 `example.com` 加进去即可使用 `xxx.example.com`。
- 80 端口空闲时 Caddy 会顺带接管 HTTP→HTTPS 301；被 nginx/宝塔占用时自动退化为 443-only（TLS-ALPN-01）。

### 4. 忘记密码 / 重置密码

```bash
sudo systemctl stop lanqiao
printf '%s' '新密码' | sudo runuser -u lanqiao -- /opt/lanqiao/bin/lanqiao -data-dir /opt/lanqiao/data -reset-password
sudo systemctl start lanqiao
```

### 5. 迁移到新服务器（一键迁移）

服务器快到期 / 要换机时：

1. **旧面板 → 设置 → 迁移与备份 → 下载迁移包**。得到 `lanqiao-migrate-<时间>.tar.gz`，内含：SQLite 一致性快照（隧道 / 映射 / 设置 / 流量 / 审计、管理员密码哈希）、frps 密钥（`secrets.env`）、域名与入口信息（`manifest.json`）。建议在低峰时导出，导出后旧面板的新写入不会进包。
2. 新服务器（Ubuntu 22.04+ / Debian 12，amd64）安全组放行 `8088/7000/20000-29999`（+`80/443`）。把迁移包传上去，执行一条命令：

   ```bash
   curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install.sh -o install.sh
   sudo bash install.sh --bundle ./lanqiao-migrate-20261222-193806.tar.gz --cf-token <Cloudflare_API_Token>
   ```

3. 脚本依次：装同版本 → 恢复数据库与 frps 密钥 → 重写 `lanqiao.env` / `frps.toml` → `setup-https.sh` 按旧域名在新机重新签发 HTTPS 证书 → 如果给了 Cloudflare Token：把 `example.com` 里所有指向旧 IP 的 A 记录改成新机 IP → 等解析生效并验证 HTTPS → 打印结果。
4. 客户端：`public_host` 已是域名（`frp.example.com`），frpc 使用域名接入 + 20 秒自动同步；DNS 生效后各节点会自动拉取新配置并连上新机，**不用改客户端**。（仍写死旧 IP 的旧客户端需要改 `serverAddr` 或重新执行接入命令。）
5. 验证新面板（隧道 / 映射 / 流量 / 审计都在）后，再停掉/释放旧服务器。旧机数据保留，可作回退。

Cloudflare API Token 权限：`Zone → Zone → Read` + `Zone → DNS → Edit`（范围限 `example.com` 即可）。把 token 存到旧机 `/opt/lanqiao/data/cloudflare.env`（内容 `CF_API_TOKEN=...`、`CF_ZONE=example.com`，`chown lanqiao:lanqiao; chmod 600`）后，导出的迁移包会自动带上它，新机 `--bundle` 一条命令即可自动切 DNS，无需再传 `--cf-token`（命令行 `--cf-token` 仍可覆盖）。不用 `--cf-token` 也行，脚本会提示手动把 zone 里指向旧 IP 的 A 记录改到新 IP。也可单独跑 `deploy/migrate-dns.sh --token ... --zone example.com --old-ip <旧IP>`（`--dry-run` 可先预览）。

> 说明：`install.sh --bundle` 默认不交互；--public-host 不传时会自动探测新机 IP。若旧包的 `public_host` 是 IP，导入时会把新机 IP 写回；若已是域名则保持域名只切 DNS。



## 岚桥联机（LANQIAO PLAY）

给朋友用的《我的世界》Java 版联机工具，与本仓库一体：

- **联机服务端** `cmd/playd`（Go）：邮箱注册/登录、好友、6 位房间码、WebSocket 信令、房间流量中转、客户端更新分发/推送；管理端在岚桥主面板的「联机管理」（`PLAY_ADMIN_PATH` 可设隐藏独立页，`/admin` 默认 404）；线上地址 `https://play.<你的域名>`（本仓库线上实例：`https://play.fmjj.top`）。
- **Windows 客户端** `apps/play-client`（C# WinForms 原生，无 WebView2；单文件 `LanqiaoPlay.exe` 约 170 KB、内存约 60 MB、圆角 UI + DPI 清晰）：注册登录 → 加好友 → 创建/加入房间 → 房主填 Minecraft 端口开中转，成员拿 `127.0.0.1:<端口>` 直接连接；支持服务器推送更新；服务端地址可自定义：登录页「切换服务器」自动检测并保存（`server.txt` / `--server` / `LQ_PLAY_SERVER`）。
- 详细架构、协议、部署与构建步骤：[docs/PLAY.md](docs/PLAY.md)。

---

## 从源码构建

依赖：Go ≥ 1.24、Node.js ≥ 20（npm）、（可选）frp 官方二进制。

```bash
# 后端
cd backend
go test ./...
go build -o bin/lanqiao ./cmd/lanqiao

# 前端
cd frontend
npm ci
npm run build          # tsc --noEmit && vite build → dist/

# 发布包（Go 交叉编译 linux/amd64 + 前端 + frps/frpc + deploy）
#   Linux/macOS:  bash scripts/build.sh --version v2.3.0
#   Windows:      pwsh -File scripts\build.ps1 -Version v2.3.0
```

`scripts/build.*` 会生成 `dist/lanqiao-<ver>-linux-amd64.tar.gz` 以及稳定命名的 `dist/lanqiao-linux-amd64.tar.gz`。
把后者上传到 GitHub Release 即可配合 `install.sh` 一键安装。

本地开发：

```bash
cd backend && LQ_ADMIN_PASSWORD=dev-password go run ./cmd/lanqiao   # 默认 127.0.0.1:8088，数据 ./data
cd frontend && npm run dev                                        # 5173，/api 代理到 8088
```

---

## 发布到 GitHub Releases（维护者步骤）

仓库：<https://github.com/Q-zhiai/lanqiao-FRP>（`install.sh` 已把 `LANQIAO_DEFAULT_REPO` 指向它）。

1. `bash scripts/build.sh --version vX.Y.Z`（或 Windows `pwsh -File scripts\build.ps1 -Version vX.Y.Z`）。
2. 提交并推送 `main` 分支。
3. 新建 Release（tag 如 `vX.Y.Z`），上传 `dist/lanqiao-linux-amd64.tar.gz`（`scripts/build.*` 同时生成这个稳定文件名）。
4. 用户即可用上面的 `curl … | sudo bash` 一键安装。

## 目录结构

```
lanqiao/
├─ install.sh             一键安装脚本（下载 Release 包 → install.sh → 可选 HTTPS）
├─ backend/               Go 控制面源码（cmd/lanqiao、internal/{api,store,frps,agentcfg,host}）
├─ frontend/              React + TS + Vite 前端源码
├─ deploy/                服务器端部署/回退/升级/卸载、systemd 单元、frps 与 Caddy 模板
├─ scripts/               build.sh / build.ps1（构建发布包）
├─ docs/                  部署、运维、游戏联机指南、架构契约
├─ README.md · LICENSE · CHANGELOG.md
└─ .gitignore
```

数据与配置（安装后）：`/opt/lanqiao`（bin/web/data）、`/etc/lanqiao`（frps.toml、lanqiao.env、secrets.env，0600）。

---

## 常见问题

**面板打不开？** 先看安全组是否放行 8088（或 443）；服务器上 `systemctl status lanqiao caddy`、`ss -lntp | grep -E '8088|443'`。
如果 `curl 127.0.0.1:8088/api/health` 本机通而公网不通 → 是云防火墙/安全组。

**UDP 游戏连不上（Minecraft 基岩版、Palworld…）？** 安全组必须放行 **UDP 20000-29999**；TCP 规则不覆盖 UDP。

**宝塔 / 1Panel 的站点映射成 HTTP 后 404、日志里有 EOF？** 面板开了「面板SSL」时本地端口只认 HTTPS，
而 frp HTTP 映射发给后端的是明文 HTTP。关掉面板 SSL（用其 HTTP 端口），或把映射改成 TCP 类型访问 `https://域名:端口`。

**HTTP 映射的域名 404？** 确认：域名或 `*.根域名` 的 A 记录指向服务器（灰云）、面板里该映射已启用、Caddy 运行中。
Caddy 日志 `journalctl -u caddy -f` 可看到按需签发情况。

**Cloudflare 橙云可以吗？** 不建议（ACME 校验会被 Cloudflare 边缘接管导致失败；需要 DNS-01 插件，本仓库未内置）。

**frpc 改了配置不生效？** 旧版 frpc 或用 `frpc.toml` 手动启动的进程不会自动同步；
用面板「接入命令」安装的 `lanqiao-frpc` 服务每 20 秒自动同步。手工方式需重启 frpc。

**服务器用的是弹性公网 IP（EIP）怎么办？** 不用特殊设置：安装脚本会先从阿里云元数据
（`100.100.100.200/latest/meta-data/eipv4`）读取 EIP，其次用外网回显服务（ipify/ifconfig.me…），
两者都拿不到时才会读网卡地址；如果网卡上只有私网 IP（EIP / NAT 场景），脚本会明确报错或用交互提示让你输入 EIP，
不会把内网地址当成公网地址。也可以随时用 `--public-host <EIP>` 显式指定。

**EIP 换了 / 公网 IP 变了怎么办？** 在面板「设置 → 公网地址」改成新 IP（同时改 `/etc/lanqiao/lanqiao.env` 的
`LQ_PUBLIC_HOST` 并重启 `lanqiao`），各客户端会在下次同步时自动拿到新 `serverAddr` 并重连；有域名的话更新 DNS 即可。

**迁移时客户端要重新配吗？** 不用：接入地址用域名（`frp.example.com`）且 frpc 是自动同步版时，切完 DNS 后 20 秒内自动连上新机。只有仍把旧 IP 写死在自己配置里的旧客户端需要改一次 `serverAddr`。

**支持 ARM / 其他系统吗？** 目前发布包是 linux/amd64、systemd（Ubuntu/Debian）。源码可自行交叉编译。

**资源占用？** 见「架构」；systemd 有限额：控制面 160M、frps 120M。日志在 journald。

---

## 安全建议

- 首次登录后立即修改管理员密码；不要把它与 SSH root 密码设成相同。
- 云安全组尽量把来源限制为自己的 IP；面板走域名 HTTPS 后可关闭 8088 公网访问。
- `/etc/lanqiao` 下 `secrets.env`、`lanqiao.env`、`frps.toml` 是密钥来源，只允许 root 读取；不要提交到仓库。
- 定期备份 `/opt/lanqiao/data/lanqiao.db`（`sqlite3 … ".backup …"`）。
- 升级保持 frps / frpc 版本一致（仓库内 `bin/frps`、`bin/frpc-lanqiao` 均为官方 v0.72.1）。

---

## 贡献与致谢

- 数据面：[fatedier/frp](https://github.com/fatedier/frp) v0.72.1（Apache-2.0）
- TLS：[caddyserver/caddy](https://github.com/caddyserver/caddy) v2（Apache-2.0）
- SQLite 驱动：[modernc.org/sqlite](https://gitlab.com/cznic/sqlite)（BSD-3-Clause）

欢迎 Issue / PR。本项目为个人自用工具，不提供商业支持；请遵守所在地区法律法规，仅用于合法用途。

## 许可证

本项目采用 **[Apache License 2.0](LICENSE)**（附 [NOTICE](NOTICE)）：可以自由使用、修改、分发，**包括商业用途**；需保留版权与许可声明，修改过的文件需注明改动（详见许可证第 4 条）。
