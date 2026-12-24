# 更新日志（CHANGELOG）

## v2.22.0 — 2026-12-24

- **客户端 ↔ 网页自动登录打通（服务端部分）**：playd 新增
  - `POST /api/auth/one-time-code`（需登录 Bearer）：签发一次性授权码（48 hex、60 秒有效、单次使用），返回 `{code, expires_in:60}`
  - `POST /api/auth/exchange` `{code}`：先删后用防并发重放 → 校验过期/封禁 → 新建 30 天会话，返回 `{token, user}`
  - `GET /auth/bridge?code=…`：浏览器自动登录落地页（手账风，读到 code 后调 exchange、把 token 写入 `localStorage.lq_user_token` 后跳转 `/`）；新增 `auth_one_time` 表并自动清理过期码
  - 实测：登录 → one-time-code 200 → exchange 200 → 新 token `/api/me` = junyu；同码复用 400；伪造码 400；未登录 401；bridge 页 200。已部署家里 playd。
- 客户端调用约定：网页/客户端任一已登录 → 调 one-time-code → 打开 `https://<play 域名>/auth/bridge?code=<code>` 或 `lanqiao://auth?code=<code>&server=<server>` → 另一端 exchange 拿 token 自动登录。


## v2.21.3 — 2026-12-24

- **随机歌单改为「多位歌手混合」**：之前随机词是单个歌手（如「赵雷」）→ 30 首全是同一个人的歌、歌手重复 → 现在：
  - 每次随机抽 **18 位不同歌手/风格**关键词并发搜索（每词 1 页 10 条）
  - 合并时**歌名去重 + 歌手去重**（同歌手只留 1 首、同名翻唱丢弃，歌手名归一化），不足 24 首才从「不同歌手」候选中补歌名不重复的
  - 结果随机打乱 → 通常 40+ 首，**歌名 & 歌手都几乎全部不同**；随机混合模式隐藏加载更多（显示「到底啦」），点「随机听歌 / 随机换一批」再换一批
  - 搜索框显示「随机混合：A、B、C 等 18 位」；手动搜索行为不变
- 已部署家里 playd；实测连续 3 轮：46 首/46 位不同歌手、41/41、49/49。


## v2.21.2 — 2026-12-24

- **随机听歌不再「全是同名」**：原来随机词是歌名（如「晴天」「稻香」），QQ 音乐返回 30 首全是翻唱同名 → 现在：
  - 随机词换成 60 个**歌手 / 风格**关键词（周杰伦、林俊杰、邓紫棋、五月天、久石让、轻音乐、ACG、民谣、爵士、Taylor Swift…），每次随机取一个（不连续重复），搜出来就是该歌手/风格下不同的歌
  - 随机模式对歌名做规范化去重（忽略大小写/空格/括号内后缀），过滤同名翻唱；`state.music.seen` 跨页去重，加载更多也不会重复加入同名
  - 音乐球「随机换一批」与电台「随机听歌」都走同一套；显式搜索仍保留全部结果（不强行去重）
- 已部署家里 playd；实测连续 3 轮随机：赵雷 27 首全不同名 / 王力宏 29 首全不同名 / Beyond 25 首全不同名。


## v2.21.1 — 2026-12-24

- **摸鱼电台改为纯列表（不要图片）+ 多页加载 + 手写感字体**
  - 电台页去掉封面图卡片：改为 `music-list` 列表行（序号 · 歌名 · 歌手·专辑 · 时长 · 播放按钮），当前曲高亮「♪ 在放 / 暂停」，hover 手账浮起；迷你播放条封面图隐藏（`#mpCover`）
  - 搜索支持分页：`/api/user/music/search?q=&page=&num=`（QQ 音乐 `num_per_page`/`page_num`，默认每页 30，最大 50），返回 `page/page_size/has_more`；电台底部「第 X 页 · 已显示 N 首」+ **加载更多 ↓**（追加下一页），音乐球面板底部同样有「加载更多 ↓（第 X 页）」
  - 字体：歌名/按钮用站酷快乐体（`--font-title`）带手写圆润感，歌手/专辑/时长用幼圆·楷体；音乐球面板列表同步字体，去掉当前曲封面图改为 ♪ 图标
- 已部署家里 playd；实测：搜「周杰伦」第 1 页 30 首（无图片）→ 加载更多 → 60 首、第 2 页歌不同；点第一首正常播放（时长 258s，音乐球同步在放），0 pageerror。


## v2.21.0 — 2026-12-24

- **音乐恢复可播放：接入 QQ 音乐（可选 Cookie）**
  - 原网易云 vkeys 的取播放地址接口已失效（detail 一律 code 500；网易云匿名 outer URL 302→404）→ 搜索能动但放不了
  - playd 新增 `PLAY_QQ_COOKIE`（只放本机 play.env，不入库）：配了就走 QQ 音乐 —— 搜索 `musicu.fcg DoSearchForQQMusicDesktop`（歌名/歌手/专辑/封面/时长）→ 播放地址 `vkey.GetVkeyServer CgiGetVkey`（带 Cookie，VIP 歌可取到 purl）→ 转 `https://sjy6.stream.qqmusic.qq.com/...m4a`  https 直链；没配则保留旧网易云搜索兜底
  - `/api/user/music/search`、`/api/user/music/url` 支持 QQ songmid（14 位）；错误提示区分「拿不到地址 / 未配置 / 登录态过期」
- **左下角「音乐球」小团子 + 播放列表**
  - 悬浮粉色手账球（呼吸、眨眼、播放时音符跳动、绿色光环）；点击弹出面板：当前歌曲 / 封面、⏮ ⏯ ⏭、🎲 随机换一批、搜索框、**歌单列表**（点歌即播、当前曲高亮「♪ 在放」）
  - 与「摸鱼电台」共享队列与播放器；「摸鱼电台」搜索/随机/播完自动下一首同步刷新音乐球；不在电台页也能在音乐球里搜歌入歌单
  - 移动端缩小并贴左下；prefers-reduced-motion 关闭动画
- 已部署家里 playd；实测：搜索「晴天」12 首（QQ 源）→ 点第一首（周杰伦 晴天）→ audio 正常播放（readyState 4 / 时长 269.8s / 播放中），音乐球面板与迷你播放条同步。


## v2.20.0 — 2026-12-24

