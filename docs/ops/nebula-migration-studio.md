# 岚桥 · 粉蓝云朵主题迁移与设计工作室运维手册

更新时间：2026-12-26。面向接手维护的工程师 / 运营。

## 1. 拓扑与入口

```
浏览器
  ├─ https://play.fmjj.top  → VPS Caddy → frps vhost :18080 → 家里 frpc → 127.0.0.1:18090 playd
  └─ https://frp.fmjj.top   → VPS Caddy → frps vhost :18080 → 家里 frpc → 127.0.0.1:8088 lanqiao(admin)
VPS 仍承担公网入口与节点角色：frps(:7000/:18080/:17500)、Caddy、nginx、lq-ask-proxy(127.0.0.1:8088→18080 供按需 TLS ask)。
家里 Ubuntu（hostname jun / 192.168.9.103 / sshd :520）承载全部业务后端与静态网页，无公网。
```

VPS 旧 `/opt/lanqiao` 与新版本无关：旧 `lanqiao.service` 已 `disable --now`，仅作回滚备份保留。

## 2. 家里 Ubuntu 文件布局

| 路径 | 内容 | 归属 |
|---|---|---|
| `/opt/wwwroot/lanqiao-admin/` | 管理后台前端（Vite dist，含 `/nebula/*` 图片与 ZCOOL 字体）由 lanqiao `LQ_WEB_DIR` 直接提供 | `lanqiao:lanqiao`，可由工作室写入 `content.json` |
| `/opt/wwwroot/lanqiao-user/` | 用户端静态站点（`index.html` + `assets/`），playd 通过 `PLAY_WEB_DIR` 优先读取磁盘，缺文件回退内嵌 | `lanqiao:lanqiao` |
| `/opt/wwwroot/studio/` | 设计工作室：`sites/{user,admin}/{draft,published,history}.json`、`media/` 图片 | `lanqiao:lanqiao`，仅 lanqiao 进程可写 |
| `/opt/lanqiao/bin/lanqiao` | 管理端 Go 二进制（含设计工作室 / MCP） | root 0755 |
| `/opt/lanqiao/data/lanqiao.db` | 管理端 SQLite 业务库（节点/隧道/用户等完整迁自家） | `lanqiao` 0600 |
| `/opt/lanqiao-play/` | playd 程序与数据（users/rooms/music 等，原本就在家里） | `lanqiao` |
| `/etc/lanqiao/lanqiao.env` | 管理端环境变量（含密钥/token，不入库） | root 0600 |
| `/etc/lanqiao-play/play.env` | playd 环境变量（含 QQ cookie 等，不入库） | root 0600 |
| `/etc/lanqiao-client/frpc-play.toml` | home→VPS frpc：`play-web-home-1`(18090, subdomain play) + `lanqiao-admin-home`(8088, subdomain frp) | root 0600 |
| `/opt/lanqiao-backups/` | 部署前备份、旧版二进制、`auto/` 每日自动备份 | root |

关键 env：`LQ_WEB_DIR=/opt/wwwroot/lanqiao-admin`、`LQ_STUDIO_DIR=/opt/wwwroot/studio`、`LQ_MCP_TOKEN=<随机>`、`PLAY_WEB_DIR=/opt/wwwroot/lanqiao-user`。

## 3. systemd 服务（home）

- `lanqiao.service`：管理端 & 设计工作室 API & `/mcp`（`0.0.0.0:8088`）。
- `lanqiao-vps-tunnel.service`：`ssh -N -L 127.0.0.1:17500:127.0.0.1:17500 root@47.238.190.59 -p 520 -i /root/.ssh/id_ed25519`，让家里控制面访问 VPS frps 管理 API；断线自动重连。
- `lanqiao-play.service`：playd（`127.0.0.1:18090`）。
- `lanqiao-frpc-play.service`：play/admin 网页反穿隧道。
- 已有 `lanqiao-frpc.service` 等保持原样。
- `lanqiao-auto-backup.timer` + `.service`（本轮新增）：每日 04:30 运行 `/usr/local/sbin/lanqiao-auto-backup.sh`，SQLite `.backup` 热备 `lanqiao.db`、`play.db`、studio、关键 env/配置到 `/opt/lanqiao-backups/auto/lanqiao-auto-<ts>.tgz`（root 0600，保留最近 14 份）。

