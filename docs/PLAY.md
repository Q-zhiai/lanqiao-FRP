# 岚桥联机（LANQIAO PLAY）

给朋友之间用的《我的世界》联机工具：**Windows 客户端 + 联机服务端 + Web 管理端**，与主面板（岚桥 FRP 控制台）在同一个仓库。

- 客户端：邮箱注册/登录、好友、6 位房间码建房/进房、**服务器中转**（两端都无需公网 IP）、Minecraft Java 版「直接连接」
- 服务端（`cmd/playd`）：账号 / 好友 / 房间 / WebSocket 信令 / 房间流量中转 / 客户端更新分发与推送 / 内嵌 Web 管理端
- 管理端：统一在岚桥主面板 `https://frp.<域名>` → 左侧「联机管理」（用户/用量/房间/封禁/客户端版本上传与推送）；服务端主页 `https://play.<域名>/` 是给玩家的导航门户（下载客户端 + 三步教程）

当前线上：`https://play.fmjj.top`（服务端），Windows 客户端 `0.1.6`（单文件 `LanqiaoPlay.exe`，约 175 KB；登录页可「切换服务器」并自动检测）。

## 它是怎么让 Minecraft 联机的

1. **房主** 在游戏里「对局域网开放」→ 聊天栏显示本地端口（如 `51234`）；或直接开一个专用服（默认 `25565`）。
2. 房主在客户端「联机房间」创建房间（拿到 6 位房间码）→ 填这个 Minecraft 端口 → **开启中转**。
   客户端（原生 WinForms，`RelayBridge.cs`）用 WebSocket 连到 `wss://play.<域名>/relay?role=host`，作为房间的房主端。
3. **好友** 输入房间码加入房间 → 点「连接房间」→ 客户端在本机监听 `127.0.0.1:<端口>`，并连 `wss://.../relay?role=member`。
4. 好友在 Minecraft「多人游戏 → 直接连接」粘贴 `127.0.0.1:<端口>` → 流量经 服务端 ↔ 房主端 ↔ 房主本机 Minecraft 端口，完成双向转发。

协议（WebSocket 二进制帧，多路复用）：

- 文本控制帧（JSON）：成员发送 `{"t":"open","sid":<本地流id>}` / `{"t":"close","sid":..}`；服务端给房主 `{"t":"open","gid":<全局流id>}` / `{"t":"close","gid":..}`、`{"t":"openfail","gid":..}`；房主给成员闭流：`{"t":"close","gid":..}`（服务端转成成员的 `{"t":"close","sid":..}`）。
- 二进制数据帧：`[4 字节大端流 id][负载]`。成员的流 id 由服务端重映射到全局 gid，房主流回来的帧按 gid 找到对应成员。
- 房间生命周期：房主离开/关房 → 房间关闭并断开所有人；成员离开/被踢 → 清理其流并通知；房主中继掉线 → 成员收到 `host_gone`。

## 目录

```
backend/cmd/playd/            联机服务端入口（单二进制）
backend/internal/play/        store.go server.go relay.go admin.go admin_page.go portal.go portal_download.go usage.go
apps/play-client/             Windows 客户端（C# WinForms，.NET Framework 4.8，无 WebView2）
  Program.cs                  入口 + ServerConfig（服务端地址：server.txt / --server / LQ_PLAY_SERVER / 默认）
  MainForm.cs                 界面（登录注册 / 好友 / 联机房间）与业务逻辑
  UiControls.cs               圆角自绘控件（RoundPanel / RoundButton / RoundInput / Dot）
  RelayBridge.cs              房主/成员 WebSocket ↔ 本机 TCP 中转
  PresenceClient.cs           在线状态/通知 WebSocket（/ws）
  Updater.cs                  自更新（zip 解压替换 / exe 覆盖重启）
  Api.cs                      DTO 与 HTTP 客户端
  assets/icon.ico             图标（编译时内嵌资源）
```

## 一键安装（推荐）