- **代码整理 + 全量中文文档（按新架构重写）**
  - README 重写：三端一节点分工、目录地图、三种一键部署（单机全装 / 家里反穿 / 加节点）、文档索引、从源码构建。
  - docs 新增：`MANUAL-ADMIN.md`（后台管理端）、`MANUAL-WEB.md`（用户端网页）、`MANUAL-CLIENT.md`（Windows 客户端）、`MANUAL-NODE.md`（节点接入）；重写 `DEPLOY.md`、`OPERATIONS.md`、`ARCHITECTURE.md`；删除旧 `PLAY.md`（并入新手册）；保留 `GAME-SERVERS.md`。
  - 新增 `deploy/play/install-play-behind-frp.sh`（家里/内网无公网 IP：装 playd + frpc 反穿到云上 frps，打印云上 Caddy/lanqiao 2 步）；`deploy/play/README.md`、`deploy/node/README.md`。
  - 节点安装脚本从 Go 字符串改为独立模板 `backend/internal/api/node_install.sh.tmpl`（`//go:embed`），`nodes.go` 仅做占位替换。
  - 新增 `scripts/build-client.ps1`（dotnet build Windows 客户端并复制到 dist/）。
- **仓库脱敏**：代码与文档中不再包含任何真实域名 / IP / 邮箱 / 密码 / Token（统一 `example.com` 占位）；改为运行时配置：
  - playd：`mail_template.go` 用户中心链接改用 `PLAY_PUBLIC_URL`（`mailPublicURL`），Message-ID 用 `.local`；`PLAY_FRP_SERVER_ADDR` 默认 `frp.example.com`；`mygame.example.com` 示例。
  - lanqiao：节点 frps `subDomainHost` 默认 `example.com`；独立管理页返回链接、节点页/联机管理页占位域名；前端重新构建。
  - Windows 客户端：`ServerConfig.DefaultBase` 占位 `https://play.example.com`（真实地址由 `--server`/`LQ_PLAY_SERVER`/`server.txt`/界面切换提供）。
  - `install-play.sh`：去掉硬编码域名特判，改 `CLIENT_DEFAULT_BASE` 环境变量（默认 `play.example.com`）。
- 已编译部署：lanqiao v2.20.0（主 VPS）+ playd（家里），health/发信/联机管理代理均 200；`go test ./internal/play -run TestVerifyMail` 通过；新脚本 `bash -n` 通过。


## v2.19.2 — 2026-12-24

- **验证码邮件精简**（按用户要求「不要隧道面板，B站，地址」）：
  - HTML 页脚只保留「🏠 岚桥用户中心」与「🐙 GitHub」两个链接，去掉「隧道面板」「B 站」链接。
  - 纯文本回退版本删除所有裸地址（`https://…` 行），只留内容与验证码。
  - 注册文案 Tip 去掉「B 站」字样（改为「FRP 隧道、游戏房间、摸鱼电台都在等你～」），邮件里不再出现 B 站/隧道面板/裸地址。
  - 单测增加反向断言（<面板域名> / space.bilibili.com / 隧道面板 / B 站 / http 不得出现），全部通过；已部署家里 playd，two 个发信接口实测 200。


## v2.19.1 — 2026-12-24

- **验证码邮件改为二次元手账风 HTML 邮件**（注册 / 验证码登录 / 重置密码 三种用途全部生效）
  - 新增 `internal/play/mail_template.go`：`buildVerifyMIME` 生成 `multipart/related { multipart/alternative { text/plain(base64), text/html(base64) }, image/jpeg inline cid:lq-chibi@lanqiao }`，无法显示 HTML 的客户端回退纯文本。
  - 邮件内容：樱粉和纸胶带 + 虚线手账卡 + 翠绿印章「岚」+ CID 内嵌看板娘拍立得（anime-chibi.jpg，37KB 随信内嵌，不依赖外网）+ 粉气泡问候 + 42px 翠绿大验证码框 + 有效期胶囊 + 三用途专属文案 + 用户中心/隧道面板/GitHub/B站链接。
  - `admin.go`：`SMTPConfig.send` 拆出 `sendRaw`；注册验证码改走 `sendVerify(email,"register",code)`；`authmore.go` 的 login/reset 改走 `sendVerify`。
  - 新增 `mail_template_test.go`（MIME 结构/主题编码/HTML 内容解码/纯文本回退 断言通过）。
  - 已编译部署家里 playd；实测 `forgot-code`/`send-login-code` 真实发信 200（约 2.8s，SMTP 接受）。


## v2.19.0 — 2026-12-24

- **多种登录方式：邮箱验证码登录 + 忘记密码（重置）**
  - 新增公开接口：`POST /api/auth/send-login-code`（给已注册邮箱发登录验证码）、`POST /api/auth/login-code`（验证码登录）、`POST /api/auth/forgot-code`（忘记密码发重置验证码）、`POST /api/auth/reset-password`（验证码重置密码并自动登录）。
  - 验证码独立存 `auth_codes(email, purpose, code, expires_at)` 表（purpose=login/reset，10 分钟有效、一次性、60s 重发节流），与注册验证码互不影响；重置密码后删除该用户所有旧 sessions（让旧登录失效）再发新 session。
  - 登录卡片：保留邮箱+密码登录；新增「用邮箱验证码登录」「忘记密码？」入口；验证码登录表单（邮箱+6位验证码+发送按钮 60s 倒计时）；忘记密码表单（邮箱+验证码+新密码×2 → 重置并自动登录）；登出后回到密码登录表单。
  - 链接按钮（.link-btn）深绿虚线下划线 hover 粉，贴合手账风。
  - 已编译部署家里 playd；实测：send-login-code/forgot-code 200（真实发信成功）、错误验证码 400、验证码登录 200 → junyu、重置临时密码 200 → 新密码可登录 / 旧密码 401 → 再重置回原密码成功；Playwright：链接可见 → 验证码表单 → 注入验证码登录 → 进入控制台 → 退出 → 忘记密码表单 → 返回密码登录，0 pageerror。


## v2.18.0 — 2026-12-24

- **B 站搜索增强**：`/api/user/bili/search` 支持 `page` / `page_size`（默认 30，最大 50，页 1–50），返回 `num_pages / num_results / has_more`；对 B 站风控/非 JSON 响应重试 3 次（指数退避 300/600/900ms），失败提示友好。前端「追番 / B 站」：搜索结果显示「共约 N 条 · 第 X/Y 页」+ 每页 30 条；底部「**加载更多 ↓**」追加下一页、到最后一页提示「已到最后一页」；热门模式显示「热门视频」状态；`biliMore()` 防重复点击。
- **摸鱼电台打开即有随机歌单**：进入电台 tab 若列表为空 → 自动从 30+ 首经典歌名里随机选一首搜索并展示（无需再点搜歌）；新增「随机听歌」按钮可换一批。
- 已编译部署家里 playd；实测：B 站搜「猫」第 1 页 30 条（34 页 / 共约 1000 条）→ 加载更多 60 条；按名字搜索 30 条；电台打开自动载入「平凡之路」12 首；0 pageerror。


## v2.17.2 — 2026-12-24