防火墙/SSH：root 仅密码登录已修复（fail2ban 白名单 `192.168.9.0/24` 与 `100.64.0.0/10` 加在 `/etc/fail2ban/jail.local`）；**上线后请改强 root 密码并改用密钥**，不要再把密码写进聊天/文档。

## 4. 设计工作室 CMS（后台 `/studio`）

- 入口：管理员登录 `https://frp.fmjj.top` 后，左侧栏「运营 · OPERATE → 设计工作室」。
- 双站点：`user`（用户端 · 手账星球，18 字段）、`admin`（管理端 · 星云控制台，21 字段）。
- 字段类型：text / textarea / csv / number / switch / color / image。
- 工作流：编辑 → 保存草稿（`draft.json`）→ 发布上线（写 `published.json`、生成 `history/<ts>.json` 快照、同步 `wwwroot/lanqiao-{user,admin}/content.json`）→ 版本历史选择回滚并发布。
- 媒体库：上传图片（≤12MB，jpg/jpeg/png/gif/webp）→ `/studio-media/<name>`（公开只读带 CORS）；可复制 URL 或填入图片字段；「裁剪」弹窗：在图上按住拖动框选，比例预设（自由/1:1/4:5/16:9/3:4/4:3），Canvas 导出 JPEG 上传为新图。
- 运行时读取：
  - 用户端 `theme-nebula.js` 读取 `/api/studio/public/user`（CORS `*`，no-store）应用品牌/副标、欢迎语/说明、欢迎卡图、照片便签标签与四句文案、音乐盒文字、主辅主题色、左侧拼贴/音乐盒显示开关。用户端静态页现由 `/opt/wwwroot/lanqiao-user` 磁盘提供，改 CSS/JS/HTML 直接生效（缺失回退内嵌）。`index.html` 以 `?v=` 防缓存。
  - 管理端 `LoginPage.tsx`/`AppShell.tsx` 读取 `/api/studio/public/admin` 渲染登录页播报/按钮/徽章/气泡/便签/应援语与后台侧栏健康卡/便签/小云文案；主题色目前仅保存到内容，尚未绑定到全部 CSS 变量。
- API 一览（除 public/媒体 GET 外均需管理员 session cookie）：
  - `GET /api/studio/sites`、`GET /api/studio/content/{site}`、`PUT /api/studio/content/{site}`、`POST /api/studio/content/{site}/publish`、`POST /api/studio/content/{site}/rollback`
  - `GET /api/studio/media`、`POST /api/studio/media/upload`（multipart `file`，可选 `name`）、`POST /api/studio/media/crop` `{name,x,y,width,height}`
  - `GET /api/studio/public/{site}`、`GET /studio-media/{name}`
  - `POST /mcp`（及 `GET /mcp` 说明；OPTIONS 预检）

## 5. MCP（供 DSH / 智能体协作设计）

- 端点：`https://frp.fmjj.top/mcp`，Streamable HTTP，JSON-RPC 2.0；鉴权 `Authorization: Bearer <LQ_MCP_TOKEN>`。token 在家里 `/etc/lanqiao/lanqiao.env`；开发机副本 `D:\服务器\_archive\lanqiao-dev\mcp-token.txt`（**不要入库/不要外发**）。
- 工具：
  - `studio_list_sites` — 站点/字段 schema/默认值/更新时间
  - `studio_get_content {site}` — 草稿、已发布、历史版本
  - `studio_update_content {site, patch}` — 深度合并到草稿（不发布）
  - `studio_publish {site}` — 发布并生成历史
  - `studio_rollback {site, version}` — 恢复到历史并发布
  - `studio_list_media` — 媒体库
  - `studio_crop_media {name,x,y,width,height}` — 服务端裁剪生成新 jpg
  - `studio_upload_media {name,dataBase64}` — 上传 base64 图片（jpg/png/gif/webp，≤8MB）到媒体库，返回 `/studio-media/<name>`（2026-12-26 新增）
  - `studio_delete_media {name}` — 删除媒体库图片（2026-12-26 新增）
  - `studio_set_theme {site, accent?, accent2?, lilac?, amber?}` — 快捷改主题色草稿（2026-12-26 新增）