新服务器（Ubuntu 22.04+/Debian 12+，root）一条命令：

```bash
curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install-play.sh | sudo bash
# raw 访问不了时用镜像：
curl -fsSL https://ghproxy.net/https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install-play.sh | sudo bash
# 或先下载再跑（同样能交互）：
curl -fsSL -o install-play.sh https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install-play.sh && sudo bash install-play.sh
```

按提示输入即可：**联机域名**（如 `play.example.com`，先把 DNS A 记录指向本机）、ACME 邮箱、公网 IP（自动探测，可确认/修改）、管理密码（可自动生成）、是否配 SMTP（可选）、独立管理页路径（可选）。

脚本会自动完成：装依赖 → 下载 playd（GitHub Release 资产，ghproxy 镜像/源码构建兜底）→ 建 `lanqiao` 用户与目录 → 写 `/etc/lanqiao-play/play.env` → systemd → Caddy 站点块 + 自动 HTTPS → 下载客户端 `LanqiaoPlay.exe` 并写好 **`server.txt`**（指向新域名）+ 打包 → 上传更新库 → 若已装岚桥主面板则自动接入「联机管理」→ 健康检查。

> 如果服务器已装 **宝塔面板 / nginx 占用 80 端口**：脚本会自动检测并改用 **nginx 反代 + certbot**（写入宝塔 vhost 目录 `/www/server/panel/vhost/nginx/<域名>.conf`，用 webroot 模式向 Let's Encrypt 申请证书并配置 443），不会去停你的 nginx/宝塔。

非交互（自动化）：

```bash
sudo bash install-play.sh --domain play.example.com --email you@example.com --yes   [--ip 1.2.3.4] [--admin-password 'xxx'] [--admin-path /lq-console-xxxx] [--skip-caddy] [--skip-panel]
```

完成后：
- 门户/下载：`https://<域名>/`、`https://<域名>/download`（单文件 exe）
- 可分享客户端：`/opt/lanqiao-play/client/`（`LanqiaoPlay.exe` + `server.txt` + zip）
- 更新库：已自动上传 `v0.1.5` 更新包
- 重复运行幂等：沿用已有密码/SMTP/路径，不会重复加 Caddy 块/重复上传

## 服务端部署（与岚桥面板同一台 2C2G VPS）

数据：`/opt/lanqiao-play/data/play.db`（SQLite）、`.../updates/`（客户端更新包）。
配置：`/etc/lanqiao-play/play.env`（0600 root）。systemd：`lanqiao-play.service`（User=lanqiao，MemoryMax=160M）。

```bash
# 构建（在 backend/ 下）
GOOS=linux GOARCH=amd64 CGO_ENABLED=0 go build -trimpath -ldflags '-s -w' -o playd ./cmd/playd

# /etc/lanqiao-play/play.env
PLAY_ADDR=127.0.0.1:18090
PLAY_DATA_DIR=/opt/lanqiao-play/data
PLAY_PUBLIC_URL=https://play.example.com
PLAY_ADMIN_PASSWORD=<管理端密码，建议与面板密码相同>
# 邮箱验证码（可选；不配 = 直接邮箱+密码注册）
PLAY_SMTP_HOST=
PLAY_SMTP_PORT=465
PLAY_SMTP_USER=
PLAY_SMTP_PASS=
PLAY_SMTP_FROM=
PLAY_SMTP_MODE=ssl          # ssl（465）| starttls（587）
```

`lanqiao-play.service` 见 `/etc/systemd/system/lanqiao-play.service`（`EnvironmentFile=/etc/lanqiao-play/play.env`、
`ExecStart=/opt/lanqiao-play/bin/playd`、`Restart=always`、`ProtectSystem=strict`、`ReadWritePaths=/opt/lanqiao-play/data`）。

### Caddy / 域名

`play.<隧道域名>` 一个独立站点反代到 `127.0.0.1:18090`（`deploy/Caddyfile.tmpl` 末尾已包含；`setup-https.sh` 渲染时自动带上）。

