package api

import (
	"encoding/json"
	"log/slog"
	"net/http"
	"net/url"
	"os"
	"path/filepath"
	"strings"
	"time"

	"lanqiao/internal/frps"
	"lanqiao/internal/store"
)

// Config carries immutable runtime configuration into the API server.
type Config struct {
	Addr              string
	DataDir           string
	WebDir            string
	Demo              bool
	AdminPassword     string // initial password only (when no admin exists)
	FrpsAPIURL        string
	FrpsAPIUser       string
	FrpsAPIPassword   string
	FrpsToken         string
	FrpsServerPort    int    // frps bindPort written into frpc configs; default 7000 (env LQ_FRPS_SERVER_PORT for local dev)
	PublicHost        string // env default for settings.public_host
	PanelURL          string // env default for settings.panel_url (may be empty)
	Domain            string // env default for settings.domain
	DomainReady       bool
	ClientDownloadURL string // env default for settings.client_download_url
	ServerTimezone    string
	PlayAdminURL      string // 岚桥联机服务端地址（默认 http://127.0.0.1:18090）
	PlayAdminPassword string // 联机服务端管理密码（用于主面板代理管理接口）
	StudioDir         string // 设计工作室数据目录（草稿/已发布/媒体），默认 /opt/wwwroot/studio
	MCPToken          string // 设计工作室 MCP Bearer Token（LQ_MCP_TOKEN）
	Logger            *slog.Logger
}

// Server is the HTTP API server.
type Server struct {
	cfg      Config
	store    *store.Store
	poller   *frps.Poller
	sessions *sessionManager
	limiter  *loginLimiter
	log      *slog.Logger
	webDir   string // resolved static directory, "" if none
	started  time.Time
	play     *playAdminProxy
}

func NewServer(cfg Config, st *store.Store, p *frps.Poller) *Server {
	log := cfg.Logger
	if log == nil {
		log = slog.Default()
	}
	return &Server{
		cfg:      cfg,
		store:    st,
		poller:   p,
		sessions: newSessionManager(),
		limiter:  newLoginLimiter(),
		log:      log,
		webDir:   resolveWebDir(cfg.WebDir),
		started:  time.Now(),
		play:     newPlayAdminProxy(),
	}
}

func resolveWebDir(explicit string) string {
	candidates := []string{}
	if explicit != "" {
		candidates = append(candidates, explicit)
	}
	candidates = append(candidates, "./web", "./frontend/dist")
	for _, c := range candidates {
		if c == "" {
			continue
		}
		if info, err := os.Stat(c); err == nil && info.IsDir() {
			if abs, err := filepath.Abs(c); err == nil {
				return abs
			}
			return c
		}
	}
	return ""
}

// resolvedSettings returns current settings with env defaults as fallbacks.
type resolvedSettings struct {
	PublicHost        string
	PanelURL          string
	Domain            string
	DomainReady       bool
	ClientDownloadURL string
	ServerTimezone    string
	RootDomains       []string // 映射可选的根域名列表（默认 [Domain]）
}

func (s *Server) resolvedSettings() resolvedSettings {
	m, _ := s.store.Settings()
	get := func(k, def string) string {
		if v, ok := m[k]; ok && v != "" {
			return v
		}
		return def
	}
	dr := get("domain_ready", "")
	if dr == "" {
		if s.cfg.DomainReady {
			dr = "true"
		} else {
			dr = "false"
		}
	}
	domain := get("domain", s.cfg.Domain)
	roots := []string{}
	if raw := get("root_domains", ""); raw != "" {
		_ = json.Unmarshal([]byte(raw), &roots)
	}
	if len(roots) == 0 {
		roots = []string{domain}
	}
	return resolvedSettings{
		PublicHost:        get("public_host", s.cfg.PublicHost),
		PanelURL:          get("panel_url", s.cfg.PanelURL),
		Domain:            domain,
		DomainReady:       dr == "true",
		ClientDownloadURL: get("client_download_url", s.cfg.ClientDownloadURL),
		ServerTimezone:    get("server_timezone", s.cfg.ServerTimezone),
		RootDomains:       roots,
	}
}

// PanelDomain returns the host part of the configured panel URL, e.g. "frp.example.com".
func (rs resolvedSettings) PanelDomain() string {
	if rs.PanelURL == "" {
		return ""
	}
	u := rs.PanelURL
	if i := strings.Index(u, "://"); i >= 0 {
		u = u[i+3:]
	}
	if i := strings.IndexByte(u, '/'); i >= 0 {
		u = u[:i]
	}
	if i := strings.IndexByte(u, ':'); i >= 0 {
		u = u[:i]
	}
	return strings.ToLower(u)
}

