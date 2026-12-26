package play

import (
	"encoding/json"
	"errors"
	"log/slog"
	"net/http"
	"strings"
	"sync"
	"time"

	"golang.org/x/crypto/bcrypt"
)

// Config 是联机服务（lanqiao-play）的运行时配置，全部来自环境变量。
type Config struct {
	Addr          string // 监听地址，默认 127.0.0.1:18090
	DataDir       string // 数据目录（play.db / updates/）
	PublicURL     string // 对外地址，例如 https://play.example.com（用于拼更新下载 URL）
	AdminPassword string // Web 管理端登录密码
	AdminPath     string // 独立管理页路径（默认空 = 不提供，管理入口只在主面板）；可设为自定隐蔽路径，如 /lq-console-9x3k
	PanelURL      string // 岚桥主面板地址，用于服务端主页导航（如 https://frp.example.com）
	GitHubURL       string // 服务端主页上的 GitHub 发布页链接
	GitHubMirrorURL string // 服务端主页上的 GitHub 加速下载链接（可选，如 ghfast 镜像）
	InviteCode        string // 可选：非空则注册必须填写该邀请码
	FrpToken          string // frps 认证 token（生成用户 frpc 配置用）
	FrpServerAddr     string // frpc serverAddr（如 frp.example.com）
	FrpServerPort     int    // frpc serverPort（默认 7000）
	FrpRootDomain     string // HTTP 映射的平台根域名（如 example.com）
	FrpNodeName       string // 节点名（当前单节点）
	PanelInternalURL  string // 主面板内网地址（如 http://127.0.0.1:8088），用于校验域名占用
	FrpAdminURL       string // frps 管理 API（如 http://127.0.0.1:17500），用户流量统计用
	FrpAdminUser      string
	FrpAdminPass      string
	QQCookie          string // QQ 音乐登录 Cookie（可选；配了就用 QQ 音乐搜索+播放地址，仅本机 env 不入库）
	SMTP          SMTPConfig
	Logger        *slog.Logger
}

type Server struct {
	cfg   Config
	store *Store
	log   *slog.Logger

	mu          sync.Mutex
	presence    map[int64]map[*wsConn]bool // userID → 在线 WS 连接（/ws）
	adminTokens map[string]time.Time

	relayMu sync.Mutex
	relays  map[string]*roomRelay // room code → relay 运行态
}

func New(cfg Config) (*Server, error) {
	if u := strings.TrimRight(strings.TrimSpace(cfg.PublicURL), "/"); u != "" {
		mailPublicURL = u
	}
	if cfg.Addr == "" {
		cfg.Addr = "127.0.0.1:18090"
	}
	if cfg.DataDir == "" {
		cfg.DataDir = "./play-data"
	}
	if cfg.Logger == nil {
		cfg.Logger = slog.Default()
	}
	st, err := OpenStore(cfg.DataDir)
	if err != nil {
		return nil, err
	}
	s := &Server{
		cfg: cfg, store: st, log: cfg.Logger,
		presence: map[int64]map[*wsConn]bool{}, adminTokens: map[string]time.Time{}, relays: map[string]*roomRelay{},
	}
	// 启动时清理上次运行遗留的开放房间（服务重启后中继连接已断，房间应关闭）。
	_, _ = st.db.Exec(`UPDATE rooms SET closed=1, closed_at=? WHERE closed=0`, nowISO())
	return s, nil
}

func (s *Server) Close() { _ = s.store.Close() }