- DSH 接入（已在本机 desktop profile 完成）：workspace bundle `@local/lanqiao-studio-mcp`（配置型，`serverName: lanqiao_studio`，headers 里用本地 token，**该 bundle 目录不提交仓库**），经 `plugin_manager install_bundle` 安装，`application: applied`；会话中已出现 `mcp__lanqiao_studio__studio_*` 工具并成功调用 `studio_list_sites`。其它机器/会话在「Plugins → Add plugin」选本地目录或按同一 `cordis.patch.yml` 配置即可。
- 示例对话：「帮我把用户端欢迎语改成『晚上好呀』并发布」「把主题主色换成 #FF9DBB」「上传并裁一张 4:5 看板娘图填到欢迎卡」。模型应：先 get → update_content(patch) → 可选裁剪 → publish；写前可读 `history`，出错用 rollback。

## 6. 开发与部署

- Go（后端）：`cd backend; go build ./cmd/lanqiao`（管理端）/ `go build ./cmd/playd`；Linux amd64：`$env:GOOS='linux'; $env:GOARCH='amd64'; $env:CGO_ENABLED='0'; go build -trimpath -ldflags '-s -w' -o ../... ./cmd/lanqiao`。需把 `/opt/lanqiao/bin/lanqiao` 或 `/opt/lanqiao-play/bin/playd` 替换并 `systemctl restart lanqiao|lanqiao-play`。
- 前端：`cd frontend; npm run build` → 同步 `dist/*` 到 `/opt/wwwroot/lanqiao-admin/`（保留目录属主 `lanqiao`）。
- 用户端静态：源码 `backend/internal/play/userweb/`；同步到 `/opt/wwwroot/lanqiao-user/`（playd 磁盘优先读取；嵌入资源仍保留兜底）。
- systemd 沙箱注意：`lanqiao.service` 有 `ProtectSystem=strict`，新目录写入需加 drop-in `ReadWritePaths`（已有 `studio.conf` 放行 studio 与两个 wwwroot）。
- 回滚旧云上管理端：恢复 VPS `/etc/caddy/Caddyfile.bak-before-home-migration`、`systemctl enable --now lanqiao`（VPS）、停家里 `lanqiao`；数据备份在 VPS `/root/lanqiao-backup-202612260028.tgz`、家里 `/root/lanqiao-backup.tgz`、`/root/lq-data-final.tgz` 与每日自动备份。

## 7. 主题与设计令牌（1A+2A+3A+4A）