- **鼠标拖尾改为丝带线条**：去掉逐颗粒子（纸屑 DOM），改为 `<canvas class="trail-canvas">` 全屏画布：
  - 记录最近 70 个指针点（460ms 生命），按时间/位置渐隐，二次贝塞尔平滑连线，线宽由 1px→6px 渐粗、颜色 樱粉(332°)→薄荷绿(160°) 渐变，笔尖白色高光点；跟手、流畅。
  - 仅 `pointer:fine` 启用，`prefers-reduced-motion` 隐藏；窗口 resize 自适应 dpr（≤2）。
- 实测：canvas 存在、无旧 `.trail-bit`；合成移动后 canvas 有 1670 个非透明像素，截图中可见粉→绿拖尾线。


## v2.17.1 — 2026-12-24

- **Kimi-K3 设计细节迭代（handbook-v2 v3）**
  - 概览页 `view-scrap` 下方新增**明信片小票**（红框处）：网站运行时间（来自 `/api/health` 新增的 `uptime_sec`/`started_at`）、实时时钟（HH:MM:SS，冒号 1s 闪）、GitHub 仓库链接、B 站链接（https://<B站主页>）；≤640 折两行。
  - **侧栏导航更醒目**：2px 粉边 + 图标圆片 + 选中态渐变 `#FF8FB8→#F7609A` + 2px 外描边 + 左白竖条。
  - 左侧竖排标题「岚桥手账」→「**岚桥 FRP**」（text-orientation upright，32px，字距 6px，高 230px）。
  - **背景透出**：`#console::before` opacity 1 / 宽 38vw / 遮罩更窄；方格线 .16→.12；view 内卡片/统计卡 88% 白 + blur6；顶栏 82%；tpl7 .62→.70。
  - **手账主题拖尾**：指针移动撒 24 池化纸屑（4 色）+ 星星 clip-path，下落旋转淡出；pointer:fine 才启用，≤640 与 reduced-motion 关闭。
- 已重新编译 playd 部署家里；实测 uptime 4 分钟 / clock 11:45:33 / 标题 岚桥 FRP / 明信片渲染正常，0 pageerror。


## v2.17.0 — 2026-12-24

- **handbook-v2（手账贴纸深化版）并入生产 userweb**：<用户端域名> 线上用户端从 v2.15 旧设计升级为设计评审通过的 handbook-v2：
  - 新印章 Logo、`left-zone` 左侧手账拼贴列（≥1420）、7 套模板（1–4 + 5 糖果 / 6 牛皮纸 / 7 夜光星空；`data-tpl` + `body.tpl-N`，N/7）
  - 细线 SVG 图标导航、手账背景/贴纸/拍立得/互动气泡、Q 弹按钮、轻量樱花星拖尾、tab 切换两段过渡（tab-leave + stagger）、390 2×3 顶部导航
  - 保留全部真实功能：登录注册（验证码/邀请码）、FRP 隧道与映射（含 frpc 配置）、游戏房间、摸鱼电台、B 站、个人资料/头像、流量检测、换背景（20 张）、换模板
  - 修旧 bug：登录/注册成功后按钮未恢复导致「退出后再登录」卡在“登录中…”；modal Esc 关闭；复制失败降级；媒体卡片键盘可操作
  - 已重新编译 playd 部署家里 Ubuntu（16470200 B），并实测：login→console（handbook tpl-3）、FRP 页、资料页、无 4xx/pageerror


## v2.16.1 — 2026-12-24

- **把 <用户端域名>（联机服务端 + 用户端网页 + 下载/更新 + 数据）迁移到家里 Ubuntu（无公网 IP）**
  - 云上保留：<面板域名> 管理后台（lanqiao）、frps（7000/18080/17500）、Caddy(443)
  - 家里跑 playd 127.0.0.1:18090 + `lanqiao-frpc-play.service`（独立 frpc：subdomain=play → 18090）
  - 云 Caddy：`<用户端域名>` 的 upstream 由 127.0.0.1:18090 改为 127.0.0.1:18080（frps vhost → 家里 frpc → playd）
  - `LQ_PLAY_ADMIN_URL` 改为 `https://<用户端域名>`；家里 play.env：`PLAY_PANEL_INTERNAL_URL=https://<面板域名>`、`PLAY_FRP_ADMIN_URL=https://<面板域名>/lq-frps-admin`（新增 Caddy 路径代理 `uri strip_prefix` → 127.0.0.1:17500，用户流量检测继续可用）
  - 已从云主机移除旧 `/opt/lanqiao-play`、`/etc/lanqiao-play` 与 `lanqiao-play.service`（备份 `/root/play-migrate.tgz`），18090 无监听
  - 实测：play 门户 200 / health ok / download 200 (178688) / junyu 登录 200 / traffic ok:true / 联机管理代理 200


## v2.16.0 — 2026-12-24

- **后台「节点管理」+ 节点自助接入向导（阶段 A）**
  - 新表 `frp_nodes`；`GET/POST /api/nodes`、`DELETE /api/nodes/{id}`、`POST /api/nodes/{id}/probe`；
    公开接口 `GET /api/node/install.sh?token=`、`POST /api/node/register`、`POST /api/node/heartbeat`。
  - 后台新页 **节点管理**（`/nodes`，导航「节点管理」）：填 名称/公网 IP/节点域名(可选)/端口(默认 7000/18080/17500/18091/20000–29999) → 生成一条 `curl … | sudo bash` 安装命令（一次性 token）→ 新服务器 root 运行 → 页面提示去云厂商安全组放行清单 → 每 4s 自动探测 / 手动「立即探测」→ 端口通自动「在线」。
  - 安装脚本（控制面动态生成）：装 frps 0.72.1（GitHub + ghproxy 兜底）、写 `/etc/lanqiao-node/frps.toml`（token/TLS/allowPorts 来自控制面）、systemd `lanqiao-frps-node`、ufw 自动放行、回调 register；脚本已去 CRLF，`bash -n` 通过。
  - 控制面后台每 15s 探测所有节点（TCP 连 bind 端口 → online/pending/offline）。
  - 修复：曾用表名 `nodes` 与 lanqiao v1→v2 迁移的 legacy `nodes` 冲突（会尝试改名为 legacy_nodes）→ 改用 `frp_nodes`。


## v2.15.0 — 2026-12-24

- **左侧栏 4 套模板**（侧栏底部「🎨 换侧栏模板」循环切换，存 localStorage `lq_side_tpl`）：
  1. 动漫名片（原版：封面+胶带+头像+徽章+台词）
  2. 大立绘（整张动漫立绘 268px + 渐变压字昵称）
  3. 手账贴纸（方格纸底 + 拍立得 Q 版照片 + 和纸胶带 + 贴纸 + 便签 + 粉圆角贴纸导航）
  4. 暗夜星河（深蓝紫渐变 + 星空点阵 + 发光导航 + 深色流量卡）
