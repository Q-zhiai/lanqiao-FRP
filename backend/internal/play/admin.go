package play

import (
	"crypto/rand"
	"crypto/sha256"
	"crypto/tls"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"net/smtp"
	"os"
	"path/filepath"
	"strings"
	"time"
)

func jsonUnmarshal(b []byte, v any) error { return json.Unmarshal(b, v) }

// ---- SMTP（邮箱验证码，可选） ----

type SMTPConfig struct {
	Host string
	Port int
	User string
	Pass string
	From string
	Mode string // "ssl"（默认，465）| "starttls"（587）
}

func (c SMTPConfig) Enabled() bool { return c.Host != "" && c.From != "" }

func (c SMTPConfig) send(to, subject, body string) error {
	if !c.Enabled() {
		return fmt.Errorf("smtp not configured")
	}
	msg := "From: " + c.From + "\r\nTo: " + to + "\r\nSubject: " + subject + "\r\nMIME-Version: 1.0\r\nContent-Type: text/plain; charset=UTF-8\r\nContent-Transfer-Encoding: 8bit\r\n\r\n" + body + "\r\n"
	return c.sendRaw(to, []byte(msg))
}

// sendRaw 通过已配置的 SMTP（465 SSL / 其它端口 STARTTLS）投递一封原始 MIME 邮件。
func (c SMTPConfig) sendRaw(to string, msg []byte) error {
	fromAddr := c.From
	if i := strings.LastIndexByte(fromAddr, '<'); i >= 0 {
		fromAddr = strings.TrimSuffix(strings.TrimSpace(fromAddr[i+1:]), ">")
	}
	port := c.Port
	if port == 0 {
		port = 465
	}
	addr := fmt.Sprintf("%s:%d", c.Host, port)
	var auth smtp.Auth
	if c.User != "" {
		auth = smtp.PlainAuth("", c.User, c.Pass, c.Host)
	}
	if port == 465 || strings.EqualFold(c.Mode, "ssl") {
		conn, err := tls.Dial("tcp", addr, &tls.Config{ServerName: c.Host})
		if err != nil {
			return err
		}
		cl, err := smtp.NewClient(conn, c.Host)
		if err != nil {
			conn.Close()
			return err
		}
		defer cl.Close()
		if auth != nil {
			if ok, _ := cl.Extension("AUTH"); ok {
				if err := cl.Auth(auth); err != nil {
					return err
				}
			}
		}
		if err := cl.Mail(fromAddr); err != nil {
			return err
		}
		if err := cl.Rcpt(to); err != nil {
			return err
		}
		w, err := cl.Data()
		if err != nil {
			return err
		}
		if _, err := w.Write(msg); err != nil {
			return err
		}
		if err := w.Close(); err != nil {
			return err
		}
		return cl.Quit()
	}
	return smtp.SendMail(addr, auth, fromAddr, []string{to}, msg)
}

func sixDigits() string {
	b := make([]byte, 3)
	_, _ = rand.Read(b)
	n := int(b[0])<<16 | int(b[1])<<8 | int(b[2])
	return fmt.Sprintf("%06d", n%1000000)
}

