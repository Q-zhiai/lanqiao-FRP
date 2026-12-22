# 岚桥 LANQIAO · 前端

React 19 + TypeScript + Vite 的单页管理控制台。设计方向：纸感底色 + 墨绿侧栏 + 青柠强调；
Manrope（数字/拉丁）+ JetBrains Mono（地址/端口）+ 中文系统字体；手写 SVG 图表与拓扑，无图表库、无重型 UI 库。
构建产物 `dist/` 由 Go 控制面做静态托管与 SPA fallback。

## 页面

| 路径 | 内容 |
| --- | --- |
| `/login` | 分屏登录：品牌叙事 + 登录表单 |
| `/` | 总览：在线隧道/映射、今日流量、连接数、流量曲线、隧道脉搏、实时拓扑、主机、最近动态 |
| `/tunnels` | 主隧道列表：搜索、新建、配置哈希/同步状态、接入命令、下载配置、改名/轮换/删除 |
| `/tunnels/:id` | 隧道配置：添加/编辑/启停/删除映射（HTTP/TCP/UDP + 游戏预设 + 域名选择）、`frpc.toml` 预览/下载 |
| `/activity` | 审计动态：分类筛选、搜索、自动刷新 |
| `/settings` | 管理员密码、公网入口/域名、可选根域名、客户端下载地址、运行参数摘要 |

## 开发

```bash
npm ci
npm run dev        # 0.0.0.0:5173，/api 代理到 http://127.0.0.1:8088
npm run build      # tsc --noEmit && vite build → dist/
npm run preview    # 预览构建产物
```

后端默认监听 `127.0.0.1:8088`（见 `../backend/README.md`）。`npm run dev` 与后端联调时，后端若未设置 `LQ_DOMAIN`/`LQ_PUBLIC_HOST`，
前端回退显示 `example.com` 等占位值，属正常。

## 结构

```
src/
├─ App.tsx / main.tsx          路由与入口
├─ pages/                      LoginPage、OverviewPage、TunnelsPage、TunnelDetailPage、ActivityPage、SettingsPage
├─ components/                 AppShell、RuleDrawer（映射表单 + 游戏预设）、TunnelModals、TrafficChart、TopologyGraph、ui
├─ context/                    AuthContext、ToastContext
├─ hooks/useApiData.ts         轮询 + 可见性暂停
├─ lib/                        api 客户端、domain 工具（根域名拼接/预览/端口挑选）、format 工具
└─ styles*.css                 设计系统、页面样式、响应式（1440 / 390）
```

设计令牌（颜色/字体/边线）在 `src/styles.css` 顶部的 CSS 变量里；`styles-v2.css` 放主隧道/映射/根域名/游戏预设相关样式。