- 新增全站插图总览联系表 `/assets/gallery.jpg`（23 张：hero/room/banner/chibi×2/bg3–20），页脚加了「🖼 查看全部插图」链接。
- `?v=2151`。


## v2.14.1 — 2026-12-23

- **背景插画扩充 + 修正裁切（终于能看到头了）**：
  - 换背景从 5 张扩到 **20 张**（新抓 15 张 nekos.best 插画：和服猫娘、白帽衫猫娘、双马尾、女仆、书房猫娘、樱花、街景等），chibi 贴纸换成新 Q 版图（`anime-chibi.jpg` / `anime-chibi2.jpg`）；
  - 登录页 / 控制台背景改为 **`top` 对齐**（原来 `bottom` 对齐 → 只剩身体），宽度/遮罩重调：控制台右侧插画改 `right:0; width:36vw; center top`，内容区收窄到 820（布局 1250），右边完整露出头部；
  - 欢迎横幅插画、侧栏名片封面也上移对齐头部；
  - 实测控制台右侧能完整看到动漫少女的头/脸，登录页也不截头。
- `?v=2142`；新资源：`anime-bg6…20.jpg`、`anime-chibi2.jpg`。


## v2.14.0 — 2026-12-23

- **左侧导航二次元妆饰**：
  - 侧栏加动漫风「个人名片」：anime-room 封面 + 和纸胶带 + 圆形 Q 版头像（会同步你上传的头像）+ 昵称 + 「🌸 岚桥居民 / ✦ LV.1」徽章 + 每日随机小台词；
  - 侧栏整体粉绿渐变纸感底 + 网点，边角悬浮装饰 🌸✦🍀，加和纸胶带/花边分隔线、底部丝带「♡ 岚桥 · 与你同行 ♡」；
  - 导航按钮：悬停/选中出现 ♡/♥ 标记，选中项有流光动画；导航区半透明白底；
  - 流量检测卡片、Q 版小贴纸也套上白边/虚线贴纸样式；
  - 手机端（≤1024）隐藏个人名片与浮饰，保留导航与流量卡。
- `?v=2140`。


## v2.13.3 — 2026-12-23

- **修复 B 站封面/缩略图显示不出来**：B 站图片 CDN（i0/i1.hdslb.com）对 Referer 为 `https://<用户端域名>/` 的请求返回 **403**，浏览器 `<img>` 默认带 Referer → 全部裂图。
  在 `<head>` 加 `<meta name="referrer" content="no-referrer">`（全站图片不再带 Referer），实测 B 站热门 12 张封面全部加载成功（1920×1080 等）、内嵌播放器 iframe 正常。
- 资源版本 `?v=2133`。


## v2.13.2 — 2026-12-23

- **真正自适应（不用手动缩放到 75%）**：
  - 手机（≤760）：单列布局 + 字号/间距流体缩放（`clamp()`，h1 28px→46px 随宽度变化，主视觉卡高度 clamp 158–290px）；
  - 平板 / 手机「桌面模式」（761–1024）：**两栏布局**（左文案+特性卡、右登录卡），h1 `clamp(32px,4.2vw,42px)`，登录卡自适应宽度；插画背景恢复显示；
  - 桌面（>1024）：保持原样（h1 52px 两栏）。
  - 实测 320/360/390/420/480/540/600/720/768/900/980/1200 宽度均无横向溢出；980 为两栏、390 为单列手机版。
- 资源版本 `?v=2132`。


## v2.13.1 — 2026-12-23

- **修复部分手机浏览器仍显示旧版/桌面版布局**：
  - 手机布局断点 760px → **1024px**（浏览器开「电脑版/桌面版网站」或视口变宽时也走手机单列布局）；
  - 加 `color-scheme: light` + `<meta name="color-scheme" content="light">` + `theme-color`（避免手机深色模式/自动深色把页面变黑）；
  - 静态资源 `Cache-Control` 从 `max-age=3600` 改为 `no-cache, must-revalidate`，HTML 里 CSS/JS 加 `?v=2131`（避免改版后手机拿旧 CSS 一小时）；
  - 加 `-webkit-text-size-adjust:100%` 防字体缩放异常。
- 实测 390×844、980 宽（桌面模式）、强制 dark 模拟：均为浅色单列手机布局（hero 竖排、h1 28/31px、顶栏右上为「登录」）。


## v2.13.0 — 2026-12-23

- **动态效果**：鼠标移动时登录页/控制台动漫背景产生 **视差位移**（`--mx/--my` + translate3d，rAF 节流）；新增缓慢流动的 **极光色块**（3 个 blur 光斑，auroraMove 动画）；Q 版贴纸轻微上下浮动（chibi 动画）。
- **手机端适配**（≤760px 专用布局，实测 390×844）：
  - 登录/注册页改单列：标题 → 动漫主视觉卡（`mobile-art`，裁切 hero 插画）→ 登录/注册卡；
  - 隐藏桌面端的四格特性卡与装饰贴纸；输入框 16px 防 iOS 聚焦放大；按钮/间隔加大；验证码行、邀请码字段在手机上排布正常；
  - 控制台手机端：导航变 2 列网格、顶部条换行、卡片/搜索/媒体网格自适应、内容不再限宽 880。
- 新增 `anime-bg3/4/5.jpg`（换背景用），web 字体与插画随 playd 内嵌。


## v2.12.2 — 2026-12-23

- **控制台背景不再单调**：右侧整幅动漫插画（`--bg` 可换），卡片/侧栏改半透明毛玻璃让插画透出来，整页加淡彩插画 + 网点；飘落花瓣（🌸🍃✨ 14 枚 CSS 动画）。
- 顶部新增 **🎨 换背景** 按钮：5 张插画循环切换（`/assets/anime-room.jpg`、`anime-hero.jpg`、`anime-bg3.jpg`、`anime-bg4.jpg`、`anime-bg5.jpg`），选择存 `localStorage` 的 `lq_console_bg`。
- 内容区 `#view` 限宽 880 以保证右侧插画露出。


## v2.12.1 — 2026-12-23

- **用户端背景重做**：登录页右侧整幅动漫插画（绿发少女，融入纸面网点纹理，左侧文案区保持可读）；控制台顶部欢迎横幅用插画、整页加淡彩动漫背景 + 侧栏 Q 版贴纸。
- 引入手写感中文标题字体 **ZCOOL KuaiLe**（自托管 ttf，`/assets/ZCOOLKuaiLe-Regular.ttf`）用于品牌/大标题/导航。
- 插画来源：nekos.best 公共 API（Pixiv 画师：音彗こめと、白滝SEAICE、Ryuka 等），页脚已加署名；仅做站点装饰。
- 其它：`/assets/anime-hero.jpg`、`anime-banner.jpg`、`anime-chibi.jpg`、`anime-room.jpg` 静态资源内嵌进 playd。


## v2.12.0 — 2026-12-23

