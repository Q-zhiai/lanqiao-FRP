# 部署指南（DEPLOY）

> 所有示例域名用 `example.com`：`panel.example.com` = 后台管理端，`play.example.com` = 用户端网页 / 联机服务端。
> 把它们换成你的真实域名，并在 DNS 把 A 记录指向服务器公网 IP（HTTPS 走 TLS-ALPN-01，不依赖 80 端口）。

先选拓扑：

| 拓扑 | 适用 | 谁来装 |
|---|---|---|
| **A 单机全装** | 一台有公网 IP 的 Ubuntu：管理端 + 主 FRP 节点 + 联机服务端 | `install.sh` → `install-play.sh` |
| **B 拆分** | 云服务器只做入口（管理端 + frps + Caddy）；`playd` 放在家里/内网服务器（无公网 IP） | `install.sh` → `deploy/play/install-play-behind-frp.sh` + 云上 2 步 |
| **C 加节点** | 再买一台 1c1g / 2c2g 云服务器当 FRP 节点 | 后台「节点管理」生成命令，新机执行 |

---

## 0. 服务器与端口

| 角色 | 系统 | 最低 | 说明 |
|---|---|---|---|
| 云服务器（管理端） | Ubuntu 22.04+ / Debian 12+ amd64 | 1C1G 起 | 需 root；域名 A 记录指向它 |
| 家里 Ubuntu（playd，可选） | 同上 | 2C4G 更稳 | **不需要公网 IP**，能出网连到 frps 7000 即可 |
| 节点（可选） | 同上 | 1C1G | 只需公网 IP |

**云服务器安全组 / 防火墙需放行：**

| 端口 | 协议 | 用途 |
|---|---|---|
| 22（或你的 SSH 端口） | TCP | 管理 |
| 80、443 | TCP | Caddy HTTPS（80 仅证书/跳转，国内未备案可只放 443） |
| 7000 | TCP | frps 控制端口（frpc 连它） |
| 18080 | TCP | frps HTTP 隧道 vhost 端口（由 Caddy 在本机反代，**不需要对外放行**） |
| 17500 | TCP | frps 管理 API（**只监听 127.0.0.1**，不对外） |
| 20000–29999 | TCP + UDP | 用户 TCP/UDP 隧道远程端口 |
| 8088 | TCP | lanqiao 控制面（**只监听 127.0.0.1**，由 Caddy 反代） |

> 安全组只放行上表「需对外」的：22、443（+80）、7000、20000–29999（TCP+UDP）。18080/17500/8088 不要对公网开。

---

## 1. 后台管理端（云服务器）

```bash
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install.sh | sudo bash -s -- \
  --domain panel.example.com --tunnel-domain example.com --email you@example.com --yes
```

- 安装内容：`/opt/lanqiao/bin/lanqiao`（控制面）+ `/opt/lanqiao/bin/frps` + Caddy + systemd `lanqiao` / `lanqiao-frps`；`/opt/lanqiao/web`（后台前端）
- 配置：`/etc/lanqiao/lanqiao.env`（600）、`/etc/lanqiao/frps.toml`、`/etc/caddy/Caddyfile`
- 初始管理员账号 `admin`，密码在安装输出里（`/etc/lanqiao/` 下也有记录）；**登录后立刻改密码**
- 验证：`curl -sS https://panel.example.com/api/health` 返回 `{"ok":true}`

常用参数（完整见 `install.sh --help`）：`--domain` 面板域名、`--tunnel-domain` 隧道根域名（**默认等于 `--domain`，务必显式传根域 `example.com`**；否则映射会变成 `xxx.panel.example.com`、play 子域对不上）、`--email` ACME 邮箱、`--public-host` 公网 IP、`--release-file` 离线发布包、`--no-https` 纯 IP 模式、`--dry-run`。

### 不想一键？本地发布包 / 手动

```bash
# 先在开发机：bash scripts/build.sh --version vX.Y.Z  → dist/lanqiao-linux-amd64.tar.gz
sudo bash install.sh --domain panel.example.com --email you@example.com --release-file /path/lanqiao-linux-amd64.tar.gz
```
底层：解包 → `deploy/install.sh`（写配置、systemd、ufw、健康检查）；升级 `deploy/upgrade.sh`、回退 `deploy/rollback.sh`、卸载 `deploy/uninstall.sh`。

---

## 2. 联机服务端 playd —— 方式 A：同机或有公网 IP 的独立服务器

```bash
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install-play.sh | sudo bash -s -- \
  --domain play.example.com --email you@example.com --yes
```

- 装 `playd` 到 `/opt/lanqiao-play/`（数据 `/opt/lanqiao-play/data/play.db` + `updates/`），systemd `lanqiao-play`
- Caddy 增加 `play.example.com → 127.0.0.1:18090` 站点并自动签证书
- 与面板同机时自动把 `LQ_PLAY_ADMIN_URL` 指到本机 18090（面板「联机管理」可用）
- 初始联机管理密码在安装输出 / `/etc/lanqiao-play/play.env` 的 `PLAY_ADMIN_PASSWORD`
- **独立机器（有公网 IP，但不与面板同机）**：在那台机器上跑 `install-play.sh` 后，到面板服务器改两处并重启：`/etc/lanqiao/lanqiao.env` 里 `LQ_PLAY_ADMIN_URL=https://play.example.com`、`LQ_PLAY_ADMIN_PASSWORD` 与 `play.env` 的 `PLAY_ADMIN_PASSWORD` 保持一致 → `systemctl restart lanqiao`