```caddyfile
play.example.com {
	encode zstd gzip
	reverse_proxy 127.0.0.1:18090
}
```

并在 DNS 加一条 `play` 的 A 记录指向服务器（灰云 / 仅 DNS），Caddy 会自动签证书（首次 reload 时）。WebSocket 自动经 `reverse_proxy` 透传。

## 服务端 API 速览

公开：
- `GET /api/health`
- `POST /api/auth/register` `{email,password,nickname?,code?}` → `{token,user}`
- `POST /api/auth/login` `{email,password}` → `{token,user}`
- `POST /api/auth/send-code` `{email}`（仅在配置 SMTP 后生效）
- `GET /api/client/update/latest` → `{update:{version,url,sha256,notes,size,created_at}|null}`
- `GET /updates/<file>`（客户端更新包下载）
- `GET /admin`（Web 管理端）

需 `Authorization: Bearer <token>`：
- `GET /api/me` · `POST /api/auth/logout`
- `GET /api/friends` → `{friends:[{id,nickname,email,friend_code,online}], incoming:[...], outgoing:[...]}`
- `POST /api/friends/request {code}`（好友码或邮箱）· `POST /api/friends/respond {request_id,accept}` · `DELETE /api/friends/{id}`
- `GET /api/rooms/mine` · `GET /api/rooms/{code}` · `POST /api/rooms {name,max_players}` · `POST /api/rooms/join {code}` · `POST /api/rooms/leave {code}` · `POST /api/rooms/close {code}` · `POST /api/rooms/kick {code,user_id}`

WebSocket：
- `GET /ws?token=<token>`：在线状态 + 通知（好友申请/申请通过/好友上下线/房间变化/更新推送）
- `GET /relay?token=<token>&room=<CODE>&role=host|member`：房间流量中转（见上）

管理端 API（`POST /api/admin/login {password}` 换 admin token，放 `Authorization: Bearer`）：
`GET /api/admin/overview` · `GET /api/admin/users?q=` · `POST /api/admin/users/{id}/ban {banned}` · `GET /api/admin/rooms` · `POST /api/admin/rooms/{code}/close` · `GET /api/admin/updates` · `POST /api/admin/updates`（multipart：`version`、`notes`、`file`）· `POST /api/admin/updates/push`

## Windows 客户端构建（原生 WinForms，.NET Framework 4.8，单文件 exe）

当前版本 **v0.1.6**：`apps/play-client/` 是纯 C# WinForms 客户端（无 Electron、无 WebView2、无附加 dll/config/assets 目录）：
自绘圆角控件（`UiControls.cs`）+ 按窗口 DPI 缩放（`GetDpiForWindow` → `Scale()`），高分屏字体清晰；**常驻内存约 60 MB**；**单文件 `LanqiaoPlay.exe` 约 170 KB**，双击即用、无需安装/管理员权限。

- 运行要求：Windows 10/11（自带 .NET Framework 4.8）。
- 服务端地址（`ServerConfig`，优先级从高到低）：
  1. 命令行 `--server <url>`
  2. 环境变量 `LQ_PLAY_SERVER`
  3. 客户端界面「切换服务器」保存的地址（`%LOCALAPPDATA%\lanqiao-play-client\server.txt`）
  4. exe 同目录 **`server.txt`**（第一行 URL）
  5. 内置默认 `https://play.fmjj.top`
  HTTP 接口 / `/ws` / `/relay` / 更新检查都跟随该地址；换服务器/换域名不用重编译。