**用户端（<用户端域名>）二次元可爱风大改版**
- 全新翠绿+樱粉配色、圆角卡片、装饰贴纸、表情图标、**鼠标拖尾**（爱心/星星粒子）。
- 左侧栏新增 **📶 流量检测**：今日上行 / 今日下行 / 今日合计 / 在线映射 / 当前连接 + 进度条，4 秒自动刷新（数据来自 frps 管理 API `/api/proxy/*` 的 todayTrafficIn/Out）。
- 新增 **🎵 摸鱼电台**：全网搜歌（vkeys 网易云接口，经 playd 代理）→ 在线播放（底部迷你播放条）。
- 新增 **📺 追番 / B 站**：B 站视频搜索 / 热门，点击站内 iframe 播放，支持粘贴 BV 号直链。
- 新接口：`/api/user/traffic`、`/api/user/music/search`、`/api/user/music/url`、`/api/user/bili/search`、`/api/user/bili/popular`；新 env `PLAY_FRP_ADMIN_URL/USER/PASS`（读 frps 管理 API）。
- 概览页增加「今日流量」卡片与摸鱼入口；导航全部带 emoji。


## v2.11.0 — 2026-12-23

**架构调整：`<面板域名>` = 管理员后台；`<用户端域名>` = 用户端（翠绿新界面）**

- **用户端（<用户端域名>）全新网页**：公开首页（登录/注册：邮箱+密码+邮箱验证码+**邀请码可选**，由 `PLAY_INVITE_CODE` 控制）→ 登录后进入用户工作台：
  - **我的 FRP 隧道**：每用户最多 2 个主隧道、每隧道最多 10 条映射；支持 HTTP 子域名（`xxx.<根域>`）/ TCP / UDP（远程端口 20000–29999 自动分配或手填）→ 生成 **frpc.toml** 一键复制（token/服务端自动填好）；删除映射/隧道；配额校验与冲突检查。
  - **游戏房间**：我的房间（房间码/成员/离开/关闭）、创建房间、房间码加入、好友列表、客户端下载入口。
  - **个人资料**：头像上传（png/jpg/webp ≤512KB，`/avatars/<uid>.<ext>`）、昵称、简介（≤100 字）。
  - **概览**：我的隧道数/映射数/好友/当前房间 + 快速入口。
- **数据隔离**：`frp_tunnels`/`frp_rules` 按 `user_id` 归属，每人只看到自己的；管理端原有隧道（ubuntu）不动（管理员专属）。
- 主面板 `<面板域名>` 回到**纯管理员后台**：移除「玩家门户」导航；`<用户端域名>/` 不再跳主面板。
- 用户 HTTP 子域名接入 Caddy on-demand TLS：`lanqiao /api/tls/ask` 现会再问 playd `/api/internal/tls-ask`（仅本机）→ 用户建的 HTTP 域名可正常签发证书/反代到 frps 18080。
- playd 新环境变量：`PLAY_FRP_TOKEN`、`PLAY_FRP_SERVER_ADDR`、`PLAY_FRP_SERVER_PORT`、`PLAY_FRP_ROOT_DOMAIN`、`PLAY_FRP_NODE_NAME`、`PLAY_PANEL_INTERNAL_URL`、`PLAY_INVITE_CODE`。
- 尚未做（下一阶段）：后台全量用户/流量/隧道审计视图、多节点管理界面与节点切换/迁移（当前单节点「主节点」）。


## v2.10.0 — 2026-12-23

- **把 <面板域名> 和 <用户端域名> 合成一个平台（功能分开）**：
  - 统一入口 `https://<面板域名>`：左侧导航 → 总览 / 隧道 / 动态（**FRP 内网穿透：隧道+端口映射**）｜**玩家门户**（新）/ 联机管理（**游戏联机**）｜设置。
  - 新增 **玩家门户页 `/play`**（React）：下载 Windows 客户端（→ `<用户端域名>/download`）、最新客户端版本/大小（HEAD 取 exe 实际大小）、联机服务状态、三步联机教程、快速入口（联机管理 / 服务状态 / 隧道）。
  - `https://<用户端域名>/` 根路径在配置了 `PLAY_PANEL_URL` 时 **302 → `<主面板>/play`**；`<用户端域名>` 继续作为联机 API / WebSocket(`/ws`,`/relay`) / 客户端下载 的端点（客户端仍连它，客户端只负责游戏联机；FRP 映射在面板里管）。
  - 文档/README 同步；`install-play.sh` 部署时若配置了 `PLAY_PANEL_URL`，门户自动并入主面板。
- 注意：`PLAY_ADMIN_PATH`（独立管理页）仍保留作备用；联机管理主入口仍在主面板「联机管理」。


## v2.9.10 — 2026-12-23

- **修复重跑 install-play.sh 把更新库/门户版本“退级”的问题**：脚本里的 `CLIENT_VERSION` 之前写死 `v0.1.5`，重跑时会用旧版本号再上传一个 v0.1.5 zip，导致 `latest` 变成 v0.1.5、门户显示旧版本。
  现在 `CLIENT_VERSION` 默认取服务端更新库里已有的最新版本（没有则 v0.1.6），不会再上传旧版本；已清理 mht 上多出来的 v0.1.5 记录与文件。
- 重跑脚本时：非默认域名且 `client/LanqiaoPlay.exe` 已有定制 exe 时不再覆盖它；只在 `updates/LanqiaoPlay.exe` 不存在时才提示“/download 给 zip”。
- 注意：重跑脚本时如果重新输入了管理密码，会按新输入的设置（mht 现为运行脚本时输入的密码）。


## v2.9.9 — 2026-12-23

- **修复 v2.9.7 Release 漏传 `playd-linux-amd64`**：`releases/latest/download/playd-linux-amd64` 之前 404 → 一键安装脚本下载服务端失败（“服务端不见了”）。
  现已把 `playd-linux-amd64`（当前构建，10,424,504 B）补传到 v2.9.7 Release，`latest/download/playd-linux-amd64` 200 正常。
- `install-play.sh` 增加兜底：latest 缺 playd 资产时自动从固定版本 `v2.9.4`（含 playd 资产）下载，再不行才源码构建；
  以后发版记得把 `playd-linux-amd64` 一起上传。


## v2.9.8 — 2026-12-23

- **修复没装主面板的部署（如 mht.<根域名>）门户上管理入口点不开的问题**：门户快速入口在 `PLAY_PANEL_URL` 为空、但配置了 `PLAY_ADMIN_PATH`（独立管理页）时，
  原先显示损坏的「管理后台（岚桥主面板）」(href 空) 和 `/play-admin`(404) 两个链接 → 现在只显示 **「管理后台（独立管理页）」→ `https://<域名><PLAY_ADMIN_PATH>`**，页脚也指向它。
  有主面板的部署（<用户端域名> → <面板域名>）保持不变。