// panelBase returns the absolute panel base URL (no trailing slash), derived
// from settings.panel_url or the incoming request.
func (s *Server) panelBase(r *http.Request) string {
	st := s.resolvedSettings()
	if st.PanelURL != "" {
		return strings.TrimRight(st.PanelURL, "/")
	}
	scheme := "http"
	if requestIsHTTPS(r) {
		scheme = "https"
	}
	return scheme + "://" + r.Host
}

// Routes builds the HTTP handler.
func (s *Server) Routes() http.Handler {
	mux := http.NewServeMux()

	// Public endpoints.
	mux.HandleFunc("POST /api/auth/login", s.handleLogin)
	mux.HandleFunc("GET /api/health", s.handleHealth)
	mux.HandleFunc("GET /api/agent/install.sh", s.handleInstallScript)
	mux.HandleFunc("GET /api/agent/install.ps1", s.handleInstallScriptWindows)
	mux.HandleFunc("GET /api/agent/config", s.handleAgentConfig)
	mux.HandleFunc("GET /api/tls/ask", s.handleTLSAsk)

	// Authenticated endpoints.
	auth := func(h http.HandlerFunc) http.HandlerFunc { return s.authMW(h) }
	mux.HandleFunc("POST /api/auth/logout", auth(s.handleLogout))
	mux.HandleFunc("GET /api/auth/me", auth(s.handleMe))
	mux.HandleFunc("POST /api/auth/password", auth(s.handlePassword))
	mux.HandleFunc("GET /api/overview", auth(s.handleOverview))
	mux.HandleFunc("GET /api/tunnels", auth(s.handleListTunnels))
	mux.HandleFunc("POST /api/tunnels", auth(s.handleCreateTunnel))
	mux.HandleFunc("GET /api/tunnels/{id}", auth(s.handleGetTunnel))
	mux.HandleFunc("PATCH /api/tunnels/{id}", auth(s.handleUpdateTunnel))
	mux.HandleFunc("DELETE /api/tunnels/{id}", auth(s.handleDeleteTunnel))
	mux.HandleFunc("POST /api/tunnels/{id}/rotate-key", auth(s.handleRotateTunnelKey))
	mux.HandleFunc("GET /api/tunnels/{id}/access", auth(s.handleTunnelAccess))
	mux.HandleFunc("GET /api/tunnels/{id}/config", auth(s.handleTunnelConfig))
	mux.HandleFunc("POST /api/tunnels/{id}/rules", auth(s.handleCreateRule))
	mux.HandleFunc("PATCH /api/tunnels/{id}/rules/{ruleID}", auth(s.handleUpdateRule))
	mux.HandleFunc("DELETE /api/tunnels/{id}/rules/{ruleID}", auth(s.handleDeleteRule))
	mux.HandleFunc("GET /api/activity", auth(s.handleActivity))
	mux.HandleFunc("GET /api/settings", auth(s.handleGetSettings))
	mux.HandleFunc("PATCH /api/settings", auth(s.handleUpdateSettings))
	mux.HandleFunc("GET /api/migration/export", auth(s.handleMigrationExport))
	// 岚桥联机（LANQIAO PLAY）管理端：带主面板登录态，服务端代理到 playd /api/admin/*
	mux.HandleFunc("GET /api/nodes", auth(s.handleListNodes))
	mux.HandleFunc("POST /api/nodes", auth(s.handleCreateNode))
	mux.HandleFunc("DELETE /api/nodes/{id}", auth(s.handleDeleteNode))
	mux.HandleFunc("POST /api/nodes/{id}/probe", auth(s.handleProbeNode))
	mux.HandleFunc("GET /api/node/install.sh", s.handleNodeInstallScript)
	mux.HandleFunc("POST /api/node/register", s.handleNodeRegister)
	mux.HandleFunc("POST /api/node/heartbeat", s.handleNodeHeartbeat)
	mux.HandleFunc("/api/play-admin/", auth(s.handlePlayAdminProxy))
	// 设计工作室：文案 / 图片 / 裁剪 / 发布 / 回滚
	mux.HandleFunc("GET /api/studio/sites", auth(s.handleStudioSites))
	mux.HandleFunc("GET /api/studio/content/{site}", auth(s.handleStudioGet))
	mux.HandleFunc("PUT /api/studio/content/{site}", auth(s.handleStudioContent))
	mux.HandleFunc("POST /api/studio/content/{site}/publish", auth(s.handleStudioPublish))
	mux.HandleFunc("POST /api/studio/content/{site}/rollback", auth(s.handleStudioRollback))
	mux.HandleFunc("GET /api/studio/media", auth(s.handleStudioMediaList))
	mux.HandleFunc("POST /api/studio/media/upload", auth(s.handleStudioMediaUpload))
	mux.HandleFunc("POST /api/studio/media/crop", auth(s.handleStudioMediaCrop))
	mux.HandleFunc("DELETE /api/studio/media/{name}", auth(s.handleStudioMediaDelete))
	mux.HandleFunc("GET /api/studio/public/{site}", s.handleStudioPublic)
	mux.HandleFunc("OPTIONS /api/studio/{rest...}", func(w http.ResponseWriter, r *http.Request) { studioCORS(w); w.WriteHeader(http.StatusNoContent) })
	mux.HandleFunc("GET /studio-media/{name}", s.handleStudioMediaGet)
	mux.HandleFunc("/mcp", s.handleMCP)

	mux.HandleFunc("/", s.staticHandler)

	return s.recoverMW(s.logMW(mux))
}