// Handler 返回所有 HTTP/WS 路由。
func (s *Server) Handler() http.Handler {
	mux := http.NewServeMux()
	mux.HandleFunc("GET /api/health", s.handleHealth)
	// auth
	mux.HandleFunc("POST /api/auth/register", s.handleRegister)
	mux.HandleFunc("POST /api/auth/send-code", s.handleSendCode)
	mux.HandleFunc("POST /api/auth/login", s.handleLogin)
	mux.HandleFunc("POST /api/auth/send-login-code", s.handleSendLoginCode)
	mux.HandleFunc("POST /api/auth/login-code", s.handleLoginCode)
	mux.HandleFunc("POST /api/auth/forgot-code", s.handleForgotCode)
	mux.HandleFunc("POST /api/auth/reset-password", s.handleResetPassword)
	mux.HandleFunc("POST /api/auth/one-time-code", s.auth(s.handleOneTimeCode))
	mux.HandleFunc("POST /api/auth/exchange", s.handleAuthExchange)
	mux.HandleFunc("GET /auth/bridge", s.handleAuthBridgePage)
	mux.HandleFunc("POST /api/auth/logout", s.auth(s.handleLogout))
	mux.HandleFunc("GET /api/me", s.auth(s.handleMe))
	// friends
	mux.HandleFunc("GET /api/friends", s.auth(s.handleFriends))
	mux.HandleFunc("POST /api/friends/request", s.auth(s.handleFriendRequest))
	mux.HandleFunc("POST /api/friends/respond", s.auth(s.handleFriendRespond))
	mux.HandleFunc("DELETE /api/friends/{id}", s.auth(s.handleFriendDelete))
	// rooms
	mux.HandleFunc("GET /api/rooms/mine", s.auth(s.handleMyRoom))
	mux.HandleFunc("GET /api/rooms/{code}", s.auth(s.handleRoomGet))
	mux.HandleFunc("POST /api/rooms", s.auth(s.handleRoomCreate))
	mux.HandleFunc("POST /api/rooms/join", s.auth(s.handleRoomJoin))
	mux.HandleFunc("POST /api/rooms/leave", s.auth(s.handleRoomLeave))
	mux.HandleFunc("POST /api/rooms/close", s.auth(s.handleRoomClose))
	mux.HandleFunc("POST /api/rooms/kick", s.auth(s.handleRoomKick))
	// client updates
	// 用户端工作台（play.<域名>）：FRP 隧道 / 个人资料 / 头像
	mux.HandleFunc("GET /api/user/tunnels", s.auth(s.handleUserTunnels))
	mux.HandleFunc("POST /api/user/tunnels", s.auth(s.handleUserTunnelCreate))
	mux.HandleFunc("DELETE /api/user/tunnels/{id}", s.auth(s.handleUserTunnelDelete))
	mux.HandleFunc("GET /api/user/tunnels/{id}/config", s.auth(s.handleUserTunnelConfig))
	mux.HandleFunc("POST /api/user/tunnels/{id}/rules", s.auth(s.handleUserRuleCreate))
	mux.HandleFunc("DELETE /api/user/rules/{id}", s.auth(s.handleUserRuleDelete))
	mux.HandleFunc("GET /api/user/profile", s.auth(s.handleUserProfileGet))
	mux.HandleFunc("POST /api/user/profile", s.auth(s.handleUserProfileSave))
	mux.HandleFunc("POST /api/user/avatar", s.auth(s.handleUserAvatarUpload))
	mux.HandleFunc("GET /avatars/{file}", s.handleAvatarGet)
	mux.HandleFunc("GET /api/internal/tls-ask", s.handleTLSAskInternal)
	mux.HandleFunc("GET /api/user/traffic", s.auth(s.handleUserTraffic))
	mux.HandleFunc("GET /api/user/music/search", s.auth(s.handleUserMusicSearch))
	mux.HandleFunc("GET /api/user/music/url", s.auth(s.handleUserMusicURL))
	mux.HandleFunc("GET /api/user/bili/search", s.auth(s.handleUserBiliSearch))
	mux.HandleFunc("GET /api/user/bili/popular", s.auth(s.handleUserBiliPopular))
	mux.HandleFunc("GET /api/user/bili/play", s.auth(s.handleUserBiliPlay))

	mux.HandleFunc("GET /api/client/update/latest", s.handleUpdateLatest)
	mux.HandleFunc("GET /updates/{file}", s.handleUpdateDownload)
	mux.HandleFunc("GET /download", s.handleDownload)
	// websockets
	mux.HandleFunc("GET /ws", s.handlePresenceWS)
	mux.HandleFunc("GET /relay", s.handleRelayWS)
	// admin
	mux.HandleFunc("POST /api/admin/login", s.handleAdminLogin)
	mux.HandleFunc("GET /api/admin/overview", s.adminAuth(s.handleAdminOverview))
	mux.HandleFunc("GET /api/admin/users", s.adminAuth(s.handleAdminUsers))
	mux.HandleFunc("POST /api/admin/users/{id}/ban", s.adminAuth(s.handleAdminBan))
	mux.HandleFunc("GET /api/admin/rooms", s.adminAuth(s.handleAdminRooms))
	mux.HandleFunc("POST /api/admin/rooms/{code}/close", s.adminAuth(s.handleAdminCloseRoom))
	mux.HandleFunc("GET /api/admin/updates", s.adminAuth(s.handleAdminUpdates))
	mux.HandleFunc("POST /api/admin/updates", s.adminAuth(s.handleAdminUpdateUpload))
	mux.HandleFunc("POST /api/admin/updates/push", s.adminAuth(s.handleAdminUpdatePush))
	// 独立管理页默认关闭（联机管理已并入岚桥主面板 frp.<域名> 的「联机管理」）；
	// 可用 PLAY_ADMIN_PATH 设一个自定的隐蔽路径（例如 /lq-console-9x3k）重新启用。
	if ap := normalizeAdminPath(s.cfg.AdminPath); ap != "" {
		mux.HandleFunc("GET "+ap, s.handleAdminPage)
		mux.HandleFunc("GET "+ap+"/", s.handleAdminPage)
	}
	mux.HandleFunc("GET /", s.handleRoot)
	return withCORS(mux)
}

