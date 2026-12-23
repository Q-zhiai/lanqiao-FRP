package api

import (
	"net/http"
	"net/url"
	"strings"

	"lanqiao/internal/agentcfg"
	"lanqiao/internal/store"
)

// agentTunnel validates id+key and returns the main tunnel, or nil.
func (s *Server) agentTunnel(r *http.Request) *store.Tunnel {
	id := r.URL.Query().Get("id")
	key := r.URL.Query().Get("key")
	if id == "" || key == "" {
		return nil
	}
	t, err := s.store.GetTunnel(id)
	if err != nil {
		return nil
	}
	if !constantTimeEqual(t.AgentKey, key) {
		return nil
	}
	return t
}

func (s *Server) agentcfgConfig(r *http.Request) agentcfg.Config {
	st := s.resolvedSettings()
	port := s.cfg.FrpsServerPort
	if port <= 0 || port > 65535 {
		port = 7000
	}
	return agentcfg.Config{
		PublicHost:     st.PublicHost,
		ServerPort:     port,
		FrpsToken:      s.cfg.FrpsToken,
		ClientDownload: st.ClientDownloadURL,
		PanelBaseURL:   s.panelBase(r),
		Domain:         st.Domain,
	}
}

func (s *Server) handleAgentConfig(w http.ResponseWriter, r *http.Request) {
	t := s.agentTunnel(r)
	if t == nil {
		writeError(w, http.StatusUnauthorized, "bad_agent", "主隧道或密钥无效")
		return
	}
	rules, err := s.store.ListRulesByTunnel(t.ID)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "读取映射失败")
		return
	}
	content := s.tunnelConfig(t, rules, r)
	w.Header().Set("Content-Type", "text/plain; charset=utf-8")
	w.Header().Set("X-Config-Hash", agentcfg.ConfigHash(content))
	w.Header().Set("Cache-Control", "no-store")
	w.WriteHeader(http.StatusOK)
	_, _ = w.Write([]byte(content))
}

func (s *Server) handleInstallScript(w http.ResponseWriter, r *http.Request) {
	t := s.agentTunnel(r)
	if t == nil {
		writeError(w, http.StatusUnauthorized, "bad_agent", "主隧道或密钥无效")
		return
	}
	script := agentcfg.InstallScript(s.agentcfgConfig(r), t.ID, t.AgentKey)
	w.Header().Set("Content-Type", "text/x-shellscript; charset=utf-8")
	w.Header().Set("Cache-Control", "no-store")
	w.WriteHeader(http.StatusOK)
	_, _ = w.Write([]byte(script))
}

func (s *Server) handleInstallScriptWindows(w http.ResponseWriter, r *http.Request) {
	t := s.agentTunnel(r)
	if t == nil {
		writeError(w, http.StatusUnauthorized, "bad_agent", "主隧道或密钥无效")
		return
	}
	script := agentcfg.InstallScriptWindows(s.agentcfgConfig(r), t.ID, t.AgentKey)
	w.Header().Set("Content-Type", "text/plain; charset=utf-8")
	w.Header().Set("Cache-Control", "no-store")
	w.WriteHeader(http.StatusOK)
	_, _ = w.Write([]byte(script))
}

// handleTLSAsk validates whether a requested domain belongs to any enabled
// HTTP rule (platform subdomain or custom domain), for Caddy on-demand TLS.
func (s *Server) handleTLSAsk(w http.ResponseWriter, r *http.Request) {
	domain := normalizeDomain(r.URL.Query().Get("domain"))
	if domain == "" {
		writeError(w, http.StatusNotFound, "not_found", "域名不存在")
		return
	}
	rules, err := s.store.ListRules()
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "读取映射失败")
		return
	}
	// 面板域名也允许签发：Caddy 的 :443 兜底策略会把面板站点纳入 on-demand，
	// 不允许的话面板自己反而拿不到证书。
	if pd := s.resolvedSettings().PanelDomain(); pd != "" && strings.EqualFold(pd, domain) {
		writeJSON(w, http.StatusOK, map[string]bool{"ok": true})
		return
	}
	for _, rl := range rules {
		if rl.Type == "http" && rl.Enabled && strings.EqualFold(rl.Domain, domain) {
			writeJSON(w, http.StatusOK, map[string]bool{"ok": true})
			return
		}
	}
	// 用户端（play.<域名>）创建的用户 HTTP 映射：问一下联机服务端（playd 的 frp_rules）
	if base := strings.TrimRight(s.cfg.PlayAdminURL, "/"); base != "" {
		req, _ := http.NewRequest("GET", base+"/api/internal/tls-ask?domain="+url.QueryEscape(domain), nil)
		if resp, err := http.DefaultClient.Do(req); err == nil {
			resp.Body.Close()
			if resp.StatusCode == http.StatusOK {
				writeJSON(w, http.StatusOK, map[string]bool{"ok": true})
				return
			}
		}
	}
	writeError(w, http.StatusNotFound, "not_found", "域名不存在")
}
