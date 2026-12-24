# 岚桥 LANQIAO · FRP 内网穿透 × Minecraft 好友联机

一个仓库 = 三端 + 一类节点，全部 Go / React / C# 原生实现：

| 角色 | 是什么 | 谁在用 |
|---|---|---|
| **后台管理端** `lanqiao` | 管理员控制台 + FRP 控制面（隧道 / 端口映射 / 域名 HTTPS / 节点管理 / 联机管理） | 站长（你） |
| **用户端网页**（内嵌在 `playd` 里） | 注册登录、自建 FRP 隧道、游戏房间、摸鱼电台、刷 B 站、个人资料 —— 手账贴纸风界面 | 普通用户（浏览器打开） |
| **Windows 客户端** `LanqiaoPlay.exe` | 登录 / 切换服务器 / 建房加入 / 中继联机 / 自动更新 | 联机玩家 |
| **FRP 节点** `frps` | 云服务器只跑 frps：在后台「节点管理」一键生成安装命令即可接入 | 站长（可多台） |

> 所有域名、IP、密码、Token 在仓库里都是**占位示例**（`example.com` 等），真实值写在你服务器上的配置文件 / 环境变量里，不入库。

---

## 一、仓库目录（别混淆）

```
lanqiao/
├── apps/play-client/            ← ① Windows 客户端源码（C# WinForms, .NET Framework 4.8）
├── frontend/                    ← ② 后台管理端前端源码（React + Vite）
├── backend/                     ← ③ Go 后端（两个可执行文件）
│   ├── cmd/lanqiao/             │   后台管理端服务（控制面，默认 :8088）
│   ├── cmd/playd/               │   联机服务端（用户端 API + 网页 + 中继 + 下载，默认 127.0.0.1:18090）
│   └── internal/play/userweb/   │   ★ 用户端网页（handbook 手账风，go:embed 进 playd，不是独立站点）
├── deploy/                      ← ④ 部署脚本（按角色分目录，见下）
│   ├── install.sh …             │   后台管理端一键安装（lanqiao + frps + Caddy）
│   ├── node/                    │   节点接入说明（脚本模板在 backend/internal/api/node_install.sh.tmpl）
│   └── play/                    │   联机服务端「家里反穿」一键脚本 + 说明
├── install.sh                   ← 后台管理端一键安装入口（VPS / 有公网 IP 的服务器）
├── install-play.sh              ← 联机服务端一键安装（有公网 IP 的同一台或独立服务器）
├── scripts/                     ← 构建脚本（build.sh / build.ps1 / build-client.ps1 / play-stats.sh）
├── docs/                        ← 全部中文手册（见下方索引）
└── CHANGELOG.md                 ← 历史更新日志
```

**容易混的三件事，先分清：**

| 你想部署的东西 | 用哪个 | 跑在哪 |
|---|---|---|
| 后台管理端（面板） | `install.sh` | 有公网 IP 的云服务器（VPS） |
| 用户端网页 + 游戏联机服务 | `install-play.sh`（公网机）或 `deploy/play/install-play-behind-frp.sh`（家里无公网 IP，反穿到面板的 frps） | `playd` 进程里 |
| 新的 FRP 节点 | 后台 → 节点管理 → 添加节点 → 复制生成的命令 | 新买的 1c1g / 2c2g 云服务器 |

---

## 二、三种部署方式（都有一键命令）

> 下面 `panel.example.com` = 后台面板域名，`play.example.com` = 用户端域名，`example.com` = 你的根域名，全部换成你自己的。域名 A 记录都先解析到服务器公网 IP。

### 方式 A · 单机全装（一台有公网 IP 的 Ubuntu，最省事）

```bash
# 1. 后台管理端 + 主 FRP 节点 + Caddy HTTPS
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install.sh | sudo bash -s -- --domain panel.example.com --tunnel-domain example.com --email you@example.com

# 2. 同一台再装联机服务端（用户端网页 + 游戏联机 + 联动面板的「联机管理」）
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install-play.sh | sudo bash -s -- --domain play.example.com --email you@example.com --yes
```

> `--tunnel-domain example.com` 是**隧道根域**（用户 HTTP 映射变成 `xxx.example.com`，playd 子域是 `play.example.com`）。不传时默认 = `--domain`（会变成 `xxx.panel.example.com`），所以**示例统一显式传根域**。
> 一键脚本从 GitHub Releases 最新版下载二进制：`lanqiao-linux-amd64.tar.gz`（管理端发布包）、`playd-linux-amd64`（playd）。

装完：后台 `https://panel.example.com`（admin / 初始密码在 `/etc/lanqiao/*` 或安装结尾输出）；用户端 `https://play.example.com`。

### 方式 B · 拆分：面板在云上，用户端 `playd` 在家里（无公网 IP，frpc 反穿）

```bash
# ① 云服务器：只装后台管理端（自带 frps + Caddy）
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install.sh | sudo bash -s -- --domain panel.example.com --tunnel-domain example.com --email you@example.com

# ② 家里 Ubuntu：装 playd + frpc 反穿（脚本会打印云上要做的 2 步）
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/deploy/play/install-play-behind-frp.sh | sudo bash -s -- \
  --domain play.example.com --panel https://panel.example.com \
  --token '<FRPS_TOKEN>' --admin-password '<联机管理密码>'
```