- 品牌：「过桥小云」粉蓝渐变圆底 + 兔耳白云 + 天蓝拱桥 + 蜜糖金四角星；字标站酷快乐体；用户端「岚桥 · 手账星球 LANQIAO HOME」，管理端「岚桥 · 星云控制台 NEBULA CONSOLE · ADMIN」。
- 色板：纸底 `#FFF6FA/#FFF7FB`、柔粉 `#FFE4EF`、樱粉 `#F48FAC`（深 `#EE7EA4/#D9638C`）、薰衣草 `#C9B4F4`、浅天蓝 `#DCEFFE`、天蓝 `#7FB8E5`、深天蓝 `#4A8DCB`、蜜糖金 `#F7C97A`、深紫墨 `#4A3B55`、次字 `#8A7A9C`、薄荷状态 `#2FA98C`。
- 用户端：`assets/theme-nebula.css` / `.js`（追加覆盖，旧 style.css 的 usamimi 预览块已移除）；管理端：`frontend/src/styles-nebula.css` + 组件改造；静态资源 `/nebula/*`。
- 已有动效：用户端云漂移/花瓣/泡泡/星星/波浪、三层鼠标视差、卡片流光、按钮回弹、图片轮播、兔耳云朵音乐盒音符/唱盘；管理端云/星/花瓣漂浮、侧栏选中摆动、卡片 hover、LIVE 呼吸点；全部提供 `prefers-reduced-motion` 降级（部分仅用户端）。
- 参考设计稿与实拍：`D:\服务器\_archive\lanqiao-dev\win-mockups-v5\`（A-brand-board、B-user-web-overview、D-admin-login、E-admin-overview 及 live-*、web-* 实拍）。

## 8. 2026-12-26 02:00–02:50 多智能体完善记录

- **DSH MCP 接入完成**：本机 desktop profile 已安装 workspace bundle `@local/lanqiao-studio-mcp`（`plugin_manager install_bundle` 返回 `application: applied`），会话内已实际调用 `mcp__lanqiao_studio__studio_list_sites` 成功。bundle 源目录 `D:\服务器\_archive\lanqiao-dev\dsh-bundle-lanqiao-studio\`（含本地 token，**不入库**）。
- **自动备份**：home `lanqiao-auto-backup.timer`（active）每日 04:30 运行 `/usr/local/sbin/lanqiao-auto-backup.sh`，已立即执行一次生成 `/opt/lanqiao-backups/auto/lanqiao-auto-20261226-022009.tgz`（49KB，含 lanqiao SQLite 热备、play.db 热备、studio sites/media、关键 env/frpc 配置；root 0600，保留最近 14 份）。
- **CSRF 同源修复（重要）**：`originOK` 原先依赖 `X-Forwarded-Proto`，经 Caddy→frps→home frpc 后被剥离导致 HTTPS 管理页面写操作（上传/裁剪/保存/发布、隧道新建等）被 403。现同主机名 http/https 均视为同源（跨站仍拒绝）。修复后实测真实浏览器：`/studio` 上传 PNG 成功 → 裁剪弹窗选 1:1/拖动框选 387×550 → 生成裁剪 JPEG 入库成功（测试图随后清理）。
- **用户端落地页（ds-userweb, DeepSeek）**：`theme-nebula.css` 追加 v11 登录/注册/验证码/找回密码主题（粉蓝、右侧柔和人物、四功能卡、渐变胶带标题、16px 圆角输入框、深玫瑰主按钮、对比度修复），v12 控制台多机型收口；`theme-nebula.js` 让 `.nebula-fx` 与音乐盒跟随 `#landing`/`#console` 视图切换，登录页显示云/花瓣/星星动态；`index.html` 版本 `v=2226`。实测 11 个尺寸登录页 issues=0；登录/退出/错误密码/注册·验证码·忘记密码表单切换/CMS 接口失败均无 pageerror；66 次控制台 tab 巡检 sizesWithIssues=0/11。新增 `--demo` 无需真实验证的离线渲染留待客户端发布说明。
- **管理端前端（ds-admin, DeepSeek）**：`styles.css`/`styles-nebula.css`/`NodesPage.tsx`/`StudioPage.tsx`：游戏管理 7 统计卡+标签页+搜索/表格/状态/上传/toast 统一粉蓝；节点管理底部新增「☁ 节点小贴士」三步引导卡（≤2 节点显示），旧 inline 深绿/米色改主题变量；修复 `.brand-symbol circle{fill:var(--green)}` 覆盖渐变与宽度压缩，登录页 logo 实测 112×112 彩色；Studio sticky 侧栏、busy spinner/aria-busy、toast 可关闭、字段「已改」徽标、字段数、label for/id、裁剪首帧尺寸正确、弹窗 role/aria/ESC 恢复滚动。构建通过，已部署 home `/opt/wwwroot/lanqiao-admin`（`index-Dw0tmKoh.css`/`index-CFO28cIl.js`，根智能体又追加 QA P1 CSS）。
- **Windows 客户端（ds-client, DeepSeek）**：`apps/play-client/` 换粉蓝「星云手账」主题：新调色板/糖果硬阴影/白描边/粉蓝渐变胶囊/天空渐变+云朵背景；重绘兔耳云朵过桥 Logo 与新多尺寸 app.ico；重配 `DrawOnpu`、登录/主界面/More 各页/弹窗；`--demo` 改离线确定性渲染便于自检。`dotnet build -c Release` 0 error（3 个原有 warning），FileVersion 0.6.2.0；自检渲染图 `_archive/lanqiao-dev/win-mockups-v5/client-nebula-*.png`（logo/login/overview/dialog/frp/rooms/music/bili/profile）。**尚未上传 GitHub Release 资产/未替换 dist 旧 exe**，如需发布建议升 0.6.3 后重新打包。
- **Kimi-K3.1-Pro 多机型视觉审计**：报告 `_archive/lanqiao-dev/qa-kimi/report.md`，14 机型 140 基本状态，P0=0。根智能体已修：用户端落地页换新（原 P1-1）、手机音乐球遮挡（≤1024 隐藏悬浮球，仍可从摸鱼电台进入）、管理端 320px `.wu-new` 裁切（≤380 隐藏该按钮，实测 / /studio /nodes 320/320 无溢出）、小字对比（`.metric-foot`→#6B5D7D、LIVE/quick/admin-online→#177A62、用户 `.pill`→#8E2552 on #FFE3EF）、移动触控目标（按钮≥44px、icon-button≥40、眼睛40、步骤按钮36、侧栏菜单44）。
- **最终构建/部署**：管理端 `index-Dw0tmKoh.css`+`index-CFO28cIl.js`，用户端 `theme-nebula.css?v=2226`，playd 最新嵌入与 `/opt/wwwroot/lanqiao-user` 同步；五项 systemd（lanqiao/lanqiao-play/lanqiao-frpc-play/lanqiao-vps-tunnel/lanqiao-auto-backup.timer）全部 active。
- **客户端 v0.6.3 发布（2026-12-26 14:22）**：版本号 0.6.2→0.6.3（`apps/play-client/Program.cs` 与 `PlayClient.csproj`），`dotnet build -c Release` 0 error；产物 `dist/LanqiaoPlay-v0.6.3.exe`（2,449,408 bytes，sha256 `783b8fb1457b2f57182fba40ecb67de23b2ee295dadb6c58ac6cde5745496233`）；已替换 GitHub Release `v2.20.0` 的 `LanqiaoPlay.exe` 资产（201，size 2449408）。`--render` / `--demo` 自检图 `_archive/lanqiao-dev/win-mockups-v5/client-nebula-v063-*.png`。`playd-linux-amd64` 与 `lanqiao-linux-amd64.tar.gz` 旧 release 资产未同步更新（线上已部署新二进制）。
- **夜间稳定性**：2026-12-26 04:32 自动备份 timer 已按计划运行生成 `lanqiao-auto-20261226-043201.tgz`（53KB）；次日 14:18 检查 5 项服务全部 active、两端公网 200。
- **管理端 P2 收口（ds-admin-p2, DeepSeek）**：新增 `src/lib/studioTheme.ts` `applyAdminTheme(theme)` 严格校验十六进制颜色并注入 `#nb-studio-theme` 样式（主按钮/选中导航/新建按钮/胶囊/健康条等按 accent→accent2 渐变，自动按对比度选深墨或纯白文字，默认渐变对比度 5.64，浅色 9.27，深色 6.84；非法 CSS 注入回退默认），`LoginPage`/`AppShell` 拉取公开内容后调用并监听 `ADMIN_THEME_EVENT`，`StudioPage` 发布/回滚后派发事件即时换色；`PlayAdminPage` 三张表上方加移动端「← 左右滑动查看完整表格 →」提示（仅 ≤760px 显示）；`StudioPage` 移动端固定底部操作条（保存草稿/发布上线，含 spinner/aria-busy，picker/crop 打开时不渲染且遮罩盖住）、分组快速跳转 chips、保存/发布 toast 移动端吸顶；辅助微字提升到 ≥11px 并加深；桌面矮屏侧栏紧凑。构建 `index-DgJUe1ds.css`+`index-Cfzn8hZE.js` 已部署，线上实测登录页/概览 `#nb-studio-theme` 生效、`/play-admin` 390px 滑动提示=1、`/studio` 390px `.st-mbar`=1、`.st-quick-jump`=1、无横向溢出、0 pageerror。
- **客户端 v0.6.4 照片墙（2026-12-26 14:50）**：应用户「背景太空、下方太空、之前收集的照片没用上」反馈，`apps/play-client` 新增嵌入 10 张此前收集的 `userweb/assets/anime-bg{4,6,7,10,12,13,14,17,19,20}.jpg`（PlayClient.csproj），`HandbookForm.cs` 新增 `DrawPolaroid` / `DrawSoftPortrait` / `DrawBackgroundPhotoWall` / `DrawEmptyOverviewGarden`：
  - 主界面背景（`DrawBackground` → `DrawBackgroundPhotoWall`，随 uiK 虚拟坐标缩放）：大幅柔焦写真 `anime-bg12`（右）、`anime-bg20`（左下）+ 右下角拍立得双照片 `anime-bg14`「おつかれさま ♡」、`anime-bg19`「ゆっくりでいいよ ♪」+ 花瓣星点；所有页面/有数据/空态都可见。
  - 概览空隧道与「我的 FRP 隧道」空态（`DrawEmptyOverviewGarden`，虚拟画布 780×380 随可用区域缩放，<0.79 用紧凑版保证文字可读）：顶部「小云的拍照角 · 今日もかわいい ♡」虚线标签、三张带和纸胶带的拍立得（bg6 粉和服「今日もかわいい♡」、bg13 蓝发双饮「おつかれさま ♡」、bg7 紫藤和服「がんばって！♪」，调整位置防止相片遮挡标题）、兔耳云朵底衬、手写气泡「今天也要元气满满 ♪」；右侧「✦ 还没有隧道？三步开启第一条隧道 ♪」手写便签卡（三步彩色数字圆点 + 底部「小云会一直在这里等你哦 ♡」）+ 蓝发猫耳圆头像 `anime-bg4` 与「がんばって ♪」气泡。用到的照片还包括 bg10（欢迎卡贴纸轮换池已有）、bg17（侧栏底部拍立得替换 chibi 并改题「かわいい♡」）。缺图时自动回退原有 chibi/纯色。
  - 登录页 `DrawAuthBackdrop` 追加三张拍立得：bg20「ゆっくりでいいよ ♡」左侧、bg6「今日もかわいい♡」右上、bg13「おつかれさま ♡」右下（不挡登录卡与音乐胶囊）。
  - 矮窗口（VH<682，如 960×600）隐藏侧栏底部便签/拍立得，避免压住流量检测卡。`Program.cs --demo` 新增第 5 参数 `empty` 渲染空隧道自检。
  - 版本 0.6.4：`dist/LanqiaoPlay-v0.6.4.exe`（3,980,288 B，sha256 `2f7547481be287f1d049d2013903800aecda90d5f9cdd1e411b4a94782d3929f`），GitHub Release `v2.20.0` 的 `LanqiaoPlay.exe` 已替换（201，3,980,288 B）。自检渲染：`_archive/lanqiao-dev/win-mockups-v5/client-v064-empty-1919x1079.png`（用户原始 1919×1079 空态）、`client-v064-login-1280x800.png`、`client-v064-frp-empty-1919x1079.png`，另 `client-photo-empty-{1280x800,1366x768,960x600}.png`、`client-photo-overview-1919x1079.png` 全部人工查看；dotnet build 0 error/3 既有 warning。