- 门户「最新版本 · 单文件 exe · 大小」改用 `updates/LanqiaoPlay.exe` 实际大小（之前显示的是更新 zip 的大小）。


## v2.9.7 — 2026-12-23

- **客户端 v0.1.6：登录页「切换服务器」+ 自动检测**
  - 登录卡片下方显示当前服务器 + 「切换服务器」按钮；弹窗内填地址（可省略 https://）→ 输入 600ms 防抖自动检测：`GET {地址}/api/health` 校验 `lanqiao-play` 服务端并显示最新客户端版本；通过后「保存并使用」，支持「恢复默认」。
  - 保存到 `%LOCALAPPDATA%\lanqiao-play-client\server.txt`（优先级：`--server` > `LQ_PLAY_SERVER` > 客户端设置 > exe 同目录 `server.txt` > 默认）；切换后退出当前登录、用新服务器账号登录；`ApiClient` 改为动态读取 `ServerConfig.Base`，无需重启。
  - 换服务器/换域名不用再手动编辑 `server.txt` 或重新编译。
- 文档：`docs/PLAY.md` 客户端章节补充切换服务器说明；README 同步。


## v2.9.6 — 2026-12-23

- **一键安装脚本适配「80 端口被 nginx/宝塔占用」的服务器**：检测到 80 由 nginx 监听时不再使用 Caddy（会 `bind: address already in use` 起不来），
  自动切换为 **nginx 反代 + certbot（webroot）**：写 vhost 到宝塔目录 `/www/server/panel/vhost/nginx/<域名>.conf`（或 `/etc/nginx/conf.d/`），
  certbot 申请 Let's Encrypt 证书并加 443 SSL，reload nginx；同时停用/禁用之前失败的 caddy。不再需要用户手动停 nginx/宝塔。
- 文档：`docs/PLAY.md` 一键安装说明补充该分支。


## v2.9.5 — 2026-12-23

- **开源协议改为 Apache License 2.0**：可自由使用、修改、分发（**含商业用途**），需保留版权与许可声明、修改文件注明改动（详见 [LICENSE](LICENSE) 第 4 条）。
  - `LICENSE` 替换为 Apache-2.0 全文（附版权行 `Copyright 2026 Q-zhiai`）；新增 [NOTICE](NOTICE)（第三方组件声明）。
  - README / docs 中关于许可证的说明同步更新；此前提交中的许可证文本仅作为历史记录。


## v2.9.4 — 2026-12-23

- **新增一键安装脚本 `install-play.sh`**：新服务器上 `curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install-play.sh | sudo bash`
  - 逐项提示：联机域名、ACME 邮箱、公网 IP（自动探测，可改）、管理密码（可自动生成/沿用）、SMTP（可选，QQ/163 授权码）、独立管理页隐藏路径；
  - 自动完成：依赖安装 → 下载 playd（GitHub Release 资产，支持 ghproxy 镜像/源码构建兜底）→ 创建 lanqiao 用户与目录 → 写 `/etc/lanqiao-play/play.env` → systemd 服务 → Caddy 站点块追加 + 自动 HTTPS → 下载客户端 exe 并写好 `server.txt`（指向本机域名）+ 打包 zip → 上传更新库 → 若装了岚桥主面板则自动加 `LQ_PLAY_ADMIN_*` 接入「联机管理」→ 健康检查 + 汇总输出；
  - 幂等：重复运行会沿用已有密码/SMTP/路径等配置，不会重复追加 Caddy 站点块或重复上传更新；
  - 支持 `--domain --email --ip --admin-password --admin-path --port --yes --skip-caddy --skip-panel` 与同名环境变量（非交互/自动化）。
- Release 资产新增 `playd-linux-amd64`（供脚本一键下载）。
- 文档：`docs/PLAY.md` 顶部新增「一键安装（推荐）」；README 增加一行安装命令。


## v2.9.3 — 2026-12-23

- **客户端服务端地址可自定义**（v0.1.5）：新增 `ServerConfig` —— 优先级 `--server <url>` > 环境变量 `LQ_PLAY_SERVER` > exe 同目录 `server.txt` > 内置默认 `https://<用户端域名>`；
  HTTP / `/ws` / `/relay` / 更新检查统一走该地址。换服务器或换域名只需在 exe 旁放 `server.txt`，不用重新编译。
- 文档：`docs/PLAY.md` 新增「换服务器 / 换自己的域名部署」完整步骤（服务端 env、DNS/Caddy、主面板接入、客户端指向、数据迁移与发布）。


## v2.9.2 — 2026-12-23

- **网站一键下载单文件 exe**：`https://<用户端域名>/` 的「下载 Windows 客户端」现在直接下载 **`LanqiaoPlay.exe`**（170 KB，`Content-Disposition: attachment`），不用再解压 zip。
  - playd 新增 `GET /download`：有 `updates/LanqiaoPlay.exe` 就直接发 exe，否则 302 到最新更新包；门户下载按钮改指向 `/download`。
  - 客户端 v0.1.4：**单文件 exe**（图标内嵌资源、去掉 exe.config 与 assets 目录）；自动更新同时支持 zip（解压替换）与 exe（覆盖重启）两种包。
  - 更新库仍保留 zip `LanqiaoPlay-Windows-x64-v0.1.4.zip` 供已装用户自动更新；GitHub Release 资产直接提供 `LanqiaoPlay.exe`。
- 门户文案改为「下载 LanqiaoPlay.exe（单文件，不用解压）」。


## v2.9.1 — 2026-12-23

- **客户端 v0.1.3：外观重做 + 高分屏清晰**
  - 自绘圆角 UI：圆角卡片 / 圆角按钮（悬停/按下状态）/ 圆角输入框 / 圆点状态，抗锯齿绘制；青柠 + 森绿品牌色（更像原先的网页版，但仍是纯 WinForms 原生，无 WebView2）。
  - **DPI 感知**：按窗口实际 DPI（如 150%）缩放布局并渲染高清字体 —— 修复上一版文字发糊；窗口按工作区自适应居中。
  - 稳定性：好友/成员列表重建时释放旧控件，避免 GDI/内存持续增长（实测 2 分钟 60.9→62.4 MB、GDI 句柄 96 稳定）。
  - 体积：整包 ~180 KB，zip 117 KB；内存约 60 MB（< 70 MB）。
- 更新库仅保留 v0.1.3。


## v2.9.0 — 2026-12-23