func withCORS(next http.Handler) http.Handler {
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.Header().Set("Access-Control-Allow-Origin", "*")
		w.Header().Set("Access-Control-Allow-Headers", "Authorization, Content-Type")
		w.Header().Set("Access-Control-Allow-Methods", "GET, POST, DELETE, OPTIONS")
		if r.Method == http.MethodOptions {
			w.WriteHeader(http.StatusNoContent)
			return
		}
		next.ServeHTTP(w, r)
	})
}

func writeJSON(w http.ResponseWriter, code int, v any) {
	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	w.WriteHeader(code)
	_ = json.NewEncoder(w).Encode(v)
}

func writeError(w http.ResponseWriter, code int, msg string) {
	writeJSON(w, code, map[string]any{"error": msg})
}

func decodeJSON(r *http.Request, v any) error {
	defer r.Body.Close()
	dec := json.NewDecoder(http.MaxBytesReader(nil, r.Body, 1<<20))
	return dec.Decode(v)
}

var playStarted = time.Now()

func (s *Server) handleHealth(w http.ResponseWriter, r *http.Request) {
	writeJSON(w, 200, map[string]any{"ok": true, "service": "lanqiao-play", "time": time.Now().UTC().Format(time.RFC3339), "uptime_sec": int(time.Since(playStarted).Seconds()), "started_at": playStarted.UTC().Format(time.RFC3339)})
}

func (s *Server) handleRoot(w http.ResponseWriter, r *http.Request) {
	// play.<域名> = 用户端网页（注册/登录 → 用户工作台：FRP 隧道 / 游戏房间 / 个人资料）
	s.serveUserWeb(w, r)
}

// normalizeAdminPath 把 PLAY_ADMIN_PATH 规范为以 / 开头的路径；空 = 关闭独立管理页。
func normalizeAdminPath(raw string) string {
	v := strings.TrimSpace(raw)
	if v == "" {
		return ""
	}
	if !strings.HasPrefix(v, "/") {
		v = "/" + v
	}
	v = strings.TrimRight(v, "/")
	if v == "" || strings.Contains(v, "..") || strings.ContainsAny(v, " ?#") {
		return ""
	}
	return v
}

// ---- auth helpers ----

type userCtxKey struct{}

func bearer(r *http.Request) string {
	h := r.Header.Get("Authorization")
	if strings.HasPrefix(strings.ToLower(h), "bearer ") {
		return strings.TrimSpace(h[7:])
	}
	if t := r.URL.Query().Get("token"); t != "" {
		return t
	}
	return ""
}

// auth wraps handlers requiring a logged-in (non-banned) user.
func (s *Server) auth(next func(w http.ResponseWriter, r *http.Request, u *User, token string)) http.HandlerFunc {
	return func(w http.ResponseWriter, r *http.Request) {
		tok := bearer(r)
		if tok == "" {
			writeError(w, http.StatusUnauthorized, "未登录")
			return
		}
		u, err := s.store.UserBySession(tok)
		if err != nil || u == nil {
			writeError(w, http.StatusUnauthorized, "登录已失效，请重新登录")
			return
		}
		if u.Banned {
			writeError(w, http.StatusForbidden, "账号已被封禁")
			return
		}
		next(w, r, u, tok)
	}
}