- **2026-12-26 15:00 收尾补齐**：
  - GitHub Release `v2.20.0` 三个资产全部与已部署版本同步：`LanqiaoPlay.exe`（3,980,288 B，v0.6.4 照片墙版）、`playd-linux-amd64`（16,711,864 B，含 userweb v2226 与磁盘优先读取）、`lanqiao-linux-amd64.tar.gz`（最终 6,753,054 B，包名 `lanqiao-v2.22.0-linux-amd64/`：bin/lanqiao + web 最终 dist + deploy + manifest）。上传后 release assets 列表核对一致。
  - 实时拓扑图（`TopologyGraph.tsx` + `styles-nebula.css`）：节点圆点/文字左移避免裁切（circle cx 300、text x317），节点名截断 7 字，字号提到 11.5px/10px/10px，粉蓝主题配色；线上实测 `ubuntu`「10 条映射」「公网入口 / frp.fmjj.top / 岚桥引擎 / frps core」清晰可读，无溢出。
  - 设计工作室媒体库新增删除：后端 `DELETE /api/studio/media/{name}`（`handleStudioMediaDelete`）与 StudioPage 媒体卡片「删除」按钮（带确认，busy 禁用，样式 `.danger`）；MCP 工具扩到 10 个（新增 `studio_upload_media` base64 上传、`studio_delete_media`、`studio_set_theme` 加入 tools/list）。已实测 MCP upload（data:image/png;base64）→ URL 200 → list_media → delete → 404；坏扩展名 `.exe` 被拒；HTTP 登录会话 DELETE 200、重复删除 400；测试文件全部清理，媒体库为空。管理端 dist `index-BFtKKCmt.css`/`index-dVtSxG7e.js` 与 lanqiao 二进制已部署 home。
