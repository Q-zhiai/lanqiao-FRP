package api

import (
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"strings"
	"sync"
	"time"
)

// playAdminProxy 让主面板（frp.fmjj.top）带着现有登录态代理调用联机服务端（lanqiao-play）的 /api/admin/*。
// 浏览器永远拿不到联机管理密码/token：主面板服务端自己向 playd 登录换取 admin token 并缓存。
type playAdminProxy struct {
	mu     sync.Mutex
	token  string
	expiry time.Time
	client *http.Client
}

func newPlayAdminProxy() *playAdminProxy {
	return &playAdminProxy{client: &http.Client{}}
}

func (p *playAdminProxy) getToken(base, password string) (string, error) {
	p.mu.Lock()
	defer p.mu.Unlock()
	// 每次请求都重新登录：playd 的 admin token 存在内存里，playd 重启后旧 token 全部失效；
	// 本机登录只是常数级比对，成本极低，换来的是一直有效的 token。
	body, _ := json.Marshal(map[string]string{"password": password})
	req, err := http.NewRequest(http.MethodPost, strings.TrimRight(base, "/")+"/api/admin/login", strings.NewReader(string(body)))
	if err != nil {
		return "", err
	}
	req.Header.Set("Content-Type", "application/json")
	resp, err := p.client.Do(req)
	if err != nil {
		return "", err
	}
	defer resp.Body.Close()
	if resp.StatusCode != http.StatusOK {
		return "", fmt.Errorf("联机管理端登录失败（HTTP %d），请确认 LQ_PLAY_ADMIN_PASSWORD 与联机服务的管理密码一致", resp.StatusCode)
	}
	var out struct {
		Token string `json:"token"`
	}
	if err := json.NewDecoder(resp.Body).Decode(&out); err != nil || out.Token == "" {
		return "", fmt.Errorf("联机管理端登录返回异常")
	}
	p.token = out.Token
	p.expiry = time.Now().Add(10 * time.Hour)
	return p.token, nil
}

func (p *playAdminProxy) invalidate() {
	p.mu.Lock()
	p.token = ""
	p.expiry = time.Time{}
	p.mu.Unlock()
}

// handlePlayAdminProxy 代理 /api/play-admin/*  →  playd /api/admin/*
func (s *Server) handlePlayAdminProxy(w http.ResponseWriter, r *http.Request) {
	base := strings.TrimRight(s.cfg.PlayAdminURL, "/")
	if base == "" || s.cfg.PlayAdminPassword == "" {
		writeError(w, http.StatusServiceUnavailable, "play_admin_unconfigured", "联机管理未配置：请在 /etc/lanqiao/lanqiao.env 设置 LQ_PLAY_ADMIN_URL / LQ_PLAY_ADMIN_PASSWORD 后重启 lanqiao")
		return
	}
	rest := strings.TrimPrefix(r.URL.Path, "/api/play-admin/")
	if rest == "" || strings.Contains(rest, "..") {
		writeError(w, http.StatusNotFound, "not_found", "接口不存在")
		return
	}
	target := base + "/api/admin/" + rest
	if r.URL.RawQuery != "" {
		target += "?" + r.URL.RawQuery
	}
	for attempt := 0; attempt < 2; attempt++ {
		tok, err := s.play.getToken(base, s.cfg.PlayAdminPassword)
		if err != nil {
			writeError(w, http.StatusBadGateway, "play_admin_unreachable", err.Error())
			return
		}
		req, err := http.NewRequestWithContext(r.Context(), r.Method, target, r.Body)
		if err != nil {
			writeError(w, http.StatusInternalServerError, "internal", "代理请求失败")
			return
		}
		req.Header.Set("Authorization", "Bearer "+tok)
		if ct := r.Header.Get("Content-Type"); ct != "" {
			req.Header.Set("Content-Type", ct)
		}
		resp, err := s.play.client.Do(req)
		if err != nil {
			writeError(w, http.StatusBadGateway, "play_admin_unreachable", "联机服务端不可达（lanqiao-play 是否在运行？）")
			return
		}
		// token 过期：仅幂等方法自动重试一次
		if resp.StatusCode == http.StatusUnauthorized && attempt == 0 && r.Method == http.MethodGet {
			resp.Body.Close()
			s.play.invalidate()
			continue
		}
		if ct := resp.Header.Get("Content-Type"); ct != "" {
			w.Header().Set("Content-Type", ct)
		}
		w.WriteHeader(resp.StatusCode)
		_, _ = io.Copy(w, resp.Body)
		resp.Body.Close()
		return
	}
}