- **登录页「切换服务器」**（v0.1.6+）：卡片下方显示「服务器：xxx」+「切换服务器」按钮 → 输入地址（可省略 https://）→ 自动检测（防抖 600ms 请求 `地址/api/health`，校验是 `lanqiao-play` 服务端并显示最新客户端版本）→ 检测通过后「保存并使用」→ 当前登录退出，用新服务器账号重新登录；也可「恢复默认」。
- 代码：`Program.cs`（入口 + ServerConfig）、`MainForm.cs`（界面/业务）、`UiControls.cs`（圆角自绘控件）、`RelayBridge.cs`（中转）、`PresenceClient.cs`（在线/通知）、`Updater.cs`（自更新）、`Api.cs`（DTO+HTTP）、`assets/icon.ico`（内嵌）。
- 构建（需要 .NET SDK；`dotnet build` 需在仓库外或已设 `EnableSourceLink=false`，本 csproj 已设）：
  ```bash
  cd apps/play-client
  dotnet build -c Release      # → bin/Release/net48/LanqiaoPlay.exe（唯一文件，约 170 KB）
  ```
  站点下载走 `GET /download`（直接发 `updates/LanqiaoPlay.exe`）；自动更新需要 zip（里面放 exe，自定义域名部署可再放 `server.txt`）：
  ```powershell
  tar.exe -a -c -f LanqiaoPlay-Windows-x64-v0.1.5.zip -C bin\Release\net48 LanqiaoPlay.exe
  ```
  然后在主面板「联机管理 → 客户端更新 / 推送」上传并推送（或 `POST /api/play-admin/updates`，multipart：version / notes / file）。
- 默认域名部署的直接下载 exe（`/download`）；**非 `play.fmjj.top` 域名部署**时 `/download` 会回退到含 `server.txt` 的 zip（脚本自动生成在 `/opt/lanqiao-play/client/`），保证玩家解压后连到自己的服务器。

## 更新推送怎么用

1. 管理端 → **客户端更新 / 推送** → 填版本号（如 `v0.1.6`，需**大于**当前客户端版本）、更新说明、选择 zip → 上传。
2. 点「推送给在线客户端」：服务端通过 `/ws` 把 `{"t":"update","update":{...}}` 推给所有在线客户端 → 客户端弹出更新框。
3. 客户端「立即更新」：下载 → 校验 SHA256 →
   - zip：解压到 `%LOCALAPPDATA%\lanqiao-play-client\updates\extract-<ver>` → `apply-update.bat`（robocopy /MIR 覆盖程序目录、重启 exe）→ 退出旧进程
   - exe（v0.1.4+ 支持）：`apply-update.bat` 用 `copy /Y` 覆盖 exe 并重启
4. 没在线的客户端下次启动时会 `GET /api/client/update/latest` 自动发现新版本（顶部提示条）。
5. 更新 zip 必须是「内容在根目录」的包（单文件版即 zip 里放 `LanqiaoPlay.exe`；自定义域名部署建议同时放 `server.txt`）。

## 设计边界 / 后续

- 当前仅 **Minecraft Java 版**：房主填端口，好友用「直接连接 `127.0.0.1:<端口>`」；未做自动写入 `servers.dat`，也未做局域网广播 sniff/伪造。
- Android 端暂未做（计划：账号/好友/房间管理，或做基岩版 UDP 中继后再考虑）。
- 仅服务端中转（无 P2P 打洞）；同一台 2C2G VPS 可承载小圈子朋友联机，人数多/流量大时需换更大带宽的服务器。
- 邮箱验证码：配置 SMTP 后自动启用；不配则邮箱+密码直接注册（仍要求邮箱唯一）。
- 安全：密码 bcrypt；会话 token 30 天；管理端密码在 `/etc/lanqiao-play/play.env`；管理端 token 12 小时；被封禁用户会立刻失去会话并无法连 WS。

## 在哪看注册用户、用量、联机连接

数据在 SQLite：`/opt/lanqiao-play/data/play.db`（表：`users` 账号、`usage` 用量、`rooms` 房间、`room_members` 成员、`friendships` / `friend_requests` 好友、`sessions`、`email_codes`、`updates`）。

### 1）主面板「联机管理」（推荐）

