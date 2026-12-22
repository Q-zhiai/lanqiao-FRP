package api

import (
	"net"
	"net/http"
	"strings"
	"time"

	"lanqiao/internal/store"
)

type loginRequest struct {
	Username string `json:"username"`
	Password string `json:"password"`
}

func (s *Server) handleLogin(w http.ResponseWriter, r *http.Request) {
	var req loginRequest
	if !decodeJSON(w, r, &req) {
		return
	}
	ip := clientIP(r)
	if msg, locked := s.limiter.locked(ip); locked {
		writeError(w, http.StatusTooManyRequests, "rate_limited", msg)
		return
	}

	hash, err := s.store.GetAdminHash()
	if err == store.ErrNotFound {
		writeError(w, http.StatusUnauthorized, "no_admin", "管理员尚未初始化")
		return
	}
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "读取管理员失败")
		return
	}

	if req.Username != "admin" || !checkPassword(hash, req.Password) {
		s.limiter.recordFail(ip)
		writeError(w, http.StatusUnauthorized, "bad_credentials", "用户名或密码错误")
		return
	}

	s.limiter.reset(ip)
	token := s.sessions.create("admin")
	setSessionCookie(w, r, token)
	_ = s.store.CreateAudit("auth", "login", "admin", "管理员登录", "admin")
	writeJSON(w, http.StatusOK, map[string]any{"user": map[string]any{"name": "admin"}})
}

func (s *Server) handleLogout(w http.ResponseWriter, r *http.Request) {
	if c, err := r.Cookie(sessionCookie); err == nil {
		s.sessions.delete(c.Value)
	}
	clearSessionCookie(w, r)
	writeJSON(w, http.StatusOK, map[string]bool{"ok": true})
}

func (s *Server) handleMe(w http.ResponseWriter, r *http.Request) {
	resp := map[string]any{"user": map[string]any{"name": "admin"}}
	if s.cfg.Demo {
		resp["demo"] = true
	}
	writeJSON(w, http.StatusOK, resp)
}

type passwordRequest struct {
	CurrentPassword string `json:"current_password"`
	NewPassword     string `json:"new_password"`
}

func (s *Server) handlePassword(w http.ResponseWriter, r *http.Request) {
	var req passwordRequest
	if !decodeJSON(w, r, &req) {
		return
	}
	if len(req.NewPassword) < 8 || len(req.NewPassword) > 128 {
		writeError(w, http.StatusBadRequest, "invalid_password", "新密码长度需在 8–128 之间")
		return
	}
	hash, err := s.store.GetAdminHash()
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "读取管理员失败")
		return
	}
	if !checkPassword(hash, req.CurrentPassword) {
		writeError(w, http.StatusUnauthorized, "bad_credentials", "当前密码不正确")
		return
	}
	newHash, err := hashPassword(req.NewPassword)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "生成密码哈希失败")
		return
	}
	if err := s.store.SetAdminHash(newHash); err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "保存密码失败")
		return
	}
	_ = s.store.CreateAudit("auth", "change_password", "admin", "管理员修改密码", "admin")
	writeJSON(w, http.StatusOK, map[string]bool{"ok": true})
}

func (s *Server) handleHealth(w http.ResponseWriter, r *http.Request) {
	writeJSON(w, http.StatusOK, map[string]any{
		"ok":   true,
		"time": time.Now().UTC().Format(time.RFC3339),
	})
}

func clientIP(r *http.Request) string {
	if xff := r.Header.Get("X-Forwarded-For"); xff != "" {
		parts := strings.Split(xff, ",")
		if len(parts) > 0 {
			ip := strings.TrimSpace(parts[0])
			if ip != "" {
				return ip
			}
		}
	}
	host, _, err := net.SplitHostPort(r.RemoteAddr)
	if err != nil {
		return r.RemoteAddr
	}
	return host
}
