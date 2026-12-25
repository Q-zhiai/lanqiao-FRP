package play

import (
	"crypto/rand"
	"embed"
	"encoding/hex"
	"fmt"
	"io"
	"net/http"
	"os"
	"path/filepath"
	"regexp"
	"strings"
	"time"
)

//go:embed userweb/*
var userWebFS embed.FS

// serveUserWeb 提供 play.<域名> 的用户端网页（注册/登录/用户工作台，静态 SPA）。
func (s *Server) serveUserWeb(w http.ResponseWriter, r *http.Request) {
	if r.Method != http.MethodGet && r.Method != http.MethodHead {
		http.NotFound(w, r)
		return
	}
	p := strings.TrimPrefix(r.URL.Path, "/")
	if p == "" || p == "index.html" || p == "console" || p == "login" || p == "register" {
		s.serveWebFile(w, r, "index.html")
		return
	}
	if strings.HasPrefix(p, "assets/") {
		s.serveWebFile(w, r, p)
		return
	}
	if p == "favicon.ico" {
		w.WriteHeader(http.StatusNoContent)
		return
	}
	// SPA 兜底
	s.serveWebFile(w, r, "index.html")
}

func (s *Server) serveWebFile(w http.ResponseWriter, r *http.Request, name string) {
	// 优先从磁盘上的 wwwroot/lanqiao-user 读取（PLAY_WEB_DIR 可配置），
	// 方便后台设计工作室与运营直接修改文案/图片后即时生效；磁盘缺失时回退到内嵌资源。
	var data []byte
	var err error
	webDir := strings.TrimSpace(os.Getenv("PLAY_WEB_DIR"))
	if webDir != "" && !strings.Contains(name, "..") {
		clean := filepath.Clean(filepath.FromSlash(name))
		if !filepath.IsAbs(clean) {
			data, err = os.ReadFile(filepath.Join(webDir, clean))
		}
	}
	if len(data) == 0 {
		data, err = userWebFS.ReadFile("userweb/" + name)
	}
	if err != nil {
		http.NotFound(w, r)
		return
	}
	ct := "text/html; charset=utf-8"
	switch {
	case strings.HasSuffix(name, ".css"):
		ct = "text/css; charset=utf-8"
	case strings.HasSuffix(name, ".js"):
		ct = "application/javascript; charset=utf-8"
	case strings.HasSuffix(name, ".svg"):
		ct = "image/svg+xml"
	case strings.HasSuffix(name, ".png"):
		ct = "image/png"
	case strings.HasSuffix(name, ".jpg"), strings.HasSuffix(name, ".jpeg"):
		ct = "image/jpeg"
	case strings.HasSuffix(name, ".ttf"):
		ct = "font/ttf"
	case strings.HasSuffix(name, ".woff2"):
		ct = "font/woff2"
	}
	w.Header().Set("Content-Type", ct)
	if strings.HasSuffix(name, ".html") {
		w.Header().Set("Cache-Control", "no-store")
	} else {
		// 静态资源每次回源校验（避免改版后手机浏览器拿旧 CSS/JS）
		w.Header().Set("Cache-Control", "no-cache, must-revalidate")
	}
	_, _ = w.Write(data)
}

// ---------- 用户资料 ----------

func (s *Server) ensureProfile(uid int64) (bio, avatar string) {
	_ = s.store.db.QueryRow(`SELECT bio, avatar FROM user_profiles WHERE user_id=?`, uid).Scan(&bio, &avatar)
	return
}

func (s *Server) profileView(u *User) map[string]any {
	bio, avatar := s.ensureProfile(u.ID)
	au := ""
	if avatar != "" {
		au = "/avatars/" + avatar
	}
	return map[string]any{
		"id": u.ID, "email": u.Email, "nickname": u.Nickname, "friend_code": u.FriendCode,
		"created_at": u.CreatedAt, "bio": bio, "avatar_url": au,
	}
}

func (s *Server) handleUserProfileGet(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	writeJSON(w, 200, map[string]any{"profile": s.profileView(u)})
}