func (s *Server) handleSendCode(w http.ResponseWriter, r *http.Request) {
	var req struct {
		Email string `json:"email"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	email := normalizeEmail(req.Email)
	if !emailValid(email) {
		writeError(w, 400, "请输入有效的邮箱地址")
		return
	}
	if !s.cfg.SMTP.Enabled() {
		writeError(w, 400, "当前未配置邮件服务，注册不需要验证码；直接填写邮箱和密码即可注册。")
		return
	}
	if _, err := s.store.UserByEmail(email); err == nil {
		writeError(w, 409, "该邮箱已注册，请直接登录")
		return
	}
	code := sixDigits()
	_, _ = s.store.db.Exec(`INSERT INTO email_codes(email,code,expires_at) VALUES(?,?,?) ON CONFLICT(email) DO UPDATE SET code=excluded.code, expires_at=excluded.expires_at`,
		email, code, time.Now().UTC().Add(10*time.Minute).Format(time.RFC3339))
	if err := s.cfg.SMTP.sendVerify(email, "register", code); err != nil {
		s.log.Error("send code", "err", err)
		writeError(w, 502, "验证码邮件发送失败，请稍后重试")
		return
	}
	writeJSON(w, 200, map[string]any{"ok": true})
}

func (s *Server) verifyEmailCode(email, code string) bool {
	if code == "" {
		return false
	}
	var stored, exp string
	if err := s.store.db.QueryRow(`SELECT code,expires_at FROM email_codes WHERE email=?`, email).Scan(&stored, &exp); err != nil {
		return false
	}
	t, err := time.Parse(time.RFC3339, exp)
	if err != nil || time.Now().After(t) {
		return false
	}
	if stored != code {
		return false
	}
	_, _ = s.store.db.Exec(`DELETE FROM email_codes WHERE email=?`, email)
	return true
}

// ---- admin ----

func (s *Server) adminAuth(next http.HandlerFunc) http.HandlerFunc {
	return func(w http.ResponseWriter, r *http.Request) {
		tok := bearer(r)
		s.mu.Lock()
		exp, ok := s.adminTokens[tok]
		if ok && time.Now().After(exp) {
			delete(s.adminTokens, tok)
			ok = false
		}
		s.mu.Unlock()
		if !ok || tok == "" {
			writeError(w, 401, "管理端未登录或登录已过期")
			return
		}
		next(w, r)
	}
}

func (s *Server) handleAdminLogin(w http.ResponseWriter, r *http.Request) {
	var req struct {
		Password string `json:"password"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	if s.cfg.AdminPassword == "" {
		writeError(w, 500, "服务端未配置管理密码")
		return
	}
	if req.Password != s.cfg.AdminPassword {
		time.Sleep(600 * time.Millisecond)
		writeError(w, 401, "管理密码不正确")
		return
	}
	tok := randHex(24)
	s.mu.Lock()
	s.adminTokens[tok] = time.Now().Add(12 * time.Hour)
	s.mu.Unlock()
	writeJSON(w, 200, map[string]any{"token": tok})
}

func (s *Server) handleAdminOverview(w http.ResponseWriter, r *http.Request) {
	var users, banned, openRooms, totalRooms int
	_ = s.store.db.QueryRow(`SELECT COUNT(*) FROM users`).Scan(&users)
	_ = s.store.db.QueryRow(`SELECT COUNT(*) FROM users WHERE banned=1`).Scan(&banned)
	_ = s.store.db.QueryRow(`SELECT COUNT(*) FROM rooms WHERE closed=0`).Scan(&openRooms)
	_ = s.store.db.QueryRow(`SELECT COUNT(*) FROM rooms`).Scan(&totalRooms)
	s.mu.Lock()
	online := len(s.presence)
	s.mu.Unlock()
	s.relayMu.Lock()
	activeRelays := len(s.relays)
	s.relayMu.Unlock()
	upd, _ := s.latestUpdate()
	var connsTotal, servedTotal, bytesTotal int64
	_ = s.store.db.QueryRow(`SELECT COALESCE(SUM(connections),0), COALESCE(SUM(connections_served),0), COALESCE(SUM(bytes_up+bytes_down),0) FROM usage`).Scan(&connsTotal, &servedTotal, &bytesTotal)
	writeJSON(w, 200, map[string]any{
		"users": users, "banned": banned, "online": online, "open_rooms": openRooms, "total_rooms": totalRooms,
		"active_relays": activeRelays, "latest_update": upd, "time": time.Now().UTC().Format(time.RFC3339),
		"connections_total": connsTotal, "connections_served_total": servedTotal, "bytes_total": bytesTotal,
	})
}

func (s *Server) handleAdminUsers(w http.ResponseWriter, r *http.Request) {
	q := strings.TrimSpace(r.URL.Query().Get("q"))
	rows, err := s.store.db.Query(`SELECT u.id,u.email,u.nickname,u.friend_code,u.created_at,u.banned,
		COALESCE(us.last_seen,''), COALESCE(us.connections,0), COALESCE(us.connections_served,0),
		COALESCE(us.bytes_up,0), COALESCE(us.bytes_down,0), COALESCE(us.bytes_served,0),
		(SELECT COUNT(*) FROM rooms r WHERE r.host_id=u.id)
		FROM users u LEFT JOIN usage us ON us.user_id=u.id
		WHERE (?='' OR u.email LIKE ? OR u.nickname LIKE ? OR u.friend_code LIKE ?)
		ORDER BY u.id DESC LIMIT 500`, q, "%"+q+"%", "%"+q+"%", "%"+q+"%")
	if err != nil {
		writeError(w, 500, "查询失败")
		return
	}
	defer rows.Close()
	online := s.presenceIDs()
	out := []map[string]any{}
	for rows.Next() {
		var id, conns, served, up, down, bserved int64
		var email, nick, code, created, lastSeen string
		var banned, roomsCreated int
		if err := rows.Scan(&id, &email, &nick, &code, &created, &banned, &lastSeen, &conns, &served, &up, &down, &bserved, &roomsCreated); err != nil {
			continue
		}
		out = append(out, map[string]any{
			"id": id, "email": email, "nickname": nick, "friend_code": code, "created_at": created,
			"banned": banned != 0, "online": online[id], "last_seen": lastSeen,
			"connections": conns, "connections_served": served, "rooms_created": roomsCreated,
			"bytes_up": up, "bytes_down": down, "bytes_served": bserved, "bytes_total": up + down,
		})
	}
	writeJSON(w, 200, map[string]any{"users": out})
}

func (s *Server) handleAdminBan(w http.ResponseWriter, r *http.Request) {
	id, err := parseID(r.PathValue("id"))
	if err != nil {
		writeError(w, 400, "参数不正确")
		return
	}
	var req struct {
		Banned bool `json:"banned"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	v := 0
	if req.Banned {
		v = 1
	}
	if _, err := s.store.db.Exec(`UPDATE users SET banned=? WHERE id=?`, v, id); err != nil {
		writeError(w, 500, "操作失败")
		return
	}
	if req.Banned {
		_, _ = s.store.db.Exec(`DELETE FROM sessions WHERE user_id=?`, id)
	}
	writeJSON(w, 200, map[string]any{"ok": true})
}

func (s *Server) handleAdminRooms(w http.ResponseWriter, r *http.Request) {
	rows, err := s.store.db.Query(`SELECT r.code,r.name,r.game,r.max_players,r.host_id,u.nickname,u.email,r.created_at,r.closed,
		(SELECT COUNT(*) FROM room_members m WHERE m.room_code=r.code)
		FROM rooms r LEFT JOIN users u ON u.id=r.host_id ORDER BY r.closed ASC, r.created_at DESC LIMIT 100`)
	if err != nil {
		writeError(w, 500, "查询失败")
		return
	}
	defer rows.Close()
	s.relayMu.Lock()
	relayCodes := map[string]bool{}
	for c, rr := range s.relays {
		rr.mu.Lock()
		if rr.host != nil {
			relayCodes[c] = true
		}
		rr.mu.Unlock()
	}
	s.relayMu.Unlock()
	out := []map[string]any{}
	for rows.Next() {
		var code, name, game, hostNick, hostEmail, created string
		var max, count, closed int
		var hostID int64
		if err := rows.Scan(&code, &name, &game, &max, &hostID, &hostNick, &hostEmail, &created, &closed, &count); err != nil {
			continue
		}
		out = append(out, map[string]any{"code": code, "name": name, "game": game, "max_players": max, "host_id": hostID, "host_nickname": hostNick, "host_email": hostEmail, "created_at": created, "closed": closed != 0, "members": count, "relay_online": relayCodes[code]})
	}
	writeJSON(w, 200, map[string]any{"rooms": out})
}

func (s *Server) handleAdminCloseRoom(w http.ResponseWriter, r *http.Request) {
	code := strings.ToUpper(strings.TrimSpace(r.PathValue("code")))
	var hostID int64
	if err := s.store.db.QueryRow(`SELECT host_id FROM rooms WHERE code=? AND closed=0`, code).Scan(&hostID); err != nil {
		writeError(w, 404, "房间不存在或已关闭")
		return
	}
	_ = s.leaveRoom(code, hostID)
	writeJSON(w, 200, map[string]any{"ok": true})
}

func (s *Server) handleAdminUpdates(w http.ResponseWriter, r *http.Request) {
	rows, err := s.store.db.Query(`SELECT id,version,file_name,size,sha256,notes,created_at FROM updates ORDER BY id DESC LIMIT 50`)
	if err != nil {
		writeError(w, 500, "查询失败")
		return
	}
	defer rows.Close()
	out := []updateInfo{}
	for rows.Next() {
		var u updateInfo
		if err := rows.Scan(&u.ID, &u.Version, &u.FileName, &u.Size, &u.SHA256, &u.Notes, &u.CreatedAt); err == nil {
			out = append(out, u)
		}
	}
	writeJSON(w, 200, map[string]any{"updates": out})
}

func safeUpdateName(name string) bool {
	if name == "" || len(name) > 120 || strings.ContainsAny(name, `/\:` ) || strings.Contains(name, "..") {
		return false
	}
	for _, c := range name {
		if !(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '.' || c == '-' || c == '_') {
			return false
		}
	}
	return true
}

func (s *Server) handleAdminUpdateUpload(w http.ResponseWriter, r *http.Request) {
	r.Body = http.MaxBytesReader(w, r.Body, 400<<20)
	if err := r.ParseMultipartForm(32 << 20); err != nil {
		writeError(w, 400, "上传内容过大或格式不正确")
		return
	}
	version := strings.TrimSpace(r.FormValue("version"))
	notes := strings.TrimSpace(r.FormValue("notes"))
	if version == "" {
		writeError(w, 400, "请填写版本号（例如 v0.1.1）")
		return
	}
	file, hdr, err := r.FormFile("file")
	if err != nil {
		writeError(w, 400, "请选择要上传的客户端文件（.exe / .zip）")
		return
	}
	defer file.Close()
	name := filepath.Base(hdr.Filename)
	if !safeUpdateName(name) {
		writeError(w, 400, "文件名包含不支持字符，请改成字母数字-_. 组成的名字（如 LanqiaoPlay-Setup-0.1.1.exe）")
		return
	}
	dir := filepath.Join(s.cfg.DataDir, "updates")
	if err := os.MkdirAll(dir, 0o700); err != nil {
		writeError(w, 500, "无法创建更新目录")
		return
	}
	dst := filepath.Join(dir, name)
	f, err := os.Create(dst)
	if err != nil {
		writeError(w, 500, "无法写入更新文件")
		return
	}
	h := sha256.New()
	n, err := io.Copy(io.MultiWriter(f, h), file)
	f.Close()
	if err != nil {
		_ = os.Remove(dst)
		writeError(w, 500, "保存更新文件失败")
		return
	}
	sum := hex.EncodeToString(h.Sum(nil))
	res, err := s.store.db.Exec(`INSERT INTO updates(version,file_name,size,sha256,notes,created_at) VALUES(?,?,?,?,?,?)`, version, name, n, sum, notes, nowISO())
	if err != nil {
		writeError(w, 500, "记录更新失败")
		return
	}
	id, _ := res.LastInsertId()
	writeJSON(w, 201, map[string]any{"id": id, "version": version, "file_name": name, "size": n, "sha256": sum})
}

func (s *Server) handleAdminUpdatePush(w http.ResponseWriter, r *http.Request) {
	upd, err := s.latestUpdate()
	if err != nil || upd == nil {
		writeError(w, 404, "还没有可推送的客户端版本，请先上传一个版本")
		return
	}
	msg := map[string]any{"t": "update", "update": upd}
	s.mu.Lock()
	n := 0
	for _, conns := range s.presence {
		for wc := range conns {
			n++
			go func(c *wsConn) { _ = c.writeJSON(msg) }(wc)
		}
	}
	s.mu.Unlock()
	writeJSON(w, 200, map[string]any{"ok": true, "version": upd.Version, "pushed": n})
}

func (s *Server) handleUpdateDownload(w http.ResponseWriter, r *http.Request) {
	name := r.PathValue("file")
	if !safeUpdateName(name) {
		writeError(w, 404, "not found")
		return
	}
	p := filepath.Join(s.cfg.DataDir, "updates", name)
	if _, err := os.Stat(p); err != nil {
		writeError(w, 404, "not found")
		return
	}
	w.Header().Set("Cache-Control", "no-store")
	if strings.HasSuffix(strings.ToLower(name), ".exe") {
		w.Header().Set("Content-Disposition", `attachment; filename="`+name+`"`)
	}
	http.ServeFile(w, r, p)
}

// handleAdminPage 内嵌的 Web 管理端（单页，原生 JS）。
func (s *Server) handleAdminPage(w http.ResponseWriter, r *http.Request) {
	w.Header().Set("Content-Type", "text/html; charset=utf-8")
	w.Header().Set("Cache-Control", "no-store")
	_, _ = w.Write([]byte(adminHTML))
}

var adminHTML = adminPageHTML()

func adminPageHTML() string { return adminPage }
