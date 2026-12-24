package play

import (
	"errors"
	"net/http"
	"strings"
	"sync"
	"time"

	"golang.org/x/crypto/bcrypt"
)

// 多种登录方式：邮箱验证码登录 + 忘记密码（邮箱验证码重置）。
// 验证码存放在独立的 auth_codes 表（按 email+purpose 唯一），与注册验证码（email_codes）互不影响。

var (
	authCodeMu     sync.Mutex
	authCodeLast   = map[string]time.Time{}
	authCodesOnce  sync.Once
	errAuthLimited = errors.New("too many requests")
)

func (s *Server) authCodesTable() {
	authCodesOnce.Do(func() {
		_, _ = s.store.db.Exec(`CREATE TABLE IF NOT EXISTS auth_codes (
			email TEXT NOT NULL,
			purpose TEXT NOT NULL,
			code TEXT NOT NULL,
			expires_at TEXT NOT NULL,
			PRIMARY KEY (email, purpose)
		)`)
	})
}

func (s *Server) issueAuthCode(email, purpose string) (string, error) {
	s.authCodesTable()
	key := purpose + ":" + email
	authCodeMu.Lock()
	if t, ok := authCodeLast[key]; ok && time.Since(t) < 60*time.Second {
		authCodeMu.Unlock()
		return "", errAuthLimited
	}
	authCodeMu.Unlock()

	code := sixDigits()
	if _, err := s.store.db.Exec(`INSERT INTO auth_codes(email,purpose,code,expires_at) VALUES(?,?,?,?)
		ON CONFLICT(email,purpose) DO UPDATE SET code=excluded.code, expires_at=excluded.expires_at`,
		email, purpose, code, time.Now().UTC().Add(10*time.Minute).Format(time.RFC3339)); err != nil {
		return "", err
	}

	var subject, body string
	switch purpose {
	case "login":
		subject = "岚桥联机 登录验证码"
		body = "你的岚桥联机登录验证码：" + code + "\n\n10 分钟内有效。如果这不是你本人操作，请忽略这封邮件。\n"
	case "reset":
		subject = "岚桥联机 重置密码验证码"
		body = "你的岚桥联机重置密码验证码：" + code + "\n\n10 分钟内有效。如果这不是你本人操作，请忽略这封邮件，并建议尽快修改密码。\n"
	}
	if err := s.cfg.SMTP.send(email, subject, body); err != nil {
		return "", err
	}
	authCodeMu.Lock()
	authCodeLast[key] = time.Now()
	authCodeMu.Unlock()
	return code, nil
}

func (s *Server) verifyAuthCode(email, purpose, code string) bool {
	if code == "" {
		return false
	}
	s.authCodesTable()
	var stored, exp string
	if err := s.store.db.QueryRow(`SELECT code,expires_at FROM auth_codes WHERE email=? AND purpose=?`, email, purpose).Scan(&stored, &exp); err != nil {
		return false
	}
	t, err := time.Parse(time.RFC3339, exp)
	if err != nil || time.Now().After(t) {
		return false
	}
	if stored != code {
		return false
	}
	_, _ = s.store.db.Exec(`DELETE FROM auth_codes WHERE email=? AND purpose=?`, email, purpose)
	return true
}

// handleSendLoginCode：POST /api/auth/send-login-code {email} —— 给已注册邮箱发登录验证码。
func (s *Server) handleSendLoginCode(w http.ResponseWriter, r *http.Request) {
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
		writeError(w, 400, "当前未配置邮件服务，暂不能用验证码登录，请用密码登录")
		return
	}
	if u, err := s.store.UserByEmail(email); err != nil || u == nil {
		writeError(w, 404, "该邮箱尚未注册，请先注册")
		return
	}
	if _, err := s.issueAuthCode(email, "login"); err != nil {
		if errors.Is(err, errAuthLimited) {
			writeError(w, 429, "发送太频繁了，请 60 秒后再试")
			return
		}
		s.log.Error("send login code", "err", err)
		writeError(w, 502, "验证码邮件发送失败，请稍后重试")
		return
	}
	writeJSON(w, 200, map[string]any{"ok": true})
}