func emailValid(e string) bool {
	if len(e) < 5 || len(e) > 254 || strings.ContainsAny(e, " \t\r\n") {
		return false
	}
	at := strings.LastIndexByte(e, '@')
	if at <= 0 || at == len(e)-1 {
		return false
	}
	dom := e[at+1:]
	return strings.Contains(dom, ".") && !strings.HasPrefix(dom, ".") && !strings.HasSuffix(dom, ".")
}

func (s *Server) handleRegister(w http.ResponseWriter, r *http.Request) {
	var req struct {
		Email    string `json:"email"`
		Password string `json:"password"`
		Nickname   string `json:"nickname"`
		Code       string `json:"code"`
		InviteCode string `json:"invite_code"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	if s.cfg.InviteCode != "" && strings.TrimSpace(req.InviteCode) != s.cfg.InviteCode {
		writeError(w, 400, "邀请码不正确（没有邀请码可向管理员要一个）")
		return
	}
	email := normalizeEmail(req.Email)
	if !emailValid(email) {
		writeError(w, 400, "请输入有效的邮箱地址")
		return
	}
	if len(req.Password) < 8 || len(req.Password) > 72 {
		writeError(w, 400, "密码长度需为 8–72 位")
		return
	}
	if _, err := s.store.UserByEmail(email); err == nil {
		writeError(w, 409, "该邮箱已注册，请直接登录")
		return
	}
	if s.cfg.SMTP.Enabled() {
		if !s.verifyEmailCode(email, strings.TrimSpace(req.Code)) {
			writeError(w, 400, "邮箱验证码不正确或已过期")
			return
		}
	}
	nick := strings.TrimSpace(req.Nickname)
	if len([]rune(nick)) > 20 {
		writeError(w, 400, "昵称最长 20 个字符")
		return
	}
	hash, err := bcrypt.GenerateFromPassword([]byte(req.Password), bcrypt.DefaultCost)
	if err != nil {
		writeError(w, 500, "内部错误")
		return
	}
	u, err := s.store.CreateUser(email, string(hash), nick)
	if err != nil {
		if strings.Contains(strings.ToLower(err.Error()), "unique") {
			writeError(w, 409, "该邮箱已注册，请直接登录")
			return
		}
		s.log.Error("register", "err", err)
		writeError(w, 500, "注册失败，请稍后重试")
		return
	}
	tok := s.newSession(u.ID)
	s.store.TouchUser(u.ID)
	writeJSON(w, 201, map[string]any{"token": tok, "user": u})
}

func (s *Server) newSession(userID int64) string {
	tok := randHex(32)
	_ = s.store.CreateSession(tok, userID, 30*24*time.Hour)
	return tok
}

func (s *Server) handleLogin(w http.ResponseWriter, r *http.Request) {
	var req struct {
		Email    string `json:"email"`
		Password string `json:"password"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	id, hash, banned, err := s.store.PasswordHashByEmail(req.Email)
	if err != nil || bcrypt.CompareHashAndPassword([]byte(hash), []byte(req.Password)) != nil {
		writeError(w, 401, "邮箱或密码不正确")
		return
	}
	if banned {
		writeError(w, 403, "账号已被封禁")
		return
	}
	u, err := s.store.UserByID(id)
	if err != nil {
		writeError(w, 500, "内部错误")
		return
	}
	tok := s.newSession(id)
	s.store.TouchUser(id)
	writeJSON(w, 200, map[string]any{"token": tok, "user": u})
}

func (s *Server) handleLogout(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	_ = s.store.DeleteSession(tok)
	writeJSON(w, 200, map[string]any{"ok": true})
}

func (s *Server) handleMe(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	writeJSON(w, 200, map[string]any{"user": u, "smtp": s.cfg.SMTP.Enabled()})
}

// ---- friends ----

func (s *Server) presenceIDs() map[int64]bool {
	s.mu.Lock()
	defer s.mu.Unlock()
	out := make(map[int64]bool, len(s.presence))
	for id, conns := range s.presence {
		if len(conns) > 0 {
			out[id] = true
		}
	}
	return out
}

func (s *Server) handleFriends(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	fs, _ := s.store.FriendsOf(u.ID)
	online := s.presenceIDs()
	list := make([]map[string]any, 0, len(fs))
	for _, f := range fs {
		list = append(list, map[string]any{"id": f.ID, "email": f.Email, "nickname": f.Nickname, "friend_code": f.FriendCode, "online": online[f.ID]})
	}
	inc, out, _ := s.store.PendingFriendRequests(u.ID)
	if inc == nil {
		inc = []map[string]any{}
	}
	if out == nil {
		out = []map[string]any{}
	}
	writeJSON(w, 200, map[string]any{"friends": list, "incoming": inc, "outgoing": out})
}

func (s *Server) handleFriendRequest(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	var req struct {
		Code string `json:"code"` // 对方的好友码或邮箱
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	code := strings.TrimSpace(req.Code)
	if code == "" {
		writeError(w, 400, "请输入好友码或邮箱")
		return
	}
	var target *User
	var err error
	if strings.Contains(code, "@") {
		target, err = s.store.UserByEmail(code)
	} else {
		target, err = s.store.UserByFriendCode(code)
	}
	if err != nil || target == nil {
		writeError(w, 404, "找不到这个用户，请检查好友码/邮箱")
		return
	}
	if target.ID == u.ID {
		writeError(w, 400, "不能添加自己为好友")
		return
	}
	if s.store.AreFriends(u.ID, target.ID) {
		writeError(w, 409, "你们已经是好友了")
		return
	}
	// 如果对方已经向我发过申请 → 直接互加
	var revID int64
	if err := s.store.db.QueryRow(`SELECT id FROM friend_requests WHERE from_id=? AND to_id=? AND status='pending'`, target.ID, u.ID).Scan(&revID); err == nil {
		_ = s.acceptFriendRequest(revID, target.ID, u.ID)
		s.notifyUsers([]int64{target.ID}, map[string]any{"t": "friend_accepted", "user": map[string]any{"id": u.ID, "nickname": u.Nickname, "friend_code": u.FriendCode}})
		writeJSON(w, 200, map[string]any{"ok": true, "auto_accepted": true})
		return
	}
	_, err = s.store.db.Exec(`INSERT INTO friend_requests(from_id,to_id,status,created_at) VALUES(?,?,'pending',?)`, u.ID, target.ID, nowISO())
	if err != nil {
		if strings.Contains(strings.ToLower(err.Error()), "unique") {
			writeError(w, 409, "已发送过申请，等待对方处理")
			return
		}
		writeError(w, 500, "发送申请失败")
		return
	}
	s.notifyUsers([]int64{target.ID}, map[string]any{"t": "friend_request", "user": map[string]any{"id": u.ID, "nickname": u.Nickname, "friend_code": u.FriendCode}})
	writeJSON(w, 200, map[string]any{"ok": true})
}

func (s *Server) acceptFriendRequest(reqID, from, to int64) error {
	tx, err := s.store.db.Begin()
	if err != nil {
		return err
	}
	defer tx.Rollback()
	if _, err := tx.Exec(`UPDATE friend_requests SET status='accepted' WHERE id=?`, reqID); err != nil {
		return err
	}
	now := nowISO()
	if _, err := tx.Exec(`INSERT OR IGNORE INTO friendships(user_id,friend_id,created_at) VALUES(?,?,?)`, from, to, now); err != nil {
		return err
	}
	if _, err := tx.Exec(`INSERT OR IGNORE INTO friendships(user_id,friend_id,created_at) VALUES(?,?,?)`, to, from, now); err != nil {
		return err
	}
	return tx.Commit()
}

func (s *Server) handleFriendRespond(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	var req struct {
		RequestID int64 `json:"request_id"`
		Accept    bool  `json:"accept"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	var from, to int64
	var status string
	if err := s.store.db.QueryRow(`SELECT from_id,to_id,status FROM friend_requests WHERE id=?`, req.RequestID).Scan(&from, &to, &status); err != nil || to != u.ID || status != "pending" {
		writeError(w, 404, "这条好友申请不存在或已处理")
		return
	}
	if req.Accept {
		if err := s.acceptFriendRequest(req.RequestID, from, to); err != nil {
			writeError(w, 500, "处理失败")
			return
		}
		s.notifyUsers([]int64{from}, map[string]any{"t": "friend_accepted", "user": map[string]any{"id": u.ID, "nickname": u.Nickname, "friend_code": u.FriendCode}})
	} else {
		_, _ = s.store.db.Exec(`UPDATE friend_requests SET status='rejected' WHERE id=?`, req.RequestID)
	}
	writeJSON(w, 200, map[string]any{"ok": true})
}

func (s *Server) handleFriendDelete(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	id, err := parseID(r.PathValue("id"))
	if err != nil {
		writeError(w, 400, "参数不正确")
		return
	}
	_ = s.store.DeleteFriend(u.ID, id)
	writeJSON(w, 200, map[string]any{"ok": true})
}

func parseID(s string) (int64, error) {
	var id int64
	if s == "" {
		return 0, errors.New("empty")
	}
	for _, c := range s {
		if c < '0' || c > '9' {
			return 0, errors.New("invalid")
		}
		id = id*10 + int64(c-'0')
	}
	return id, nil
}

// ---- room views ----

type roomView struct {
	Code      string       `json:"code"`
	Name      string       `json:"name"`
	Game      string       `json:"game"`
	Max       int          `json:"max_players"`
	HostID    int64        `json:"host_id"`
	CreatedAt string       `json:"created_at"`
	Members   []memberView `json:"members"`
	RelayHost bool         `json:"relay_host"` // 房主的中继是否在线
}

type memberView struct {
	ID       int64  `json:"id"`
	Nickname string `json:"nickname"`
	Email    string `json:"email"`
	Online   bool   `json:"online"`
	IsHost   bool   `json:"is_host"`
}

func (s *Server) roomView(code string) (*roomView, error) {
	var r roomView
	var hostID int64
	var closed int
	err := s.store.db.QueryRow(`SELECT code,name,game,max_players,host_id,created_at,closed FROM rooms WHERE code=?`, code).Scan(&r.Code, &r.Name, &r.Game, &r.Max, &hostID, &r.CreatedAt, &closed)
	if err != nil {
		return nil, err
	}
	if closed != 0 {
		return nil, errors.New("closed")
	}
	r.HostID = hostID
	rows, err := s.store.db.Query(`SELECT u.id,u.email,u.nickname FROM room_members m JOIN users u ON u.id=m.user_id WHERE m.room_code=? ORDER BY m.joined_at`, code)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	online := s.presenceIDs()
	for rows.Next() {
		var mv memberView
		if err := rows.Scan(&mv.ID, &mv.Email, &mv.Nickname); err == nil {
			mv.Online = online[mv.ID]
			mv.IsHost = mv.ID == hostID
			r.Members = append(r.Members, mv)
		}
	}
	s.relayMu.Lock()
	rr := s.relays[code]
	s.relayMu.Unlock()
	if rr != nil {
		rr.mu.Lock()
		r.RelayHost = rr.host != nil
		rr.mu.Unlock()
	}
	return &r, nil
}

func (s *Server) handleRoomGet(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	v, err := s.roomView(strings.ToUpper(r.PathValue("code")))
	if err != nil {
		writeError(w, 404, "房间不存在或已关闭")
		return
	}
	writeJSON(w, 200, v)
}

func (s *Server) handleMyRoom(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	var code string
	err := s.store.db.QueryRow(`SELECT m.room_code FROM room_members m JOIN rooms r ON r.code=m.room_code WHERE m.user_id=? AND r.closed=0 ORDER BY m.joined_at DESC LIMIT 1`, u.ID).Scan(&code)
	if err != nil {
		writeJSON(w, 200, map[string]any{"room": nil})
		return
	}
	v, err := s.roomView(code)
	if err != nil {
		writeJSON(w, 200, map[string]any{"room": nil})
		return
	}
	writeJSON(w, 200, map[string]any{"room": v})
}

func (s *Server) handleRoomCreate(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	var req struct {
		Name string `json:"name"`
		Game string `json:"game"`
		Max  int    `json:"max_players"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	name := strings.TrimSpace(req.Name)
	if name == "" {
		name = u.Nickname + " 的联机房"
	}
	if len([]rune(name)) > 40 {
		writeError(w, 400, "房间名最长 40 个字符")
		return
	}
	game := strings.TrimSpace(req.Game)
	if game == "" {
		game = "minecraft-java"
	}
	if game != "minecraft-java" {
		writeError(w, 400, "当前仅支持 Minecraft Java 版")
		return
	}
	max := req.Max
	if max <= 0 || max > 16 {
		max = 8
	}
	// 一个用户同时只能开一个房间：自动关闭自己之前开的房间
	_, _ = s.store.db.Exec(`UPDATE rooms SET closed=1, closed_at=? WHERE host_id=? AND closed=0`, nowISO(), u.ID)
	_, _ = s.store.db.Exec(`DELETE FROM room_members WHERE user_id=? AND room_code IN (SELECT code FROM rooms WHERE host_id=? AND closed=1)`, u.ID, u.ID)
	var code string
	for i := 0; i < 10; i++ {
		code = randCode(6)
		var x int
		if err := s.store.db.QueryRow(`SELECT 1 FROM rooms WHERE code=?`, code).Scan(&x); err != nil {
			break
		}
	}
	if _, err := s.store.db.Exec(`INSERT INTO rooms(code,host_id,name,game,max_players,created_at) VALUES(?,?,?,?,?,?)`, code, u.ID, name, game, max, nowISO()); err != nil {
		writeError(w, 500, "创建房间失败")
		return
	}
	_, _ = s.store.db.Exec(`INSERT OR IGNORE INTO room_members(room_code,user_id,joined_at) VALUES(?,?,?)`, code, u.ID, nowISO())
	v, err := s.roomView(code)
	if err != nil {
		writeError(w, 500, "创建房间失败")
		return
	}
	s.notifyRoom(code, map[string]any{"t": "room_updated"})
	writeJSON(w, 201, map[string]any{"room": v})
}

func (s *Server) handleRoomJoin(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	var req struct {
		Code string `json:"code"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	code := strings.ToUpper(strings.TrimSpace(req.Code))
	var hostID int64
	var max int
	var closed int
	if err := s.store.db.QueryRow(`SELECT host_id,max_players,closed FROM rooms WHERE code=?`, code).Scan(&hostID, &max, &closed); err != nil || closed != 0 {
		writeError(w, 404, "房间不存在或已关闭，请检查房间码")
		return
	}
	// 已在别的房间 → 先退出
	var cur string
	if err := s.store.db.QueryRow(`SELECT room_code FROM room_members WHERE user_id=? AND room_code<>? LIMIT 1`, u.ID, code).Scan(&cur); err == nil {
		_ = s.leaveRoom(cur, u.ID)
	}
	var n int
	_ = s.store.db.QueryRow(`SELECT COUNT(*) FROM room_members WHERE room_code=?`, code).Scan(&n)
	var exists int
	_ = s.store.db.QueryRow(`SELECT 1 FROM room_members WHERE room_code=? AND user_id=?`, code, u.ID).Scan(&exists)
	if exists == 0 && n >= max {
		writeError(w, 409, "房间已满")
		return
	}
	if exists == 0 {
		_, _ = s.store.db.Exec(`INSERT INTO room_members(room_code,user_id,joined_at) VALUES(?,?,?)`, code, u.ID, nowISO())
	}
	v, err := s.roomView(code)
	if err != nil {
		writeError(w, 500, "加入失败")
		return
	}
	s.notifyRoom(code, map[string]any{"t": "room_updated", "user": map[string]any{"id": u.ID, "nickname": u.Nickname, "joined": true}})
	writeJSON(w, 200, map[string]any{"room": v})
}

// leaveRoom removes user from room; if host leaves, the room is closed.
func (s *Server) leaveRoom(code string, userID int64) error {
	var hostID int64
	var closed int
	if err := s.store.db.QueryRow(`SELECT host_id,closed FROM rooms WHERE code=?`, code).Scan(&hostID, &closed); err != nil {
		return nil
	}
	if closed == 0 && hostID == userID {
		_, _ = s.store.db.Exec(`UPDATE rooms SET closed=1, closed_at=? WHERE code=?`, nowISO(), code)
		_, _ = s.store.db.Exec(`DELETE FROM room_members WHERE room_code=?`, code)
		s.closeRelay(code, "host_left")
		s.notifyRoom(code, map[string]any{"t": "room_closed", "reason": "host_left"})
		return nil
	}
	_, _ = s.store.db.Exec(`DELETE FROM room_members WHERE room_code=? AND user_id=?`, code, userID)
	s.dropMemberStreams(code, userID, "member_left")
	s.notifyRoom(code, map[string]any{"t": "room_updated", "user": map[string]any{"id": userID, "left": true}})
	return nil
}

func (s *Server) handleRoomLeave(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	var req struct {
		Code string `json:"code"`
	}
	_ = decodeJSON(r, &req)
	code := strings.ToUpper(strings.TrimSpace(req.Code))
	if code == "" {
		_ = s.store.db.QueryRow(`SELECT m.room_code FROM room_members m JOIN rooms r ON r.code=m.room_code WHERE m.user_id=? AND r.closed=0 LIMIT 1`, u.ID).Scan(&code)
	}
	if code != "" {
		_ = s.leaveRoom(code, u.ID)
	}
	writeJSON(w, 200, map[string]any{"ok": true})
}

func (s *Server) handleRoomClose(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	var req struct {
		Code string `json:"code"`
	}
	_ = decodeJSON(r, &req)
	code := strings.ToUpper(strings.TrimSpace(req.Code))
	var hostID int64
	var closed int
	if err := s.store.db.QueryRow(`SELECT host_id,closed FROM rooms WHERE code=?`, code).Scan(&hostID, &closed); err != nil || closed != 0 {
		writeError(w, 404, "房间不存在或已关闭")
		return
	}
	if hostID != u.ID {
		writeError(w, 403, "只有房主可以关闭房间")
		return
	}
	_ = s.leaveRoom(code, u.ID)
	writeJSON(w, 200, map[string]any{"ok": true})
}

func (s *Server) handleRoomKick(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	var req struct {
		Code   string `json:"code"`
		UserID int64  `json:"user_id"`
	}
	_ = decodeJSON(r, &req)
	code := strings.ToUpper(strings.TrimSpace(req.Code))
	var hostID int64
	if err := s.store.db.QueryRow(`SELECT host_id FROM rooms WHERE code=? AND closed=0`, code).Scan(&hostID); err != nil {
		writeError(w, 404, "房间不存在或已关闭")
		return
	}
	if hostID != u.ID {
		writeError(w, 403, "只有房主可以移除成员")
		return
	}
	if req.UserID == u.ID {
		writeError(w, 400, "房主不能移除自己，请直接关闭房间")
		return
	}
	_, _ = s.store.db.Exec(`DELETE FROM room_members WHERE room_code=? AND user_id=?`, code, req.UserID)
	s.dropMemberStreams(code, req.UserID, "kicked")
	s.notifyUsers([]int64{req.UserID}, map[string]any{"t": "kicked", "room": code, "reason": "房主将你移出了房间"})
	s.notifyRoom(code, map[string]any{"t": "room_updated", "user": map[string]any{"id": req.UserID, "left": true, "kicked": true}})
	writeJSON(w, 200, map[string]any{"ok": true})
}

// ---- client update ----

type updateInfo struct {
	ID        int64  `json:"id"`
	Version   string `json:"version"`
	FileName  string `json:"file_name"`
	Size      int64  `json:"size"`
	SHA256    string `json:"sha256"`
	Notes     string `json:"notes"`
	CreatedAt string `json:"created_at"`
	URL       string `json:"url,omitempty"`
}

func (s *Server) latestUpdate() (*updateInfo, error) {
	var u updateInfo
	err := s.store.db.QueryRow(`SELECT id,version,file_name,size,sha256,notes,created_at FROM updates ORDER BY id DESC LIMIT 1`).Scan(&u.ID, &u.Version, &u.FileName, &u.Size, &u.SHA256, &u.Notes, &u.CreatedAt)
	if err != nil {
		return nil, err
	}
	u.URL = strings.TrimRight(s.cfg.PublicURL, "/") + "/updates/" + u.FileName
	return &u, nil
}

func (s *Server) handleUpdateLatest(w http.ResponseWriter, r *http.Request) {
	u, err := s.latestUpdate()
	if err != nil {
		writeJSON(w, 200, map[string]any{"update": nil})
		return
	}
	writeJSON(w, 200, map[string]any{"update": u})
}