`https://frp.<域名>` 登录 → 左侧导航 **联机管理**（`/play-admin`）。数据来自联机服务端，由主面板服务端代理：
`/api/play-admin/*` → `http://127.0.0.1:18090/api/admin/*`（主面板自己向 playd 登录取 token，浏览器拿不到联机管理密码）。
需要主面板 env：`LQ_PLAY_ADMIN_URL=http://127.0.0.1:18090`、`LQ_PLAY_ADMIN_PASSWORD=<联机服务管理密码>`（`deploy/install.sh` 重装时会保留这两项）。
独立管理页默认 **关闭**（`/admin` 现在 404）：可用环境变量 `PLAY_ADMIN_PATH` 设一个自定的隐蔽路径重新启用（如 `/lq-console-xxxx`，本仓库线上设为 `/lq-console-7f3a9c`）；`PLAY_PANEL_URL`（如 `https://frp.example.com`）用于服务端主页的导航链接。

页面内容：
- **概览**：注册用户、当前在线、开放房间、中转中房间、已封禁、**累计联机连接**、**累计中转流量**
- **用户** 表新增列：**连接**（作为成员连入次数 / 作为房主被连接次数）、**中转流量**（上行·下行，悬停看细分）、**建房**（创建过的房间数）、**最后活跃**、注册时间；可搜索邮箱/昵称/好友码，可封禁/解封

### 2）服务端命令行速查

```bash
lq-play-stats             # 概览 + 全部用户与用量
lq-play-stats users       # 用户列表
lq-play-stats rooms       # 房间 / 成员 / 状态
lq-play-stats usage       # 按中转流量排行
```
（脚本在 `/usr/local/bin/lq-play-stats`，源码 `scripts/play-stats.sh`；数据文件可用 `PLAY_DB=` 覆盖。）

### 3）直接 SQL（sqlite3 已装在服务器上）

```bash
sqlite3 -header -column /opt/lanqiao-play/data/play.db "
SELECT u.id, u.email, u.nickname, u.created_at,
       COALESCE(us.connections,0) AS conn, COALESCE(us.connections_served,0) AS served,
       (SELECT COUNT(*) FROM rooms r WHERE r.host_id=u.id) AS rooms_created,
       COALESCE(us.bytes_up+us.bytes_down,0) AS bytes_total,
       COALESCE(us.last_seen,'') AS last_seen, u.banned
FROM users u LEFT JOIN usage us ON us.user_id=u.id ORDER BY u.id;"
```

`usage` 字段含义：`connections` 作为成员建立的联机连接次数、`connections_served` 作为房主被连接次数、`bytes_up` / `bytes_down` 作为成员的上传/下载字节、`bytes_served` 作为房主为成员转发的流量、`last_seen` 最近登录/连上 WS 的时间（UTC）。

> 统计口径：连接数 = 成员客户端每开一条本地 TCP 连接（open 流）计 1 次；流量在流关闭时累计（成员上下行之和即“中转流量”；房主的 `bytes_served` 为所有成员之和，不重复计入其 bytes_total）。服务重启不会丢（写在 SQLite）。

## 服务端主页（导航页）

`https://play.<域名>/` 是一个给玩家看的门户（由 playd 直接渲染）：

- 「下载 Windows 客户端」按钮（自动指向最新上传的更新包，显示版本号/大小）
- 「怎么联机？」三步图文
- 快速入口：下载客户端 / 管理后台（岚桥主面板） / 联机管理直达（`<主面板>/play-admin`） / 服务状态 JSON

页面里没有 `/admin` 链接；后台管理统一在 **岚桥主面板** 完成。


## 换服务器 / 换自己的域名部署

联机服务端不写死域名：域名在 env / Caddy / DNS 里；客户端地址见第 4 步。