- **许可证变更**：自 2026-12-23 起采用 [岚桥 LANQIAO 非商业许可协议 1.0](LICENSE)——个人/非商业使用、免费分发无需同意；**商业使用（出售、收费服务、公司经营等）必须事先取得作者书面同意**。此前已发布版本仍按其发布时的 MIT 授权。
- **客户端 v0.1.2：纯原生 WinForms（去掉 WebView2）**：
  - 界面/API/在线状态 WS/中转/更新全部 C# 原生实现，不再依赖 WebView2 运行时；整包约 250 KB（zip ~120 KB），常驻内存约 40 MB（之前 WebView2 版会拉起 6 个 msedgewebview2 进程，合计 100–390 MB）。
  - 原生登录/注册、好友（申请/同意/删除/在线状态）、房间（建房/加房/成员/踢人/解散）、房主/成员中转、检查更新+下载替换。
  - 窗口自适应小屏（DPI 虚拟化下贴左上角 1100×680）。
- `https://play.<域名>/` 导航页新增 **GitHub / 加速镜像下载**入口（`PLAY_GITHUB_MIRROR_URL` 可配，默认 GitHub Releases）。
- 仓库：`apps/play-client/` 移除 WebView2 与 renderer 文件，只保留 C# 源码 + 图标。


## v2.8.0 — 2026-12-23

- **Windows 客户端重写为原生窗口**（`apps/play-client`：.NET Framework 4.8 WinForms + WebView2）：整包 **1.3 MB**（zip 约 0.5 MB），
  告别 Electron 的 ~324 MB；解压后双击 `LanqiaoPlay.exe` 即用（无需安装/管理员权限）。界面复用原 HTML/CSS/JS；功能不变
  （邮箱注册/登录、好友、房间、服务端中转、自动更新）。旧 Electron v0.1.0 用户点「立即更新」即可自动替换为 v0.1.1。
- 服务端：房主中转上线时向已在房间的成员广播 `host_ready`（成员先连时不再一直显示“房主的中转还没开”）。
- 主面板 `/api/play-admin/*` 代理每次重新向 playd 登录取 token（修复 playd 重启后上传/推送 401）。
- 更新库：v0.1.1（0.5 MB）为最新，旧 Electron 包（130 MB）已移除。


## v2.7.1 — 2026-12-23

- 联机服务端主页（`https://play.<域名>/`）改为**导航门户**：客户端下载（自动取最新版本）、三步联机说明、快速入口（管理后台 / 联机管理 / 状态）。
- **隐藏/可自定义管理路径**：`/admin` 默认 404；`PLAY_ADMIN_PATH` 可设隐藏路径启用独立管理页（线上 `/lq-console-7f3a9c` 作备用）；
  `PLAY_PANEL_URL` 控制门户上的主面板链接。联机管理主入口仍是主面板 `frp.<域名>` → 「联机管理」。
- 文档：`docs/PLAY.md` 补「服务端主页」与环境变量说明。


## v2.7.0 — 2026-12-23

- **联机管理并入主面板**：`<面板域名>` 左侧导航新增「联机管理」（`/play-admin`）——用户与用量、房间、客户端更新上传/推送都在主面板里完成，
  无需再单独登录 `play.<域名>/admin`（该页保留为备用）。
  - 主面板后端新增代理 `/api/play-admin/*` → playd `/api/admin/*`（主面板服务端登录 playd 取 admin token 并缓存，浏览器无感；未登录主面板 401）。
  - 新增 env：`LQ_PLAY_ADMIN_URL`、`LQ_PLAY_ADMIN_PASSWORD`（`deploy/install.sh` 重写 env 时会保留旧值）。
  - 新前端页面 `frontend/src/pages/PlayAdminPage.tsx`（概览 7 项指标 + 用户/房间/更新三个页签，支持搜索、封禁、关房、上传 zip、推送）。
- 文档：`docs/PLAY.md` 更新管理入口说明。


## v2.6.1 — 2026-12-23

- 岚桥联机：**用量/连接统计**——新增 `usage` 表（`connections` 联机连接次数、`connections_served` 房主被连次数、`bytes_up/bytes_down/bytes_served` 流量、`last_seen`）；
  relay 流在开启/关闭时记账（按流结束累计流量，重启不丢）。
- Web 管理端：概览新增「累计联机连接」「累计中转流量」；用户表新增「连接 / 中转流量 / 建房 / 最后活跃」列。
- 新增服务端速查脚本 `scripts/play-stats.sh`（服务器上安装为 `/usr/local/bin/lq-play-stats`，支持 `all|users|rooms|usage`）。
- 文档：[docs/PLAY.md](docs/PLAY.md) 增加「在哪看注册用户、用量、联机连接」。


## v2.6.0 — 2026-12-22

- **新增「岚桥联机 LANQIAO PLAY」**（独立服务 `cmd/playd` + Windows 客户端 `apps/play-client` + 内嵌 Web 管理端 `/admin`）：
  - 账号：邮箱注册/登录（bcrypt + 30 天会话）、可选 SMTP 邮箱验证码；好友码/邮箱加好友、申请与同意、在线状态；
  - 房间：6 位房间码建房/进房/离房/关房/踢人；房主与成员各一条 WebSocket 到 `wss://play.<域名>/relay`，服务端按流 ID 复用转发（房主 → 本机 Minecraft 端口，成员 → `127.0.0.1:<本地端口>`）；
  - 更新：管理员在 `/admin` 上传客户端 zip（记录 version/sha256/notes）并「推送给在线客户端」；客户端经 `/ws` 收到 `update` 事件或启动时 `GET /api/client/update/latest` 自动提示，一键下载校验后替换重启；
  - 部署：`<用户端域名>` A 记录（Cloudflare）+ Caddy 独立站点反代 `127.0.0.1:18090`（`deploy/Caddyfile.tmpl` 已含）；`lanqiao-play.service`（User=lanqiao，MemoryMax 160M）；
  - 首个 Windows 客户端 v0.1.0（`LanqiaoPlay-Windows-x64-v0.1.0.zip`，约 130 MB）已上传到服务端更新库。
- 文档：新增 [docs/PLAY.md](docs/PLAY.md)。


## v2.5.1 — 2026-12-22

- 迁移包自动携带 Cloudflare 凭据：把 `CF_API_TOKEN` / `CF_ZONE` 写入 `/opt/lanqiao/data/cloudflare.env`（0600 lanqiao）后，
  `GET /api/migration/export` 会把它打进 `cloudflare.env`；新机 `install.sh --bundle <包>` 自动用其切换 DNS
  （`--cf-token` 仍可覆盖）。`migrate-dns.sh` 也支持 `CF_API_TOKEN` / `CF_ZONE` 环境变量。
- 文档更新；v2.5.0 起 `public_host` 已是域名 `frp.example.com`。


## v2.5.0 — 2026-12-22

- **一键迁移**：设置页新增「迁移与备份 → 下载迁移包」（`GET /api/migration/export`：SQLite 一致性快照 + `secrets.env` + 域名/入口 manifest）；
  新机 `install.sh --bundle <包>`（→ `deploy/migrate-import.sh`）一键恢复全部数据并沿用旧密钥；`--cf-token` 时
  `deploy/migrate-dns.sh` 自动把 Cloudflare 中指向旧 IP 的 A 记录切到新机 IP；新机按旧域名自动重签 HTTPS 证书。
