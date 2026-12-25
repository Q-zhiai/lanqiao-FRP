# 岚桥 · 手账贴纸风 设计知识库（DESIGN KIT）

> 适用：网页端 `backend/internal/play/userweb`、Windows 客户端 `apps/play-client`、以后的任何界面。
> **风格锁定**：纸白 / 樱粉 / 薄荷的「二次元手账贴纸风」，不换风格。**用户审美第一**——每次动 UI 前先读本文件 + 加载 `ui-design` 技能。
> **插画与主题主风格（2026-12-25 用户钦定）**：以 Pixiv 141383550 / 143203200 / 140551871 为主——柔粉奶白、Q 版软萌兽耳/蝴蝶结少女、低对比高调柔光、细线稿；扩展色 奶粉 `#FFE8F0`、浅樱 `#FFC9DE`、奶白 `#FFF8F2`、紫影 `#D9C8F5`、樱叶绿 `#CDE8B5`、蜜糖金 `#F6C97B`。找插画用 `pixiv` 插件，详见 `references.md` 第 0 节。

## 1. 设计主张（三句话）

- 给谁用：喜欢二次元、爱可爱的年轻玩家；帮他挂隧道、听歌、追番时心情变好。
- 最值得记住的画面：左下角圆圆的 Q 版头像（会渐变轮换照片）＋ 粉格和纸胶带贴着的纸卡。
- 配色与材质来源：纸白方格手账纸 `#FFFDF7`、樱粉 `#FF8FB8 / #FF76A8`、薄荷 `#2FD39A / #0B7A56`、便签黄 `#F3CF85`；手绘粗描边、纸胶带、拍立得、贴纸白边、柔和投影。

## 2. 设计令牌（Tokens）

| 角色 | 色值 | 用途 |
|---|---|---|
| 纸白 Paper | `#FFFDF7` | 页面底、卡片底 |
| 深字 Ink | `#4A3F45` | 标题 / 正文主色 |
| 浅字 Muted | `#8C766A / #9C8779` | 说明文字 |
| 樱粉 Pink | `#FF8FB8` | 主按钮渐变亮端、导航选中、强调点 |
| 粉深 PinkDeep | `#FF76A8` | 主按钮暗端、描边、品牌星 |
| 柔粉 Soft | `#FFE3EF / #FFD3E3` | 「发送验证码」、次按钮底、tape |
| 薄荷 Mint | `#2FD39A` | 运行中、成功、聚焦描边、音符徽章 |
| 薄荷深 MintDeep | `#0B7A56` | 绿色文字、过桥小云描边 |
| 线粉 LinePink | `#F5C9DC / #FFB6D1` | 卡片描边、输入框描边 |
| 便签黄 Yellow | `#F3CF85` | 提醒 / 提示胶囊 |

圆角：小标签 8–12、输入框 16、主按钮 16–22、卡片 16、登录拍立得大卡 30、弹窗 26、窗口 24。
描边：卡片 1.5–2px 粉线；需要强调的手绘件用 2–2.5px 深色或粉线。
阴影：柔和色影（如 `rgba(247,96,154,.18~.25)`），按钮可用硬阴影 `(0,4)`；**不用**玻璃拟态 / 紫蓝霓虹 / 深色科技风。

## 3. 品牌与角色素材库

| 名称 | 形态 | 用途 | 出处 |
|---|---|---|---|
| 过桥小云 Logo | 薄荷拱桥 + 白云（小眼睛、腮红、呆毛）+ 四角粉星 | 标题栏 40px、登录卡 56px、弹窗 44px、App 图标 `app.ico`（256 多尺寸粉渐变圆角方底） | 矢量路径在 `HandbookTheme.DrawLogo`、`app.ico` |
| 幽幽 ONPU | 八分音符幽灵：圆头收成符杆、卷符尾、薄荷耳机、粉星 | 登录背景点缀 / 历史版左下音乐伙伴 | `HandbookTheme.DrawOnpu`（可保留作贴纸） |
| 二次元头像球 | `anime-chibi2.jpg` 圆形裁切 + 白环粉圈 + 薄荷音符徽章 | 客户端左下音乐按钮；网页端 `#musicBall`（三张照片 `anime-chibi2 → anime-chibi → anime-hero` 每 5.2s 淡入淡出轮换、绕圈虚线环、播放跳动） | `userweb/index.html`、`userweb/assets/style.css`、`user.js` 末尾轮播脚本 |
| 背景人物 | `anime-hero.jpg`（右）、`anime-room.jpg`（左） | 登录/主界面背景，左/右锚定按比例；主界面不透明度左右约 .52 / .84 | `userweb/assets/` |
| 插画主方向参考 | Pixiv 141383550（ひい奈ましろ）/ 143203200（花咲ちゆ）/ 140551871（みけもち） | 以后新增插画/背景/主题装饰选图标准：柔粉奶白 Q 版兽耳少女 | 仅作风格参考（版权归画师），详见 `references.md` |
| 像素贴纸 | `anime-chibi.jpg`（拍立得）、`anime-chibi2.jpg`（圆头像/拍立得） | 登录卡右上叠贴组、侧栏拍立得、客户端弹窗不花 | 同上 |
| 字体 | ZCOOL KuaiLe（站酷快乐体，内嵌）、Microsoft YaHei UI、Consolas | 标题 / 正文 / 日志数字 | `userweb/assets/ZCOOLKuaiLe-Regular.ttf` |