### 1. 服务端（新 VPS）
```bash
# 构建（Go 1.24；本地/新机都一样）
cd backend
GOOS=linux GOARCH=amd64 CGO_ENABLED=0 go build -trimpath -ldflags '-s -w' -o playd ./cmd/playd
# 放 /opt/lanqiao-play/bin/playd；数据目录 /opt/lanqiao-play/data（属主 lanqiao）
```
`/etc/lanqiao-play/play.env`（0600 root）：
```
PLAY_ADDR=127.0.0.1:18090
PLAY_DATA_DIR=/opt/lanqiao-play/data
PLAY_PUBLIC_URL=https://play.你的域名.com
PLAY_ADMIN_PASSWORD=你的管理密码
PLAY_ADMIN_PATH=/你的隐藏路径            # 可选；留空 = 不提供独立管理页
PLAY_PANEL_URL=https://frp.你的域名.com   # 门户上的主面板链接（可选）
PLAY_GITHUB_URL=https://github.com/你/仓库/releases
PLAY_GITHUB_MIRROR_URL=https://gh.ddlc.top/https://github.com/你/仓库/releases/download/<tag>/LanqiaoPlay.exe
# SMTP 可选（QQ/163 授权码）
```
systemd：`lanqiao-play.service`（User=lanqiao，`EnvironmentFile=/etc/lanqiao-play/play.env`，`ExecStart=/opt/lanqiao-play/bin/playd`，Restart=always）。启动后 `curl http://127.0.0.1:18090/api/health`。

### 2. 域名 / Caddy
- DNS：`play.你的域名.com` 的 **A 记录 → 新服务器 IP**（灰云/仅 DNS）
- Caddy 加独立站点（`deploy/Caddyfile.tmpl` 已自带 `play.__TUNNEL_DOMAIN__` 块）：
```
play.你的域名.com {
	encode zstd gzip
	reverse_proxy 127.0.0.1:18090
}
```
`caddy validate && systemctl reload caddy`（首次 reload 自动签证书；反代自动透传 WebSocket）。

### 3. 主面板（联机管理，可选）
新机跑 `install.sh --domain 你的域名.com --email 你@邮箱` 部署岚桥主面板后，在 `/etc/lanqiao/lanqiao.env` 加：
`LQ_PLAY_ADMIN_URL=http://127.0.0.1:18090`、`LQ_PLAY_ADMIN_PASSWORD=<与 PLAY_ADMIN_PASSWORD 相同>` → `systemctl restart lanqiao`。
主面板左侧就会出现「联机管理」。

### 4. 客户端连到新服务器（不用重新编译）
客户端默认连 `https://play.fmjj.top`；按下面任一方式覆盖（优先级从高到低）：
1. **命令行**：`LanqiaoPlay.exe --server https://play.你的域名.com`
2. **环境变量**：`LQ_PLAY_SERVER=https://play.你的域名.com`
3. **exe 同目录 `server.txt`**：第一行写 `https://play.你的域名.com`（可加 `#` 注释）—— 双击 exe 也生效，最省事
4. 内置默认 `https://play.fmjj.top`

HTTP 接口、在线状态 `/ws`、中转 `/relay`、更新检查全部走这个地址（http→ws / https→wss 自动换算）。
改内置默认：编辑 `apps/play-client/Program.cs` 的 `ServerConfig.DefaultBase`，`dotnet build -c Release` 重新打包。

### 5. 迁移数据 / 发布客户端
- 数据迁移：拷贝旧机 `/opt/lanqiao-play/data/`（`play.db` + `updates/`）到新机同路径；SMTP 等 env 照旧。
- 发新版：主面板「联机管理 → 客户端更新 / 推送」上传 zip（`LanqiaoPlay-Windows-x64-v0.1.5.zip`，自动更新用）；
  同时把新的 `LanqiaoPlay.exe` 放到 `/opt/lanqiao-play/data/updates/LanqiaoPlay.exe`（网站 `/download` 直接发它）。
- 别人拿到客户端：不改配置时默认仍连 `https://play.fmjj.top`；要连自己的服务器就放 `server.txt` / 改 `DefaultBase` 重编 / 传 `--server`。
  自部署、修改、商用均可（Apache-2.0，见 LICENSE / NOTICE）。