原理：`玩家 → 云 Caddy(443) → frps vhost 18080 → 家里 frpc → playd:18090`。家里的网页 / 联机数据全部只存在家里，云上只有入口。
详细步骤、云上 Caddy 的替换片段、升级方式见 [docs/DEPLOY.md](docs/DEPLOY.md)。

### 方式 C · 给新云服务器加一个 FRP 节点（可选，横向扩展）

1. 后台 → **节点管理** → 添加节点 → 填公网 IP / 端口（默认即可）→ 生成安装命令
2. 新服务器 root 运行这条 `curl … | sudo bash`
3. 按页面提醒，去云厂商控制台给安全组放行 `TCP 7000 / 18080 / 20000-29999`、`UDP 20000-29999`
4. 放行后后台每 4 秒自动探测，通了自动「在线」

当前节点管理为「阶段 A」：接入 / 在线探测已可用；用户隧道仍固定走主节点，多节点自动分配与故障切换见 [docs/MANUAL-NODE.md](docs/MANUAL-NODE.md)。

---

## 三、文档索引（中文）

| 文档 | 内容 |
|---|---|
| [docs/DEPLOY.md](docs/DEPLOY.md) | **部署指南**：三种拓扑、端口表、一键命令、环境变量、升级/卸载、常见问题 |
| [docs/MANUAL-ADMIN.md](docs/MANUAL-ADMIN.md) | **后台管理端使用说明**：登录、总览、主隧道、端口映射、域名 HTTPS、联机管理、节点管理、设置、动态 |
| [docs/MANUAL-WEB.md](docs/MANUAL-WEB.md) | **用户端网页使用说明**：注册 / 三种登录 / 忘记密码 / 概览 / 我的 FRP 隧道 / 游戏房间 / 摸鱼电台 / 追番 B 站 / 个人资料 / 换背景换模板 |
| [docs/MANUAL-CLIENT.md](docs/MANUAL-CLIENT.md) | **Windows 客户端使用与构建**：登录、切服务器、联机、自动更新、源码打包 |
| [docs/MANUAL-NODE.md](docs/MANUAL-NODE.md) | **节点接入说明**：添加 / 安装 / 放行 / 上线 / 当前边界 |
| [docs/OPERATIONS.md](docs/OPERATIONS.md) | **运维手册**：服务与端口、密钥、备份恢复、升级回退、日志 |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | **架构简述**：三个进程、数据在哪、请求怎么走 |
| [docs/GAME-SERVERS.md](docs/GAME-SERVERS.md) | Minecraft 联机怎么填（Java / 基岩版 / 常见问题） |
| [CHANGELOG.md](CHANGELOG.md) | 全部版本更新记录 |

---

## 四、从源码构建

```bash
# 后端（Linux amd64 交叉编译）
cd backend
GOOS=linux GOARCH=amd64 CGO_ENABLED=0 go build -trimpath -ldflags '-s -w' -o ../dist/lanqiao ./cmd/lanqiao   # 后台管理端
GOOS=linux GOARCH=amd64 CGO_ENABLED=0 go build -trimpath -ldflags '-s -w' -o ../dist/playd   ./cmd/playd     # 联机服务端

# 后台管理端前端
cd frontend && npm ci && npm run build        # 产物 frontend/dist → 作为 lanqiao 的 web 目录

# 发布包（管理端 tar.gz，含前端 + frps/frpc + deploy）
bash scripts/build.sh --version vX.Y.Z        # Linux/macOS
pwsh -File scripts/build.ps1 -Version vX.Y.Z  # Windows

# Windows 客户端
pwsh -File scripts/build-client.ps1           # 产物 apps/play-client/bin/.../LanqiaoPlay.exe
```

依赖：Go ≥ 1.24、Node.js ≥ 20（npm）、构建 Windows 客户端需要 .NET Framework 4.8 + `dotnet`（或 MSBuild）；`frps/frpc` 用官方 frp v0.72.1。
运行要求：Ubuntu 22.04+ / Debian 12+（amd64），root 安装；Caddy 走 443，证书自动签发。

---

## 五、安全与合规提醒

- 仓库内**没有任何真实域名、IP、邮箱、密码、Token**；生产值在 `/etc/lanqiao/*.env`、`/etc/lanqiao-play/play.env`、`/etc/lanqiao-client/*.toml`（权限 600，不入库）。
- 安装后请立刻在后台「设置」里修改管理员密码，并按需修改联机管理密码。
- 邮件验证码需要你在 `play.env` 里填自己的 SMTP（默认走 SSL 465）；不配置则只能用密码登录/注册。
- 请遵守当地法律法规与云厂商 ToS；未备案域名在中国大陆服务器上可能无法 80/443。

许可证：Apache-2.0（见 [LICENSE](LICENSE)）。第三方组件声明见 [NOTICE](NOTICE)。