- **接入地址域名化**：`public_host` 由 IP 改为 `frp.example.com`（`LQ_PUBLIC_HOST` / settings），frpc `serverAddr` 随之用域名——
  迁移时只需切 DNS，客户端即可自动重连。
- **客户端升级为 0.72.1 自动同步版**：Ubuntu 节点换装 `/usr/local/bin/frpc-lanqiao` + `/etc/lanqiao-client/frpc.toml` +
  `lanqiao-frpc.service` / `lanqiao-frpc-sync.timer`（20s 同步），旧 0.52.3 frpc 已停用；面板改映射自动生效。
- 迁移文档：README「迁移到新服务器（一键迁移）」、`docs/DEPLOY.md` 第 8 节。


## v2.3.4 — 2026-12-22

- 修复：Windows 上打包的发布包在 tar 里没有可执行位，一键安装在预检时误报「缺少控制面二进制」。
  `deploy/install.sh` 与根目录 `install.sh` 现在会在解压后统一补上 `chmod +x`
  （`bin/*`、`deploy/*.sh`），Linux 直接解压手动安装也受影响已一并修复。

## v2.3.3 — 2026-12-22

- 仓库发布到 GitHub：<https://github.com/Q-zhiai/lanqiao-FRP>；
  `install.sh` 的 `LANQIAO_DEFAULT_REPO` 指向该仓库，README / DEPLOY 的一键安装地址同步更新。

## v2.3.2 — 2026-12-22

- **弹性公网 IP（EIP）/ NAT 云服务器识别**：`deploy/install.sh` 自动探测公网地址时优先读取阿里云元数据 `eipv4`，
  其次外网回显，最后网卡地址；若只拿到私网 IP（EIP/NAT 典型情况），交互模式提示输入、非交互模式明确报错，
  不再把内网 IP 误当公网地址。可用 `--public-host <EIP>` 显式指定。
- README 增加 EIP / 更换公网 IP 的 FAQ。

## v2.3.1 — 2026-12-22

- 清理仓库中的个人环境信息（域名/IP/本地路径全部替换为示例或改为自动探测），补充 README 与各文档；
- 验证干净仓库可从零 `npm ci && npm run build` 并打包发布 `lanqiao-linux-amd64.tar.gz`；
- 用根目录 `install.sh`（`--release-file` 指向本地发布包）在本机生产环境复跑一键安装，确认幂等、配置与 HTTPS 不受影响。

## v2.3.0 — 2026-12-22

- **游戏联机预设**：添加映射抽屉新增「游戏预设」下拉（Minecraft Java / 基岩版、Palworld、Terraria、Valheim、CS2、Rust、
  Factorio、7 Days to Die、DST、Garry's Mod、ARK），一键填好协议、本地端口、远程端口、名称与访问域名。
- **代码整理 / 开源准备**：仓库只保留源码与文档；开发产物（构建包、截图、测试工具）移出仓库并加入 `.gitignore`。
- **一键安装**：新增根目录 `install.sh`（`curl … | sudo bash`），自动获取 GitHub Release 包、探测公网 IP、
  可选配置域名与自动 HTTPS；`deploy/install.sh` 支持自动探测公网 IP、保留已有域名配置。
- **HTTPS 安装更稳**：`setup-https.sh` 增加 Caddy 二进制安装兜底与 systemd 单元生成；80 空闲时自动追加 HTTP→HTTPS 跳转。
- **开源默认值**：默认域名改为占位（`frp.example.com`），去除了个人服务器相关硬编码；`scripts/build.*` 额外输出稳定命名的
  `lanqiao-linux-amd64.tar.gz` 供一键安装使用。
- 文档重写：README、docs/DEPLOY.md、docs/OPERATIONS.md、docs/GAME-SERVERS.md、docs/ARCHITECTURE.md。

## v2.2.0 — 2026-12-22

- **TCP / UDP 可选访问域名**：给端口映射配一个友好的 `域名:远程端口` 地址（仅显示/访问地址用，流量仍按远程端口转发，
  不写入 frpc 配置、不参与 TLS 证书签发）。

## v2.1.1 — 2026-12-22

- **静态资源缓存策略**：`index.html` 改为 `no-cache, must-revalidate`，哈希资产 `immutable` 长缓存。

## v2.1.0 — 2026-12-22

- **根域名快捷选择**：设置里维护「可选根域名」（`root_domains`）；添加映射时输入名字 + 选择根域名即可拼出完整域名，
  仍可切换为自定义完整域名输入；编辑时自动拆分。

## v2.0.4 — 2026-12-22

- 放开了 `www` 等常见子域保留词（仅保留 `frp` 等平台占位名）；`www.example.com` 等可以正常配置。

## v2.0.x — 2026-12-22

- 域名 + 自动 HTTPS 上线：Caddy 统一 `:443` on-demand TLS（Let's Encrypt，TLS-ALPN-01）；
  `/api/tls/ask` 支持面板域名与自定义域名白名单；HTTP→HTTPS 跳转；修复 `subDomainHost` 被重装重置的问题；
  新增 `/api/nodes/{id}/access`（v1 语义，后由主隧道 `/access` 取代）。
- 控制面 `-reset-password` 命令行密码重置。
- 活动日志中文动作映射、相对时间修正、token 预览默认隐藏。

## v2.0.0 — 2026-12-22

- **模型重构：主隧道（一台服务器）+ 多条端口映射（规则）**；HTTP 支持自定义域名与平台子域，TCP/UDP 保留远程端口。
- 主隧道专属 `frpc.toml`、专属 `agent_key`；保存映射即更新配置，客户端 20s 自动同步。
- 旧 v1 数据自动迁移（节点 → 主隧道，隧道 → 映射；id 保持不变，旧 frpc 代理名不变）；旧表改名为 `legacy_*` 保留。
- 移除独立「节点」页；总览指标改为隧道/映射口径。
- **frps / frpc 强制 TLS**：公网明文 frp 登录会被中间设备中断（session shutdown / prelogin 超时），TLS 正常。
- 流量统计改为每 5 秒增量入桶，首见流量即计入。

## v1.1.0 — 2026-12-22

- 新增 `-reset-password` 管理员密码重置命令行。

## v1.0.0 — 2026-12-21

- 首个版本：单管理员登录（bcrypt + 会话 Cookie + 限流 + Origin 校验）、节点/隧道 CRUD、官方 frps v0.72.1 集成、
  agent 一键接入脚本与 20 秒配置同步、实时状态/流量/审计、Caddy 按需 HTTPS 模板、安装/回退/升级脚本。
