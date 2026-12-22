# 部署指南（DEPLOY）

适用于 Ubuntu 22.04+ / Debian 12+，x86_64，systemd，root 权限。核心组件：

| 组件 | 位置 | 说明 |
| --- | --- | --- |
| `lanqiao.service` | `/opt/lanqiao/bin/lanqiao` | Go 控制面，监听 `0.0.0.0:8088`，托管前端静态文件 |
| `lanqiao-frps.service` | `/opt/lanqiao/bin/frps` | 官方 frps v0.72.1：`7000`（frpc 接入，强制 TLS）、`0.0.0.0:18080`（vhost HTTP，仅 Caddy 反代）、`127.0.0.1:17500`（Admin API） |
| `caddy.service` | `/usr/local/bin/caddy` | 可选（域名 HTTPS 模式）：`443` 统一 on-demand TLS；80 空闲时同时接管 301 跳转 |
| 数据 | `/opt/lanqiao/data/lanqiao.db` | SQLite（WAL），目录 0700，文件 0600，属主 `lanqiao` |
| 配置 | `/etc/lanqiao/` | `frps.toml`（0640 root:lanqiao）、`lanqiao.env`（0600）、`secrets.env`（0600） |

---

## 1. 端口与安全组

云服务器必须在控制台安全组放行入方向（UFW 由 install.sh 在启用时自动放行）：

| 端口 | 协议 | 必需 | 用途 |
| --- | --- | --- | --- |
| 8088 | TCP | IP 模式下必需 | 面板直连；启用 HTTPS 后可关 |
| 7000 | TCP | 是 | frpc 接入（强制 TLS） |
| 20000-29999 | TCP | 是 | TCP 映射 |
| 20000-29999 | UDP | 游戏/UDP 映射需要 | UDP 映射 |
| 80 | TCP | 域名模式建议 | HTTP→HTTPS 跳转（被 nginx 占用时省略） |
| 443 | TCP | 域名模式必需 | Caddy HTTPS 与 ACME（TLS-ALPN-01） |

**不要**对公网放行 `18080`、`17500`（仅本机使用）；`8088` 走 HTTPS 后建议收紧或关闭。

---

## 2. 安装

### 2.1 一键安装（GitHub Release）

仓库已发布：<https://github.com/Q-zhiai/lanqiao-FRP>，`install.sh` 默认从该仓库 Releases 下载 `lanqiao-linux-amd64.tar.gz`（也可用 `--repo` / `--release-url` / `--release-file` 覆盖）。

```bash
# IP 模式
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install.sh | sudo bash

# 域名 + HTTPS 模式（先把域名 A 记录指向服务器）
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install.sh \
  | sudo bash -s -- --domain frp.example.com --email you@example.com
```

`install.sh` 参数：

| 参数 | 说明 |
| --- | --- |
| `--domain <域名>` | 面板域名；给了就自动安装/配置 Caddy HTTPS |
| `--tunnel-domain <域名>` | 平台子域后缀，默认等于 `--domain`；映射子域为 `*.<tunnel-domain>` |
| `--email <邮箱>` | Let's Encrypt 邮箱，默认 `admin@<domain>` |
| `--public-host <IP/主机名>` | 公网地址；默认自动探测：已有配置 → 阿里云元数据 `eipv4`（弹性公网 IP）→ 外网回显 → 网卡地址。只探到私网 IP（EIP/NAT 典型情况）时会提示输入或报错，不会误用内网 IP |
| `--version <vX.Y.Z>` / `--release-url <URL>` / `--release-file <本地包或目录>` | 指定发布包来源 |
| `--no-https` | 强制 IP 模式（不配域名/HTTPS） |
| `--no-ufw` | 不改 UFW |
| `--take-over-7000` | 允许停用并禁用占用 7000 的旧 systemd frps 单元（旧 FRP-Panel 场景） |
| `--dry-run` / `--yes` | 只看计划 / 不交互 |

脚本做的事：下载并解压发布包 → 调 `deploy/install.sh` →（有域名时）调 `deploy/setup-https.sh` → 打印访问地址与下一步。

### 2.2 手动安装（发布包目录）

```bash
tar -xzf lanqiao-linux-amd64.tar.gz
cd lanqiao-<ver>-linux-amd64
sudo bash deploy/install.sh --dir "$PWD" --public-host <公网IP> --yes
# 可选：域名 HTTPS
sudo bash /opt/lanqiao/deploy/setup-https.sh --email you@example.com \
     --panel-domain frp.example.com --tunnel-domain example.com --force
```

`deploy/install.sh` 流程：preflight（系统/端口/旧 frp 快照）→ 备份已有 `/opt/lanqiao`、`/etc/lanqiao` 到
`/opt/lanqiao-backups/<ts>/`（含 `rollback.env`）→ 创建 `lanqiao` 系统用户 → 安装二进制/前端/部署脚本 →
生成密钥（`secrets.env`，已存在则保留）→ 渲染 `frps.toml` + `lanqiao.env` → 安装 systemd 单元并启动 →
健康检查。可重复执行（幂等，不重置密码与密钥）。