func (s *Server) handleUserProfileSave(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	var req struct {
		Nickname string `json:"nickname"`
		Bio      string `json:"bio"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	nick := strings.TrimSpace(req.Nickname)
	bio := strings.TrimSpace(req.Bio)
	if len([]rune(bio)) > 100 {
		writeError(w, 400, "简介最多 100 字")
		return
	}
	if nick != "" {
		if len([]rune(nick)) > 20 {
			writeError(w, 400, "昵称最多 20 字")
			return
		}
		if _, err := s.store.db.Exec(`UPDATE users SET nickname=? WHERE id=?`, nick, u.ID); err != nil {
			writeError(w, 500, "保存失败")
			return
		}
		u.Nickname = nick
	}
	now := nowISO()
	_, _ = s.store.db.Exec(`INSERT INTO user_profiles(user_id,bio,updated_at) VALUES(?,?,?)
		ON CONFLICT(user_id) DO UPDATE SET bio=excluded.bio, updated_at=excluded.updated_at`, u.ID, bio, now)
	writeJSON(w, 200, map[string]any{"profile": s.profileView(u)})
}

var avatarExtRe = regexp.MustCompile(`^[0-9]+\.[a-z]+$`)

func (s *Server) avatarsDir() string { return filepath.Join(s.cfg.DataDir, "avatars") }

// handleUserAvatarUpload：multipart 字段 file，≤512KB，png/jpg/webp。
func (s *Server) handleUserAvatarUpload(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	if err := r.ParseMultipartForm(2 << 20); err != nil {
		writeError(w, 400, "上传格式不正确")
		return
	}
	file, _, err := r.FormFile("file")
	if err != nil {
		writeError(w, 400, "没有选择图片")
		return
	}
	defer file.Close()
	data, err := io.ReadAll(io.LimitReader(file, (512<<10)+1))
	if err != nil || len(data) == 0 {
		writeError(w, 400, "读取图片失败")
		return
	}
	if len(data) > 512<<10 {
		writeError(w, 400, "头像图片不能超过 512KB")
		return
	}
	ct := http.DetectContentType(data)
	ext := ""
	switch ct {
	case "image/png":
		ext = "png"
	case "image/jpeg":
		ext = "jpg"
	case "image/webp":
		ext = "webp"
	}
	if ext == "" {
		writeError(w, 400, "只支持 png / jpg / webp 图片")
		return
	}
	if err := os.MkdirAll(s.avatarsDir(), 0755); err != nil {
		writeError(w, 500, "保存失败")
		return
	}
	// 清掉旧头像
	if _, old := s.ensureProfile(u.ID); old != "" {
		_ = os.Remove(filepath.Join(s.avatarsDir(), old))
	}
	name := fmt.Sprintf("%d.%s", u.ID, ext)
	if err := os.WriteFile(filepath.Join(s.avatarsDir(), name), data, 0644); err != nil {
		writeError(w, 500, "保存失败")
		return
	}
	now := nowISO()
	_, _ = s.store.db.Exec(`INSERT INTO user_profiles(user_id,avatar,updated_at) VALUES(?,?,?)
		ON CONFLICT(user_id) DO UPDATE SET avatar=excluded.avatar, updated_at=excluded.updated_at`, u.ID, name, now)
	writeJSON(w, 200, map[string]any{"profile": s.profileView(u)})
}

// handleAvatarGet：公开读头像 /avatars/<uid>.<ext>（GET /avatars/{file}）。
func (s *Server) handleAvatarGet(w http.ResponseWriter, r *http.Request) {
	name := r.PathValue("file")
	if !avatarExtRe.MatchString(name) {
		writeError(w, 404, "not found")
		return
	}
	p := filepath.Join(s.avatarsDir(), name)
	data, err := os.ReadFile(p)
	if err != nil {
		writeError(w, 404, "not found")
		return
	}
	ct := "image/png"
	if strings.HasSuffix(name, ".jpg") {
		ct = "image/jpeg"
	} else if strings.HasSuffix(name, ".webp") {
		ct = "image/webp"
	}
	w.Header().Set("Content-Type", ct)
	w.Header().Set("Cache-Control", "public, max-age=86400")
	_, _ = w.Write(data)
}

// ---------- 用户的 FRP 隧道 ----------

func (s *Server) handleUserTunnels(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	s.writeUserTunnels(w, u.ID)
}

func (s *Server) writeUserTunnels(w http.ResponseWriter, uid int64) {
	rows, err := s.store.db.Query(`SELECT id,name,node,created_at FROM frp_tunnels WHERE user_id=? ORDER BY id`, uid)
	if err != nil {
		writeError(w, 500, "查询失败")
		return
	}
	type ruleV struct {
		ID         int64  `json:"id"`
		TunnelID   int64  `json:"tunnel_id"`
		Type       string `json:"type"`
		Name       string `json:"name"`
		LocalIP    string `json:"local_ip"`
		LocalPort  int    `json:"local_port"`
		RemotePort int    `json:"remote_port"`
		Domain     string `json:"domain"`
		CreatedAt  string `json:"created_at"`
	}
	type tunV struct {
		ID        int64   `json:"id"`
		Name      string  `json:"name"`
		Node      string  `json:"node"`
		CreatedAt string  `json:"created_at"`
		Rules     []ruleV `json:"rules"`
	}
	tuns := []tunV{}
	idx := map[int64]int{}
	for rows.Next() {
		var t tunV
		_ = rows.Scan(&t.ID, &t.Name, &t.Node, &t.CreatedAt)
		t.Rules = []ruleV{}
		idx[t.ID] = len(tuns)
		tuns = append(tuns, t)
	}
	rows.Close()
	rrows, err := s.store.db.Query(`SELECT id,tunnel_id,type,name,local_ip,local_port,remote_port,domain,created_at FROM frp_rules WHERE user_id=? ORDER BY id`, uid)
	if err == nil {
		for rrows.Next() {
			var rv ruleV
			_ = rrows.Scan(&rv.ID, &rv.TunnelID, &rv.Type, &rv.Name, &rv.LocalIP, &rv.LocalPort, &rv.RemotePort, &rv.Domain, &rv.CreatedAt)
			if i, ok := idx[rv.TunnelID]; ok {
				tuns[i].Rules = append(tuns[i].Rules, rv)
			}
		}
		rrows.Close()
	}
	writeJSON(w, 200, map[string]any{
		"tunnels":   tuns,
		"limits":    map[string]any{"tunnels": 2, "rules_per_tunnel": 10},
		"node":      s.cfg.FrpNodeName,
		"root_domain": strings.TrimPrefix(s.cfg.FrpRootDomain, "."),
		"server":    s.cfg.FrpServerAddr,
		"server_port": s.cfg.FrpServerPort,
	})
}

func (s *Server) handleUserTunnelCreate(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	var req struct {
		Name string `json:"name"`
	}
	_ = decodeJSON(r, &req)
	name := strings.TrimSpace(req.Name)
	if name == "" {
		name = fmt.Sprintf("我的隧道 %d", time.Now().Unix()%10000)
	}
	if len([]rune(name)) > 30 {
		writeError(w, 400, "隧道名称最多 30 字")
		return
	}
	var n int
	_ = s.store.db.QueryRow(`SELECT COUNT(*) FROM frp_tunnels WHERE user_id=?`, u.ID).Scan(&n)
	if n >= 2 {
		writeError(w, 400, "最多只能创建 2 个主隧道")
		return
	}
	node := s.cfg.FrpNodeName
	if node == "" {
		node = "主节点"
	}
	if _, err := s.store.db.Exec(`INSERT INTO frp_tunnels(user_id,name,node,created_at) VALUES(?,?,?,?)`, u.ID, name, node, nowISO()); err != nil {
		writeError(w, 500, "创建失败")
		return
	}
	s.writeUserTunnels(w, u.ID)
}

func (s *Server) handleUserTunnelDelete(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	id, _ := parseID(r.PathValue("id"))
	var owner int64
	if err := s.store.db.QueryRow(`SELECT user_id FROM frp_tunnels WHERE id=?`, id).Scan(&owner); err != nil || owner != u.ID {
		writeError(w, 404, "隧道不存在")
		return
	}
	_, _ = s.store.db.Exec(`DELETE FROM frp_rules WHERE tunnel_id=?`, id)
	_, _ = s.store.db.Exec(`DELETE FROM frp_tunnels WHERE id=?`, id)
	s.writeUserTunnels(w, u.ID)
}

func (s *Server) handleUserTunnelConfig(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	id, _ := parseID(r.PathValue("id"))
	var name, node string
	if err := s.store.db.QueryRow(`SELECT name,node FROM frp_tunnels WHERE id=? AND user_id=?`, id, u.ID).Scan(&name, &node); err != nil {
		writeError(w, 404, "隧道不存在")
		return
	}
	rows, err := s.store.db.Query(`SELECT id,type,name,local_ip,local_port,remote_port,domain FROM frp_rules WHERE tunnel_id=? AND user_id=? ORDER BY id`, id, u.ID)
	if err != nil {
		writeError(w, 500, "查询失败")
		return
	}
	var b strings.Builder
	fmt.Fprintf(&b, "# 岚桥 LANQIAO · 用户隧道「%s」的 frpc 配置（frpc 0.52+ / 0.72 通用 TOML）\n", name)
	fmt.Fprintf(&b, "# 用法：保存为 frpc.toml，然后用 frpc -c frpc.toml 运行（frpc 下载见 https://github.com/fatedier/frp/releases）\n")
	fmt.Fprintf(&b, "serverAddr = %q\n", s.cfg.FrpServerAddr)
	fmt.Fprintf(&b, "serverPort = %d\n", s.cfg.FrpServerPort)
	fmt.Fprintf(&b, "loginFailExit = false\n")
	fmt.Fprintf(&b, "auth.method = \"token\"\n")
	fmt.Fprintf(&b, "auth.token = %q\n", s.cfg.FrpToken)
	fmt.Fprintf(&b, "transport.tls.enable = true\n")
	for rows.Next() {
		var rid int64
		var typ, rn, lip, domain string
		var lp, rp int
		_ = rows.Scan(&rid, &typ, &rn, &lip, &lp, &rp, &domain)
		fmt.Fprintf(&b, "\n[[proxies]]\n")
		fmt.Fprintf(&b, "name = %q\n", fmt.Sprintf("u%d-t%d-r%d", u.ID, id, rid))
		fmt.Fprintf(&b, "type = %q\n", typ)
		fmt.Fprintf(&b, "localIP = %q\n", lip)
		fmt.Fprintf(&b, "localPort = %d\n", lp)
		switch typ {
		case "http":
			fmt.Fprintf(&b, "customDomains = [%q]\n", domain)
		case "tcp", "udp":
			fmt.Fprintf(&b, "remotePort = %d\n", rp)
		}
	}
	rows.Close()
	writeJSON(w, 200, map[string]any{"config": b.String(), "name": name, "node": node})
}

var subRe = regexp.MustCompile(`^[a-z0-9]([a-z0-9-]{0,20}[a-z0-9])?$`)
var ipRe = regexp.MustCompile(`^[0-9a-zA-Z.:\-]+$`)

func (s *Server) handleUserRuleCreate(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	tid, _ := parseID(r.PathValue("id"))
	var owner int64
	if err := s.store.db.QueryRow(`SELECT user_id FROM frp_tunnels WHERE id=?`, tid).Scan(&owner); err != nil || owner != u.ID {
		writeError(w, 404, "隧道不存在")
		return
	}
	var req struct {
		Type       string `json:"type"`
		Name       string `json:"name"`
		LocalIP    string `json:"local_ip"`
		LocalPort  int    `json:"local_port"`
		RemotePort int    `json:"remote_port"`
		Domain     string `json:"domain"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	typ := strings.ToLower(strings.TrimSpace(req.Type))
	if typ != "http" && typ != "tcp" && typ != "udp" {
		writeError(w, 400, "映射类型只支持 http / tcp / udp")
		return
	}
	name := strings.TrimSpace(req.Name)
	if name == "" {
		name = map[string]string{"http": "网页映射", "tcp": "TCP 映射", "udp": "UDP 映射"}[typ]
	}
	if len([]rune(name)) > 24 {
		writeError(w, 400, "映射名称最多 24 字")
		return
	}
	lip := strings.TrimSpace(req.LocalIP)
	if lip == "" {
		lip = "127.0.0.1"
	}
	if !ipRe.MatchString(lip) || len(lip) > 60 {
		writeError(w, 400, "本机地址格式不正确（如 127.0.0.1 或 192.168.1.10）")
		return
	}
	if req.LocalPort < 1 || req.LocalPort > 65535 {
		writeError(w, 400, "本地端口需为 1–65535")
		return
	}
	var cnt int
	_ = s.store.db.QueryRow(`SELECT COUNT(*) FROM frp_rules WHERE tunnel_id=?`, tid).Scan(&cnt)
	if cnt >= 10 {
		writeError(w, 400, "每个隧道最多 10 条映射")
		return
	}
	var rp int
	var domain string
	if typ == "http" {
		d := strings.ToLower(strings.TrimSpace(req.Domain))
		root := strings.TrimPrefix(strings.ToLower(s.cfg.FrpRootDomain), ".")
		if d == "" {
			writeError(w, 400, "请填写子域名（如 mygame，或完整 mygame.example.com）")
			return
		}
		if !strings.Contains(d, ".") {
			if root == "" {
				writeError(w, 400, "平台未配置根域名，请填写完整域名")
				return
			}
			d = d + "." + root
		}
		if root != "" && !strings.HasSuffix(d, "."+root) {
			writeError(w, 400, "目前只支持平台子域名（*."+root+"），自定义域名暂未开放")
			return
		}
		sub := strings.TrimSuffix(d, "."+root)
		if root == "" {
			sub = d
		}
		if !subRe.MatchString(sub) {
			writeError(w, 400, "子域名只能用小写字母、数字和 -")
			return
		}
		var used int
		_ = s.store.db.QueryRow(`SELECT COUNT(*) FROM frp_rules WHERE type='http' AND lower(domain)=?`, d).Scan(&used)
		if used > 0 {
			writeError(w, 400, "这个域名已被使用")
			return
		}
		// 已被管理端(隧道/映射)占用的域名：问主面板的 TLS ask（200 = 已被占用）
		if s.cfg.PanelInternalURL != "" {
			req2, _ := http.NewRequest("GET", strings.TrimRight(s.cfg.PanelInternalURL, "/")+"/api/tls/ask?domain="+urlQuery(d), nil)
			if resp, err := http.DefaultClient.Do(req2); err == nil {
				resp.Body.Close()
				if resp.StatusCode == 200 {
					writeError(w, 400, "这个域名已被平台占用，换一个子域名")
					return
				}
			}
		}
		domain = d
	} else {
		rp = req.RemotePort
		if rp == 0 {
			for i := 0; i < 60; i++ {
				cand := 20000 + randInt(10000)
				var used int
				_ = s.store.db.QueryRow(`SELECT COUNT(*) FROM frp_rules WHERE remote_port=?`, cand).Scan(&used)
				if used == 0 {
					rp = cand
					break
				}
			}
			if rp == 0 {
				writeError(w, 500, "分配远程端口失败，请手动填写")
				return
			}
		}
		if rp < 20000 || rp > 29999 {
			writeError(w, 400, "远程端口需在 20000–29999 之间")
			return
		}
		var used int
		_ = s.store.db.QueryRow(`SELECT COUNT(*) FROM frp_rules WHERE type=? AND remote_port=?`, typ, rp).Scan(&used)
		if used > 0 {
			writeError(w, 400, "这个远程端口已被使用")
			return
		}
	}
	if _, err := s.store.db.Exec(`INSERT INTO frp_rules(tunnel_id,user_id,type,name,local_ip,local_port,remote_port,domain,created_at) VALUES(?,?,?,?,?,?,?,?,?)`,
		tid, u.ID, typ, name, lip, req.LocalPort, rp, domain, nowISO()); err != nil {
		writeError(w, 500, "创建失败")
		return
	}
	s.writeUserTunnels(w, u.ID)
}

func (s *Server) handleUserRuleDelete(w http.ResponseWriter, r *http.Request, u *User, tok string) {
	id, _ := parseID(r.PathValue("id"))
	res, err := s.store.db.Exec(`DELETE FROM frp_rules WHERE id=? AND user_id=?`, id, u.ID)
	if err != nil {
		writeError(w, 500, "删除失败")
		return
	}
	if n, _ := res.RowsAffected(); n == 0 {
		writeError(w, 404, "映射不存在")
		return
	}
	s.writeUserTunnels(w, u.ID)
}

// handleTLSAskInternal：给主面板（lanqiao）的 handleTLSAsk 查「用户 HTTP 域名是否合法」用（仅本机）。
func (s *Server) handleTLSAskInternal(w http.ResponseWriter, r *http.Request) {
	host, _, _ := strings.Cut(r.RemoteAddr, ":")
	if host != "127.0.0.1" && host != "::1" && host != "[::1]" {
		writeError(w, 403, "forbidden")
		return
	}
	d := strings.ToLower(strings.TrimSpace(r.URL.Query().Get("domain")))
	if d == "" {
		writeError(w, 404, "not found")
		return
	}
	var n int
	_ = s.store.db.QueryRow(`SELECT COUNT(*) FROM frp_rules WHERE type='http' AND lower(domain)=?`, d).Scan(&n)
	if n > 0 {
		writeJSON(w, 200, map[string]bool{"ok": true})
		return
	}
	writeError(w, 404, "not found")
}

func randInt(n int) int {
	if n <= 0 {
		return 0
	}
	b := make([]byte, 2)
	_, _ = rand.Read(b)
	return int(b[0])<<8%n + int(b[1])%n
}

func randHexN(n int) string {
	b := make([]byte, (n+1)/2)
	_, _ = rand.Read(b)
	return hex.EncodeToString(b)[:n]
}

func urlQuery(s string) string {
	r := strings.NewReplacer("%", "%25", " ", "%20", "&", "%26", "+", "%2B", "#", "%23")
	return r.Replace(s)
}