// ---- middleware ----

func (s *Server) logMW(next http.Handler) http.Handler {
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		start := time.Now()
		next.ServeHTTP(w, r)
		if s.log.Enabled(r.Context(), slog.LevelDebug) && strings.HasPrefix(r.URL.Path, "/api/") {
			s.log.Debug("http", "method", r.Method, "path", r.URL.Path, "dur", time.Since(start).String())
		}
	})
}

func (s *Server) recoverMW(next http.Handler) http.Handler {
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		defer func() {
			if rec := recover(); rec != nil {
				s.log.Error("panic", "err", rec)
				writeError(w, http.StatusInternalServerError, "internal", "服务器内部错误")
			}
		}()
		next.ServeHTTP(w, r)
	})
}

func (s *Server) authMW(next http.HandlerFunc) http.HandlerFunc {
	return func(w http.ResponseWriter, r *http.Request) {
		c, err := r.Cookie(sessionCookie)
		if err != nil {
			writeError(w, http.StatusUnauthorized, "unauthorized", "未登录或会话已过期")
			return
		}
		username, ok := s.sessions.validate(c.Value)
		if !ok {
			writeError(w, http.StatusUnauthorized, "unauthorized", "未登录或会话已过期")
			return
		}
		_ = username
		if isWriteMethod(r.Method) && !s.originOK(r) {
			writeError(w, http.StatusForbidden, "forbidden", "跨站请求被拒绝（Origin 校验失败）")
			return
		}
		next(w, r)
	}
}

func isWriteMethod(m string) bool {
	switch m {
	case http.MethodPost, http.MethodPut, http.MethodPatch, http.MethodDelete:
		return true
	}
	return false
}

func (s *Server) originOK(r *http.Request) bool {
	origin := r.Header.Get("Origin")
	if origin == "" {
		return true // non-browser client
	}
	scheme := "http"
	if requestIsHTTPS(r) {
		scheme = "https"
	}
	expected := scheme + "://" + r.Host
	if strings.EqualFold(origin, expected) {
		return true
	}
	// 经 Caddy → frps vhost → 家里反穿隧道时，X-Forwarded-Proto 可能被中间层剥离，
	// 导致 HTTPS 页面发起的同源写请求被误判。这里以浏览器 Origin 的 Host 与请求 Host
	// 完全一致作为同源判据（跨站请求无法伪造 Origin Host），同时仍拒绝其它来源。
	if u, err := url.Parse(origin); err == nil && (u.Scheme == "http" || u.Scheme == "https") && strings.EqualFold(u.Host, r.Host) {
		return true
	}
	return false
}

// ---- static ----

func (s *Server) staticHandler(w http.ResponseWriter, r *http.Request) {
	if strings.HasPrefix(r.URL.Path, "/api/") {
		writeError(w, http.StatusNotFound, "not_found", "接口不存在")
		return
	}
	if s.webDir == "" {
		if r.URL.Path == "/" {
			w.Header().Set("Content-Type", "text/plain; charset=utf-8")
			_, _ = w.Write([]byte("岚桥 LANQIAO 控制面已运行。未检测到前端构建产物，请设置 -web-dir 或 LQ_WEB_DIR 指向前端 dist。\n"))
			return
		}
		http.NotFound(w, r)
		return
	}
	fs := http.FileServer(http.Dir(s.webDir))
	clean := filepath.Clean(r.URL.Path)
	p := filepath.Join(s.webDir, filepath.FromSlash(strings.TrimPrefix(clean, "/")))

	// 带内容哈希的构建产物可以长期缓存；index.html 必须每次重新验证，
	// 否则发版后浏览器会继续用旧前端（表现为新功能“看不到”）。
	if strings.HasPrefix(r.URL.Path, "/assets/") {
		w.Header().Set("Cache-Control", "public, max-age=31536000, immutable")
	} else {
		w.Header().Set("Cache-Control", "no-cache, must-revalidate")
	}

	if info, err := os.Stat(p); err == nil && !info.IsDir() {
		fs.ServeHTTP(w, r)
		return
	}
	// SPA fallback (index.html, never cached hard).
	r2 := r.Clone(r.Context())
	r2.URL.Path = "/"
	w.Header().Set("Cache-Control", "no-cache, must-revalidate")
	fs.ServeHTTP(w, r2)
}