- **用户端移动端顶栏重新设计（2026-12-26 15:10，theme-nebula.css v13/v13b/v13c/v14，`index.html ?v=2227`）**：原窄屏隐藏了「换背景 / 下载游戏客户端 / 换模板」且无等价入口。现 ≤1024px（含手机竖屏、平板、844×390 横屏）顶栏改为两行：首行仅新 Logo + 品牌副标；第二行居中虚线快捷栏，依次为「❄ 换背景」「⤓ 下载游戏客户端」「⤆ 退出」「▱ 换模板」四个等高 28px 圆角胶囊（≤430px 隐藏用户名避免换行；320px 自动换为居中的两行，topH≈126px）。实测 390×844：sw=cw=390，topH=96，四入口一行完整可见；320×568、844×390、820×1180、1024×768 全部无横向溢出、四入口可见、0 JS 错误；桌面端不变。截图 `_archive/lanqiao-dev/win-mockups-v5/web-mobile-top-v14-390.png`、`web-mobile-top-v15-{land,1024,820}.png`。playd 已重建（16,715,960 B，sha256 `48b617aa…7f37bc`）部署，并再次替换 GitHub Release `playd-linux-amd64` 资产；部署后恢复 `/opt/wwwroot/lanqiao-user/content.json`（881 B）以免删除静态发布副本。
- **客户端 v0.6.5 听歌修复 / B 站站内看视频 / 抗锯齿圆角（2026-12-26 15:35）**：
  - 听歌：修复 `DrawMusic` for 循环闭包捕获 bug（已改为 `int idx=i`），此前点任意行都传入循环结束后的同一索引；`PlayFromMascot`/随机听歌改为每次随机关键词 + 随机索引且排除上一首，不再重复；`PlayInApp` 切歌前 `controls.stop()` + `currentPlaylist.clear()` + 重新设 URL/play（WMP COM 实测可切到不同 media）；`PlayMusicAt` 增加请求序号防止异步乱序；音乐页新增「■ 停止」，正在播放行高亮 + 点同一行停止；底部小头像文案改为「换一首 ♪」。
  - B 站封面卡片墙：`HandbookForm.More.cs` 的 `DrawBili` 重写为 5 列圆角封面卡片（异步下载封面缩略图、时长胶囊、粉色播放按钮、UP 主/标题截断、播放数），支持热门刷新与搜索翻页（上一页/下一页）；底部 `ApplyDemoFixtures` 用已收集插画填充离线缩略图。`--demo ... bili` 渲染验证 `client-v065-bili-1280x800.png`。
  - 软件内播放视频：新增 `BiliPlayerForm.cs`（WPF `MediaPlayer` + `ElementHost`/`DrawingContext.DrawVideo` 自绘播放器，粉蓝深紫皮肤）与 `VideoSurface`；后端 `GET /api/user/bili/play?bvid=` 取 view + playurl（默认 360P 快速开播，?hd=1 优先 720P），返回 durl MP4 地址；客户端先用 HttpClient 下载到 `%TEMP%\lanqiao-play\bili\bili-*.mp4`（带进度条/百分比/体积）再本地播放，支持播放/暂停、停止/重播、进度拖动、静音、全屏(F/F11/Esc)、标题/UP/清晰度显示、错误提示与重试。**实测**：`--bilitest` 真实取流 BV1eiSMzsEG8，报告 `state=playing pos=2.55 total=157 title=《旋转の餐厅》 | 流畅 360P | 伤心欲茄222`（WPF MediaPlayer 本地解码播放通过；仅受 B 站番剧/付费/地区限制的视频提示错误）。
  - 圆角抗锯齿：Win11 改用 DWM `DwmSetWindowAttribute(33, DWMWCP_ROUND=2)` 系统合成抗锯齿圆角 + 淡粉描边（主窗体、`HbDialog`、`BiliPlayerForm`），去掉 1-bit `Region` 裁切；登录 `authPanel` 改透明面板 + `DrawAuthCard` 抗锯齿圆角、不再设 Region；`BufferedPanel` 启用 SupportsTransparentBackColor；含 CS_DROPSHADOW。
  - 发布：`dist/LanqiaoPlay-v0.6.5.exe`（4,008,960 B，sha256 `eadad601eab4b7642d71ffb1da7534e3434da1e74e96f92736f62d49c9a24ce3`）；GitHub Release `v2.20.0` 的 `LanqiaoPlay.exe`（4,008,960 B）与 `playd-linux-amd64`（16,732,344 B，含 /bili/play）已替换；playd 已部署 home（active）。单文件 exe 独立复制到空目录运行自检通过（WPF 程序集来自系统 GAC）。