// handleLoginCode：POST /api/auth/login-code {email, code} —— 用邮箱验证码登录（已注册账号）。
func (s *Server) handleLoginCode(w http.ResponseWriter, r *http.Request) {
	var req struct {
		Email string `json:"email"`
		Code  string `json:"code"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	email := normalizeEmail(req.Email)
	code := strings.TrimSpace(req.Code)
	if !emailValid(email) {
		writeError(w, 400, "请输入有效的邮箱地址")
		return
	}
	if code == "" {
		writeError(w, 400, "请输入邮箱验证码")
		return
	}
	if !s.verifyAuthCode(email, "login", code) {
		writeError(w, 400, "验证码不正确或已过期")
		return
	}
	u, err := s.store.UserByEmail(email)
	if err != nil || u == nil {
		writeError(w, 404, "该邮箱尚未注册，请先注册")
		return
	}
	if u.Banned {
		writeError(w, 403, "账号已被封禁")
		return
	}
	tok := s.newSession(u.ID)
	s.store.TouchUser(u.ID)
	writeJSON(w, 200, map[string]any{"token": tok, "user": u})
}

// handleForgotCode：POST /api/auth/forgot-code {email} —— 忘记密码：发重置验证码。
func (s *Server) handleForgotCode(w http.ResponseWriter, r *http.Request) {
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
		writeError(w, 400, "当前未配置邮件服务，无法通过邮箱找回密码，请联系管理员")
		return
	}
	if u, err := s.store.UserByEmail(email); err != nil || u == nil {
		writeError(w, 404, "该邮箱尚未注册")
		return
	}
	if _, err := s.issueAuthCode(email, "reset"); err != nil {
		if errors.Is(err, errAuthLimited) {
			writeError(w, 429, "发送太频繁了，请 60 秒后再试")
			return
		}
		s.log.Error("send reset code", "err", err)
		writeError(w, 502, "验证码邮件发送失败，请稍后重试")
		return
	}
	writeJSON(w, 200, map[string]any{"ok": true})
}

// handleResetPassword：POST /api/auth/reset-password {email, code, password} —— 重置密码并自动登录。
func (s *Server) handleResetPassword(w http.ResponseWriter, r *http.Request) {
	var req struct {
		Email    string `json:"email"`
		Code     string `json:"code"`
		Password string `json:"password"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, 400, "请求格式不正确")
		return
	}
	email := normalizeEmail(req.Email)
	code := strings.TrimSpace(req.Code)
	if !emailValid(email) {
		writeError(w, 400, "请输入有效的邮箱地址")
		return
	}
	if len(req.Password) < 8 || len(req.Password) > 72 {
		writeError(w, 400, "密码长度需为 8–72 位")
		return
	}
	if code == "" {
		writeError(w, 400, "请输入邮箱验证码")
		return
	}
	if !s.verifyAuthCode(email, "reset", code) {
		writeError(w, 400, "验证码不正确或已过期")
		return
	}
	u, err := s.store.UserByEmail(email)
	if err != nil || u == nil {
		writeError(w, 404, "该邮箱尚未注册")
		return
	}
	hash, err := bcrypt.GenerateFromPassword([]byte(req.Password), bcrypt.DefaultCost)
	if err != nil {
		writeError(w, 500, "内部错误")
		return
	}
	if _, err := s.store.db.Exec(`UPDATE users SET password_hash=? WHERE id=?`, string(hash), u.ID); err != nil {
		s.log.Error("reset password", "err", err)
		writeError(w, 500, "重置密码失败，请稍后重试")
		return
	}
	// 密码已改：让所有旧会话失效，再发一个新会话（自动登录）。
	_, _ = s.store.db.Exec(`DELETE FROM sessions WHERE user_id=?`, u.ID)
	tok := s.newSession(u.ID)
	s.store.TouchUser(u.ID)
	writeJSON(w, 200, map[string]any{"token": tok, "user": u})
}