### 2.3 域名与自动 HTTPS 的前置

1. DNS（Cloudflare 请用「灰云 / 仅 DNS」）：

   | 记录 | 类型 | 值 |
   | --- | --- | --- |
   | `frp.example.com` | A | 服务器公网 IP |
   | `*.frp.example.com` | A | 服务器公网 IP |
   | 其它自定义根域名 `*.example.org` | A | 服务器公网 IP（如需该根域名下映射） |

2. 安全组/防火墙放行 443（及 80）。
3. 执行 `setup-https.sh`（或一键安装带 `--domain`）。

`setup-https.sh` 会：检查 DNS/80/443 → 安装 Caddy（apt 官方源 → 发行版源 → GitHub 二进制兜底）→ 渲染
`/etc/caddy/Caddyfile`（单一 `:443` 站点 + on-demand TLS + `/api/tls/ask` 白名单；80 空闲时追加 `:80` 301）→
写回 `LQ_PANEL_URL` / `LQ_DOMAIN` / `LQ_DOMAIN_READY` 到 env 与 SQLite settings → 更新 frps 的 `subDomainHost` →
重启控制面 → 自检 `https://<面板域名>/api/health`。

> 证书为按需签发（TLS-ALPN-01）：面板域名和已启用的 HTTP 映射域名首次访问时由 Caddy 申请 Let's Encrypt 证书，
> 其它域名被 `/api/tls/ask` 拒绝。续期由 Caddy 自动完成。

---

## 3. 安装后的目录与文件

```
/opt/lanqiao/
├─ bin/        lanqiao, frps, frpc-lanqiao
├─ web/        前端构建产物
├─ deploy/     部署/回退/升级脚本与模板（install/rollback/upgrade/uninstall/setup-https…）
└─ data/       lanqiao.db（0700，属主 lanqiao）
/etc/lanqiao/
├─ lanqiao.env    控制面环境变量（0600 root）
├─ secrets.env    FRPS_TOKEN / FRPS_ADMIN_USER / FRPS_ADMIN_PASSWORD（0600）
└─ frps.toml      frps 配置（0640 root:lanqiao）
/opt/lanqiao-backups/<ts>/   每次安装/升级前的备份与 rollback.env
```

常用环境变量（见 `backend/README.md` 完整表）：`LQ_ADDR`、`LQ_DATA_DIR`、`LQ_WEB_DIR`、`LQ_PUBLIC_HOST`、
`LQ_PANEL_URL`、`LQ_DOMAIN`、`LQ_DOMAIN_READY`、`LQ_FRPS_API_URL/USER/PASSWORD`、`LQ_FRPS_TOKEN`、`LQ_ADMIN_PASSWORD`（仅首次建库生效）。

---

## 4. 接入客户端（frpc）

面板 → 隧道 → 选主隧道 → **接入命令**：

```bash
curl -fsSL "https://frp.example.com/api/agent/install.sh?id=<tunnelID>&key=<agent_key>" | sudo bash -s --
```

客户端脚本：检测 root/curl/tar/systemd → 下载官方 frpc（默认从 GitHub；可用 `--frpc-url` 指定镜像）→ 安装到
`/usr/local/bin/frpc-lanqiao` → 写 `/etc/lanqiao-client/frpc.toml` → 注册 `lanqiao-frpc.service` → 另装同步脚本/timer，
每 20 秒拉 `/api/agent/config`，哈希变化则原子替换配置并 `systemctl restart lanqiao-frpc`。

- 旧版 frpc 或手动 `frpc -c` 启动的进程不会自动同步，需要重启或重新用接入命令安装。
- 接入 key 可随时在面板轮换（旧 key 立即失效）。
- 客户端必须使用与 frps 兼容的 frp 版本（仓库打包 v0.72.1），并且传输层 TLS 已强制开启。

---

## 5. 升级 / 回退 / 卸载

```bash
# 升级（安装新发布包；保留配置与数据；失败可回滚）
sudo bash deploy/upgrade.sh --dir <新版本发布目录>       # 或重新执行 install.sh

# 回退：停用岚桥并恢复被接管的旧 frp 服务（数据保留）
sudo bash /opt/lanqiao/deploy/rollback.sh --dry-run
sudo bash /opt/lanqiao/deploy/rollback.sh
# 回到上一次安装前的岚桥版本
sudo bash /opt/lanqiao/deploy/rollback.sh --backup /opt/lanqiao-backups/<ts> --restore-previous

# 卸载（默认 dry-run；--purge 才删除，先确认）
sudo bash /opt/lanqiao/deploy/uninstall.sh
sudo bash /opt/lanqiao/deploy/uninstall.sh --purge
```

> `install.sh` 在接管 7000 时会把被停止的旧 systemd 单元记入 `rollback.env`；非 systemd 进程不会自动处理。

---

## 6. 故障排查