---

## 3. 联机服务端 playd —— 方式 B：家里服务器（无公网 IP）反穿

思路：家里 `playd` 只监听 `127.0.0.1:18090`；家里 `frpc` 主动连云上的 frps（7000），把 `play.example.com` 收到 18080 的请求转给家里 18090；云上 Caddy 把 `play.example.com` 反代到 `127.0.0.1:18080`。

### ① 家里 Ubuntu 上运行

```bash
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/deploy/play/install-play-behind-frp.sh | sudo bash -s -- \
  --domain play.example.com \
  --panel https://panel.example.com \
  --token '<云上 /etc/lanqiao/lanqiao.env 里的 LQ_FRPS_TOKEN>' \
  --admin-password '<联机管理密码>'
```

脚本会：下载并安装 `playd` → 写 `/etc/lanqiao-play/play.env` → 起 `lanqiao-play` → 下载 `frpc` → 写 `/etc/lanqiao-client/frpc-play.toml`（subdomain=play）→ 起 `lanqiao-frpc-play` → 健康检查。可选参数：`--frps-host`（默认取 `--panel` 的主机名）、`--frps-port 7000`、`--playd-file`（离线二进制）、`--release-url`（自定义发布包地址）。

### ② 云服务器上做 2 步

编辑 `/etc/caddy/Caddyfile`，把 `play.example.com` 的站点块改成指向 frps vhost：

```caddyfile
play.example.com {
	encode zstd gzip
	reverse_proxy 127.0.0.1:18080 {
		flush_interval -1
		transport http {
			read_timeout 0
			write_timeout 0
			dial_timeout 5s
		}
	}
}
```

```bash
caddy validate --config /etc/caddy/Caddyfile && systemctl reload caddy
# 让后台「联机管理」经公网地址调到家里的 playd
sed -i 's|^LQ_PLAY_ADMIN_URL=.*|LQ_PLAY_ADMIN_URL=https://play.example.com|' /etc/lanqiao/lanqiao.env
systemctl restart lanqiao
```

> 若面板装的时候用的是 `install.sh` 模板，`play.example.com` 块原本是 `reverse_proxy 127.0.0.1:18090`，把这一行替换为上面 9 行即可。
> 用户「流量检测」要用 frps 管理 API：可在家里 `play.env` 把 `PLAY_FRP_ADMIN_URL` 指向云上可达的地址（如经 Caddy 暴露的受限路径），否则用户端显示「流量检测暂未接入」，不影响其他功能。

### ③ 验证

```bash
curl -sS https://play.example.com/api/health      # {"ok":true,"service":"lanqiao-play",...}
curl -sSC https://play.example.com/api/health | head -c 100
```
家里：`systemctl is-active lanqiao-play lanqiao-frpc-play`、`ss -ltnp | grep 18090`（应是 127.0.0.1）。

---

## 4. FRP 节点（可选，横向扩展）

1. 后台 → 节点管理 → 添加节点：填公网 IP（节点域名选填）、端口默认 7000 / 18080 / 17500 / 18091 / 20000–29999
2. 复制生成的 `curl -fsSL 'https://panel.example.com/api/node/install.sh?token=…' | sudo bash`，SSH 到新机 root 执行
3. 脚本自动：装 frps 0.72.1 → 写 `/etc/lanqiao-node/frps.toml` → systemd `lanqiao-frps-node` → ufw 放行 → 回调面板登记
4. 去云厂商控制台给新机安全组放行：`TCP 7000 / 18080 / 20000-29999`、`UDP 20000-29999`
5. 后台每 4 秒自动探测，通了自动「在线」；节点列表会显示最后探测时间

> 节点接入脚本模板在 `backend/internal/api/node_install.sh.tmpl`（后台渲染后下发）。
> ⚠ 当前边界：用户隧道仍固定走主节点，多节点自动分配 / 故障切换尚未接入。详见 [MANUAL-NODE.md](MANUAL-NODE.md)。

---

## 5. 环境变量速查（写在各 `.env`，权限 600）

**`/etc/lanqiao/lanqiao.env`（后台管理端）**