- **客户端 v0.6.6 听歌去重 & 随机改版（2026-12-26 15:42）**：用户反馈列表全是重复「晴天」。根因：随机关键词用单首歌名（如「晴天」），QQ 搜索 30 条大多是同名翻唱/不同版本；且随机选到同名概率高。修复：后端 `play/userfun.go` 新增 `musicTitleKey`（去括号后缀/空白标点/常见 Live·伴奏·Remix 后缀，英文小写）与 `dedupeMusicResults`，`/api/user/music/search` 的 QQ 与网易云结果都按归一化歌名去重（保留搜索结果第一条），返回 `raw_count`；实测「晴天」30→8 条：「晴天(周杰伦)、发如雪、晴(汪苏泷)、Sunny Day、…」，搜索歌手「周杰伦/林俊杰/邓紫棋」各 30 首均不重复。客户端 `HandbookForm.More.cs`：`RAND_KWS` 改为 18 位歌手名（周杰伦/林俊杰/薛之谦/邓紫棋/孙燕姿/五月天/陈奕迅/…），随机听歌=随机歌手 + 客户侧 `DedupeMusic` 再去重 + `AvailableMusicIndexes` 排除上一首索引与同名标题；`PlayMusicAt` 返回 bool，随机时最多重试 4 首不可播歌曲；列表文案显示「随机到歌手「X」· N 首不重复好歌（已合并 M 条同名重复）」。v0.6.6：`dist/LanqiaoPlay-v0.6.6.exe`（4,010,496 B，sha256 `24acc7f1688c95258093371204288ca82b969de2c3e8500a7597ffa19e7660b5`），GitHub Release `LanqiaoPlay.exe` 与最新 `playd-linux-amd64` 已替换，playd 已部署 home。
