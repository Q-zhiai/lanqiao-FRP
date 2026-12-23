package play

import (
	"fmt"
	"html"
	"os"
	"path/filepath"
	"strings"
)

// 服务端主页（play.<域名>/）—— 一个整洁的导航页：
// 下载客户端 / 联机步骤 / 管理后台入口 / 服务状态。后台管理已并入岚桥主面板（frp.<域名>），
// 这里的「管理员入口」只指向主面板，不再提供显眼的 /admin 页面（可用 PLAY_ADMIN_PATH 自定一个隐蔽路径）。
const portalHTML = `<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width, initial-scale=1" />
<title>岚桥联机 LANQIAO PLAY</title>
<style>
  :root { --forest:#0f211b; --forest2:#17362c; --green:#1f6f54; --lime:#c6f16d; --paper:#f3f1ea; --card:#fbfaf6; --ink:#14231d; --muted:#65736b; --line:rgba(20,35,29,.12); }
  * { box-sizing:border-box; }
  body { margin:0; background:var(--paper); color:var(--ink); font-family:"Microsoft YaHei","Segoe UI",system-ui,sans-serif; }
  a { color:inherit; }
  .hero { background:radial-gradient(900px 420px at 78% 10%, rgba(198,241,109,.16), transparent 62%), var(--forest); color:#eef4ef; padding:34px 22px 54px; position:relative; overflow:hidden; }
  .wrap { max-width:940px; margin:0 auto; }
  .brand { display:flex; align-items:center; gap:11px; }
  .brand-mark { width:38px; height:38px; border-radius:11px; background:var(--lime); color:var(--forest); display:grid; place-items:center; font-weight:800; font-size:20px; }
  .brand-name { font-size:19px; font-weight:700; letter-spacing:1px; }
  .brand-name small { display:block; font-size:9px; letter-spacing:2.4px; font-weight:500; opacity:.55; margin-top:2px; }
  .hero h1 { font-size:40px; line-height:1.3; margin:46px 0 14px; letter-spacing:1px; }
  .hero p { color:rgba(238,244,239,.78); line-height:1.85; font-size:13.5px; max-width:560px; margin:0; }
  .cta { display:flex; flex-wrap:wrap; gap:10px; margin-top:24px; }
  .btn { display:inline-flex; align-items:center; gap:8px; border-radius:10px; padding:11px 18px; font-size:13.5px; text-decoration:none; border:1px solid transparent; cursor:pointer; }
  .btn.primary { background:var(--lime); color:#12251d; font-weight:700; }
  .btn.primary:hover { background:#d6f88c; }
  .btn.ghost { border-color:rgba(255,255,255,.24); color:#eef4ef; }
  .btn.ghost:hover { background:rgba(255,255,255,.08); }
  .btn.small { padding:7px 12px; font-size:12px; }
  .ver { font-size:11.5px; color:rgba(238,244,239,.55); margin-top:10px; }
  .main { max-width:940px; margin:-26px auto 0; padding:0 22px 46px; position:relative; }
  .grid { display:grid; grid-template-columns:1.05fr .95fr; gap:14px; }
  .card { background:var(--card); border:1px solid var(--line); border-radius:16px; padding:18px 20px; box-shadow:0 18px 40px rgba(20,35,29,.05); }
  .card h2 { font-size:15px; margin:0 0 10px; display:flex; align-items:center; gap:8px; }
  .num { display:inline-grid; place-items:center; width:20px; height:20px; border-radius:50%; background:var(--green); color:#fff; font-size:11.5px; font-weight:700; flex:0 0 auto; }
  .card p, .card li { font-size:12.5px; line-height:1.9; color:var(--muted); }
  .card p { margin:0 0 8px; }
  .card ol { padding-left:20px; margin:0; }
  .card code { font-family:Consolas,ui-monospace,monospace; font-size:12px; background:rgba(20,35,29,.06); padding:1px 6px; border-radius:5px; color:var(--ink); }
  .card .hl { color:var(--ink); font-weight:600; }
  .links { display:grid; grid-template-columns:1fr; gap:8px; margin-top:4px; }
  .linkrow { display:flex; align-items:center; justify-content:space-between; gap:10px; padding:10px 12px; border:1px solid var(--line); border-radius:11px; text-decoration:none; background:#fff; }
  .linkrow:hover { border-color:rgba(31,111,84,.45); }
  .linkrow b { font-size:13px; display:block; }
  .linkrow span { font-size:11px; color:var(--muted); }
  .linkrow i { font-style:normal; color:var(--green); font-size:13px; flex:0 0 auto; }
  .statusline { display:flex; align-items:center; gap:7px; font-size:11.5px; color:var(--muted); margin-top:12px; }
  .dot { width:8px; height:8px; border-radius:50%; background:#2e9e6e; box-shadow:0 0 0 3px rgba(46,158,110,.16); }
  footer { max-width:940px; margin:0 auto; padding:0 22px 30px; font-size:11px; color:var(--faint,#89938c); display:flex; justify-content:space-between; gap:10px; flex-wrap:wrap; }
  footer a { color:var(--muted); }
  @media (max-width:760px) { .grid { grid-template-columns:1fr; } .hero h1 { font-size:30px; } }
</style>
</head>
<body>
  <header class="hero">
    <div class="wrap">
      <div class="brand"><span class="brand-mark">岚</span><span class="brand-name">岚桥联机<small>LANQIAO PLAY</small></span></div>
      <h1>和朋友，<br />像在同一个局域网。</h1>
      <p>装上客户端、注册账号，加好友或输入 6 位房间码，就能加入朋友的《我的世界》世界。房间流量由岚桥服务端中转，双方都不需要公网 IP。</p>
      <div class="cta">
        <a class="btn primary" id="dl" href="__DOWNLOAD_URL__">⬇ 下载 Windows 客户端__VERSION_SHORT__</a>
        <a class="btn ghost" href="#howto">怎么联机？</a>
      </div>
      <div class="ver">__VERSION_LINE__</div>
    </div>
  </header>

  <main class="main">
    <div class="grid">
      <section class="card" id="howto">
        <h2><span class="num">1</span> 装客户端 &amp; 注册</h2>
        <p>下载 <span class="hl">LanqiaoPlay.exe</span>（单文件，不用解压）→ 双击运行 → 用邮箱注册并登录（第一次需要收邮箱验证码）→ 记下自己的 <span class="hl">好友码</span>。</p>
        <h2 style="margin-top:16px"><span class="num">2</span> 加好友 / 建房</h2>
        <p>互相用好友码或邮箱加好友；房主在客户端「联机房间」→ 创建房间 → 拿到 <span class="hl">6 位房间码</span> 发给朋友。</p>
        <h2 style="margin-top:16px"><span class="num">3</span> 开中转，进游戏</h2>
        <p>房主：Minecraft（Java 版）里「对局域网开放」或开专用服（25565）→ 客户端填端口 → <span class="hl">开启中转</span>。好友：输房间码加入 → <span class="hl">连接房间</span> → 复制 <code>127.0.0.1:端口</code> → Minecraft「多人游戏 → 直接连接」粘贴进服。</p>
      </section>

      <section class="card">
        <h2>快速入口</h2>
        <div class="links">
          <a class="linkrow" href="__DOWNLOAD_URL__"><span><b>下载 Windows 客户端</b><span>__VERSION_LINE__</span></span><i>→</i></a>
          __GITHUB_ROW__
__ADMIN_ROWS__
          <a class="linkrow" href="/api/health"><span><b>服务状态</b><span>带外健康检查 JSON</span></span><i>→</i></a>
        </div>
        <div class="statusline"><span class="dot"></span> 联机服务端运行中 · 更新时间 __NOW__</div>
      </section>
    </div>
  </main>

  <footer>
    <span>岚桥 LANQIAO · LANQIAO PLAY — 和朋友联机《我的世界》Java 版</span>
    <span><a href="https://github.com/Q-zhiai/lanqiao-FRP" target="_blank" rel="noreferrer">GitHub</a>__FOOTER_ADMIN__</span>
  </footer>
</body>
</html>
`