| 变量 | 说明 |
|---|---|
| `LQ_ADDR` | 监听地址，默认 `127.0.0.1:8088` |
| `LQ_DATA_DIR` | 数据目录（`lanqiao.db`） |
| `LQ_FRPS_API_URL` / `LQ_FRPS_API_USER` / `LQ_FRPS_API_PASSWORD` | 本机 frps 管理 API |
| `LQ_FRPS_TOKEN` | frps 认证 token（下发 frpc 配置、节点脚本里用） |
| `LQ_FRPS_SERVER_PORT` | 默认 7000 |
| `LQ_DOMAIN` / `LQ_PUBLIC_HOST` / `LQ_PANEL_URL` | 根域 / 公网 IP / 面板 URL |
| `LQ_PLAY_ADMIN_URL` | 联机管理代理到的 playd 地址（同机 `http://127.0.0.1:18090`；拆分时为 `https://play.example.com`） |
| `LQ_PLAY_ADMIN_PASSWORD` | 联机管理密码（与 playd 的 `PLAY_ADMIN_PASSWORD` 一致） |

**`/etc/lanqiao-play/play.env`（playd）**

| 变量 | 说明 |
|---|---|
| `PLAY_ADDR` | 默认 `127.0.0.1:18090` |
| `PLAY_DATA_DIR` | 默认 `/opt/lanqiao-play/data` |
| `PLAY_PUBLIC_URL` | 用户端对外地址，如 `https://play.example.com` |
| `PLAY_ADMIN_PASSWORD` / `PLAY_ADMIN_PATH` | 联机管理密码 / 独立管理页隐藏路径（可空） |
| `PLAY_PANEL_URL` | 后台面板地址 |
| `PLAY_INVITE_CODE` | 非空则注册需邀请码 |
| `PLAY_FRP_TOKEN` / `PLAY_FRP_SERVER_ADDR` / `PLAY_FRP_SERVER_PORT` / `PLAY_FRP_ROOT_DOMAIN` / `PLAY_FRP_NODE_NAME` | 生成用户 frpc 配置用 |
| `PLAY_FRP_ADMIN_URL` / `PLAY_FRP_ADMIN_USER` / `PLAY_FRP_ADMIN_PASS` | 流量检测（frps 管理 API） |
| `PLAY_PANEL_INTERNAL_URL` | 面板内网/公网地址（校验域名占用） |
| `PLAY_SMTP_HOST/PORT/USER/PASS/FROM/MODE` | 邮件验证码（QQ 邮箱示例：`smtp.qq.com:465`、`MODE=ssl`，`PASS` 为授权码） |
| `PLAY_QQ_COOKIE` | 可选：QQ 音乐登录 Cookie（浏览器登录 y.qq.com 后复制；配了就能搜/放 QQ 音乐歌曲，VIP 歌也靠它）。**敏感凭据只放本机 env，不入库** |

---

## 6. 升级 / 回退 / 卸载

- **后台管理端**：重新执行 `install.sh`（或 `deploy/upgrade.sh --release <tar.gz>`）→ 保留 `/etc/lanqiao` 与数据；回退 `deploy/rollback.sh`；卸载 `deploy/uninstall.sh`（默认 dry-run，`--purge` 才删数据）
- **playd**：`deploy/play/` 或手动替换 `/opt/lanqiao-play/bin/playd` 后 `systemctl restart lanqiao-play`；升级前备份 `/opt/lanqiao-play/data/play.db`
- **节点**：删掉节点记录即可（或新机重跑命令）；卸载节点机 `systemctl disable --now lanqiao-frps-node && rm -rf /etc/lanqiao-node /usr/local/bin/frps`

---

## 7. 常见问题（速查）

| 现象 | 排查 |
|---|---|
| 面板打不开 / 502 | `systemctl status lanqiao caddy`；`journalctl -u lanqiao -n 30`；`caddy validate --config /etc/caddy/Caddyfile` |
| HTTPS 证书签不出 | 域名 A 记录未指向服务器；443 被占或未放行；Cloudflare 开了代理（需 DNS only / 灰云） |
| `playd` 健康检查 200 但外网打不开 | 云上 Caddy 的 play 区块 upstream 是 `127.0.0.1:18080` 还是 18090？家里 `lanqiao-frpc-play` 是否 active？frpc 日志 `start proxy success`？ |
| frpc 报 `custom domain ... should not belong to subdomain host` | frps 配了 `subDomainHost`：frpc 要用 `subdomain = "<前缀>"` 而不是 `customDomains` |
| 节点一直「待放行」 | 云厂商安全组没放行 7000/18080/端口段；看节点卡片里「探测：…」的报错（connection refused=系统防火墙/服务没起，timeout=安全组） |
| 验证码邮件收不到 | `/etc/lanqiao-play/play.env` 的 SMTP 是否填对（QQ 邮箱要用授权码不是登录密码）；`journalctl -u lanqiao-play -n 20` 看 `send ... err` |
| 静态资源 / 字体加载很慢 | 反穿模式下所有资源都走家里上行带宽；可把大资源（字体等）放云上 Caddy 直出或压缩字体 |

---

## 8. 卸载

```bash
# 后台管理端（保留数据）：sudo bash /opt/lanqiao/deploy/uninstall.sh
# 彻底删除（含 /opt/lanqiao/data、/etc/lanqiao）：sudo bash /opt/lanqiao/deploy/uninstall.sh --purge
# 联机服务端：systemctl disable --now lanqiao-play && rm -rf /opt/lanqiao-play /etc/lanqiao-play /etc/systemd/system/lanqiao-play.service
```