## 4. 招牌组件规范

- **标题栏**：Logo + 「岚桥」站酷快乐体 + 副标；右侧「已与网页版自动登录」胶囊；窗口三键固定尺寸 36×32 锚定真实右上角（设备像素，不随画布缩放）。
- **导航**：粉描边圆角胶囊；选中 → 樱粉实心 + 白字 + 浅色图标圆；hover → 加深/放大 1.02。
- **统计便签卡**：白底粉线圆角 16 + 柔粉影 + 右上粉点；标签小字 + 大号站酷数字。
- **车票隧道卡**：白底粉线圆角 16；左侧状态点（运行=薄荷、停止=灰）；映射 chip 白底 + 类型色块（HTTP=薄荷，TCP/UDP=蓝紫）；右侧主按钮（启动=薄荷、停止=粉）+「＋ 添加映射 / 删除隧道」。
- **弹窗 `HbInputDialog`**：无边框圆角 26、粉描边、顶部粉格胶带、Logo+标题+副标、圆角输入框（聚焦薄荷 2.2px 描边）、粉渐变主按钮、软粉/白底次按钮、底部提示胶囊；拖标题移动、Enter 确认、Esc 取消。全部原生弹窗共用。
- **贴纸语法**：统一「白边 + 和纸胶带」；贴纸离可点控件 ≥24px、离播放条 ≥16px，不压文字/按钮（DOM/绘制检测 0 重叠）。

## 5. 动效规范（Motion）

| 场景 | 动效 | 参数 |
|---|---|---|
| 客户端页面切换 | 新页面从右侧（前进）/左侧（后退）**滑入** + 淡粉小星点拖尾 | 260ms，ease-out-cubic，位移 48px，动画期间定时器切到 16ms（约 60fps），静止后回 50ms |
| 登录背景 | 花瓣/光点缓缓飘落旋转、Logo 旁圆点闪烁 | ~2s 循环 |
| 按钮 / 标签 hover | 更亮渐变 + 下沉/浮起 + 手型 | 150–220ms |
| 音乐伙伴（网页头像球） | 照片渐变轮换 | 5.2s/张，opacity 1.4s ease，缓慢放大 7s；外圈虚线 10s 转一圈；播放时上下跳动 1.1s + 薄荷声波光晕 |
| 音乐伙伴（客户端头像） | 播放时上下跳动 ±3px、粉圈声波扩散、暂停/停止回落 | 20–30fps |
| 拖拽 / 缩放窗口 | **暂停全部动画重绘与布局重算**，松手后一次性恢复 | `WM_ENTERSIZEMOVE / WM_EXITSIZEMOVE` |
| 微信性 | 动效要「轻、软、弹」；避免生硬瞬切；`prefers-reduced-motion` 时关闭 | — |

## 6. 文案与词库

详见 `docs/design/lexicon.md`（贴纸短语、按钮动词、空状态、错误提示语气、二次元拟声/问候）。

## 7. 性能红线（血泪教训）

- 主界面背景缓存为位图整张 blit；不在每帧重算 ColorMatrix 缩放/渐变/2000 点阵。
- 拖拽期间不 Invalidate、不重建 Region/布局；字体必须缓存（勿每帧 `new Font`）。
- GDI+ 图片流读完即克隆 `new Bitmap(tmp)`；`PrivateFontCollection` 静态保活并用 `FontFamily` 对象创建字体（按名字会找不到）。
- `g.ResetTransform()` 会抹掉外层缩放——在局部旋转换形时一律用 `Save()/Restore()`。

## 8. 参考与工具

- 技能：`ui-design`（设计工作台）、`design-taste-frontend`（去 AI 味）、`image-deep-research`（找开源参考图/情绪板）、`find_photos / find_icons`、`design_preset`、`design-board`；知识沉淀用 Mnemon Documents（本文件已登记为项目知识）。
- 网络参考与灵感（2026-12-25 首次搜集）：见 `docs/design/references.md`（Kawaii Aesthetics Wiki、Britannica kawaii culture、UI Lingo「Kawaii / Cute」、Skills UI「Kawaii UI Design」、手紙社/ Creema 手帐印章词）。
- 参考谱系：San-X 角落生物 / 轻松熊（软萌团子）、Sanrio、星之卡比、初音 / Vtuber 直播姬（青绿系）、Hobonichi 手账 / 日系文具贴纸、Pinterest「kawaii junk journal / anime scrapbook UI」、Dribbble「kawaii pastel dashboard」。
- 网络搜索注意：若内建搜索 API 报 401，可在设置 → 模型/网页搜索里更新 key 或改用浏览工具；不因搜索失败降级用户审美要求。