| 现象 | 排查 |
| --- | --- |
| 8088/443 公网不通、本机 `curl 127.0.0.1:8088/api/health` 正常 | 云安全组 / 云防火墙未放行；`ss -lntp` 确认监听地址 |
| 面板启动失败 | `journalctl -u lanqiao -n 80 --no-pager`；`/opt/lanqiao/data` 权限（属主 `lanqiao`）；`.env` 写法 |
| frps 起不来 | `journalctl -u lanqiao-frps -n 80`；`/opt/lanqiao/bin/frps verify -c /etc/lanqiao/frps.toml`；7000/17500/18080 是否被占 |
| frpc 连不上 7000 | 安全组放行 TCP 7000；frps 运行中；frpc 与 frps 版本兼容；必须启用 TLS（`transport.tls.enable = true`，frps `transport.tls.force = true`） |
| 在线但没有流量/连不通 | 检查映射本地 IP:端口、目标机防火墙、`remotePort` 是否在 20000-29999、安全组是否放行对应协议 |
| UDP 映射不通 | 安全组需单独放行 UDP 20000-29999（TCP 规则不覆盖 UDP） |
| HTTP 域名 404 / Caddy 日志 EOF | 目标后端是 HTTPS-only（如宝塔「面板SSL」）→ 关掉 SSL 用 HTTP 端口，或改为 TCP 映射 |
| HTTPS 证书签不出 | 域名解析是否为本机（灰云）；80/443 是否放行；`journalctl -u caddy -f`；面板域名是否被白名单放行 |
| 改完映射没生效 | 客户端是否为 `lanqiao-frpc` 自动同步服务；手工 frpc 需重启；面板看「配置哈希 / 是否同步」 |
| 更新后页面还是旧的 | 浏览器硬刷新（Ctrl+F5）；服务器返回 `index.html` 带 `no-cache`、assets 带哈希长缓存 |

没有 bash 环境检查脚本语法时可在服务器上：`bash -n /opt/lanqiao/deploy/*.sh`。

---

## 7. 安全基线

- 修改初始管理员密码；不要复用 SSH root 密码。
- 安全组对 8088/443 限制来源；启用 HTTPS 后可关闭 8088 公网访问。
- `/etc/lanqiao`、`/opt/lanqiao/data` 权限不要放宽；不要把密钥/数据库提交进 Git。
- 保持 frps / frpc 版本一致并关注官方安全公告。
- 定期备份 SQLite：`sqlite3 /opt/lanqiao/data/lanqiao.db ".backup '/root/backup-$(date +%F).db'"`。

---

## 8. 迁移到新服务器（一键迁移）

适用：旧服务器到期 / 换机。要求新机同为 Ubuntu 22.04+ / Debian 12、amd64，且 DNS 域名（`example.com`）托管在 Cloudflare（自动切 DNS 需要 API Token）。

### 旧机导出
面板 → **设置 → 迁移与备份 → 下载迁移包**（`GET /api/migration/export`，需登录；`manifest.json` + `lanqiao.db` 一致性快照 + `secrets.env` + 域名入口信息）。低峰导出；导出之后的写入不会进包。

### 新机导入
```bash
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install.sh -o install.sh
sudo bash install.sh --bundle ./lanqiao-migrate-YYYYMMDD-HHMMSS.tar.gz --cf-token <Cloudflare API Token>
```
等价手动：先 `bash install.sh` 装同版本 → `sudo bash /opt/lanqiao/deploy/migrate-import.sh --bundle <包> --cf-token <token>`。

`migrate-import.sh` 做的事：备份新机 → 恢复 DB + `secrets.env` → 改 `lanqiao.env` 的 `LQ_PUBLIC_HOST / LQ_PANEL_URL / LQ_DOMAIN / LQ_DOMAIN_READY` 与 DB 的 `public_host` → 重跑 `deploy/install.sh` 重新渲染 `frps.toml` → `setup-https.sh` 按旧域名签证书 →（有 token 时）`migrate-dns.sh` 把旧 IP 的 A 记录全量改到新 IP → 验证 HTTPS。证书在新机按需重新签发，不需要搬 Caddy 数据。

`--cf-token` 对应 Cloudflare API Token 权限：`Zone:Read` + `DNS:Edit`（范围限 `example.com`）。旧 IP 取自切换前 `getent ahostsv4 <面板域名>`；新 IP 自动探测（阿里云元数据 eipv4 → 外网回显），也可 `--new-ip`。可先只跑：
```bash
sudo bash /opt/lanqiao/deploy/migrate-dns.sh --token <T> --zone example.com --old-ip <旧IP> --dry-run
```

### 客户端
接入地址为域名（`public_host=frp.example.com`）且 frpc 为自动同步版（`lanqiao-frpc.service` + `lanqiao-frpc-sync.timer`，20s）时：DNS 生效后自动拉取新配置并连上新机，不用动任何客户端。写死 IP 的旧客户端需改 `serverAddr`。

### 验证与回退
- 新机：`https://frp.example.com` 登录 → 隧道 / 映射 / 流量 / 审计记录都在；`systemctl status lanqiao lanqiao-frps caddy`。
- 旧机保持不动，确认新机正常后再释放。
- 新机迁移前数据在 `/opt/lanqiao-backups/pre-migrate-<时间>/`。