// renderPortal 渲染服务端主页（把最新客户端下载信息填进去）。
func (s *Server) renderPortal() string {
	u, _ := s.latestUpdate()
	out := portalHTML
	downloadURL := ""
	versionLine := "还没有上传客户端版本"
	versionShort := ""
	if u != nil {
		// 网站上一键下载 = 单文件 exe（/download 会把 LanqiaoPlay.exe 以附件发出去）
		downloadURL = strings.TrimRight(s.cfg.PublicURL, "/") + "/download"
		sz := u.Size
		if fi, err := os.Stat(filepath.Join(s.cfg.DataDir, "updates", "LanqiaoPlay.exe")); err == nil && fi.Size() > 0 { sz = fi.Size() }
		versionLine = "最新版本 " + u.Version + " · 单文件 exe · " + humanSize(sz)
		versionShort = " · " + u.Version
	}
	panel := strings.TrimRight(s.cfg.PanelURL, "/")
	out = strings.ReplaceAll(out, "__DOWNLOAD_URL__", html.EscapeString(downloadURL))
	out = strings.ReplaceAll(out, "__VERSION_LINE__", html.EscapeString(versionLine))
	out = strings.ReplaceAll(out, "__VERSION_SHORT__", html.EscapeString(versionShort))
	out = strings.ReplaceAll(out, "__PANEL_URL__", html.EscapeString(panel))
	// 管理入口：有主面板则指向主面板（管理后台 + 联机管理直达）；没有主面板但有独立管理页(PLAY_ADMIN_PATH)则指向它
	adminRows, footerAdmin := "", ""
	if panel != "" {
		adminRows = `<a class="linkrow" href="` + html.EscapeString(panel) + `"><span><b>管理后台（岚桥主面板）</b><span>隧道 / 联机管理 / 用户 / 房间 / 客户端更新推送</span></span><i>→</i></a>` +
			`<a class="linkrow" href="` + html.EscapeString(panel) + `/play-admin"><span><b>联机管理</b><span>登录主面板后直达：用户 / 用量 / 房间 / 版本推送</span></span><i>→</i></a>`
		footerAdmin = ` · <a href="` + html.EscapeString(panel) + `">岚桥主面板</a>`
	} else if ap := normalizeAdminPath(s.cfg.AdminPath); ap != "" {
		au := strings.TrimRight(s.cfg.PublicURL, "/") + ap
		adminRows = `<a class="linkrow" href="` + html.EscapeString(au) + `"><span><b>管理后台（独立管理页）</b><span>用户 / 用量 / 房间 / 封禁 / 客户端版本推送</span></span><i>→</i></a>`
		footerAdmin = ` · <a href="` + html.EscapeString(au) + `">管理后台</a>`
	}
	out = strings.ReplaceAll(out, "__ADMIN_ROWS__", adminRows)
	out = strings.ReplaceAll(out, "__FOOTER_ADMIN__", footerAdmin)
	ghRow := ""
	ghMirror := strings.TrimSpace(s.cfg.GitHubMirrorURL)
	ghPage := strings.TrimSpace(s.cfg.GitHubURL)
	if ghMirror != "" {
		ghRow = `<a class="linkrow" href="` + html.EscapeString(ghMirror) + `" target="_blank" rel="noreferrer"><span><b>GitHub 加速下载（镜像）</b><span>备用下载通道：GitHub Releases 镜像</span></span><i>→</i></a>`
	} else if ghPage != "" {
		ghRow = `<a class="linkrow" href="` + html.EscapeString(ghPage) + `" target="_blank" rel="noreferrer"><span><b>GitHub Releases</b><span>查看发布页 / 备用下载</span></span><i>→</i></a>`
	}
	out = strings.ReplaceAll(out, "__GITHUB_ROW__", ghRow)
	out = strings.ReplaceAll(out, "__NOW__", nowISO())
	return out
}

func humanSize(n int64) string {
	switch {
	case n >= 1<<30:
		return fmt.Sprintf("%.1f GB", float64(n)/(1<<30))
	case n >= 1<<20:
		return fmt.Sprintf("%.1f MB", float64(n)/(1<<20))
	case n >= 1<<10:
		return fmt.Sprintf("%.1f KB", float64(n)/(1<<10))
	}
	return "0 B"
}
