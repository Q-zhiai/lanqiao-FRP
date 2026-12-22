package api

import (
	"net/http"
	"strings"

	"lanqiao/internal/agentcfg"
	"lanqiao/internal/store"
)

// maxRulesPerTunnel is the soft limit on rules per main tunnel.
const maxRulesPerTunnel = 50

// ---- main tunnels ----

type createTunnelRequest struct {
	Name string `json:"name"`
	Note string `json:"note"`
}

type updateTunnelRequest struct {
	Name    *string `json:"name"`
	Note    *string `json:"note"`
	Enabled *bool   `json:"enabled"`
}

func (s *Server) tunnelRules(id string) (*store.Tunnel, []*store.Rule, error) {
	t, err := s.store.GetTunnel(id)
	if err != nil {
		return nil, nil, err
	}
	rules, err := s.store.ListRulesByTunnel(id)
	if err != nil {
		return nil, nil, err
	}
	return t, rules, nil
}

func (s *Server) handleListTunnels(w http.ResponseWriter, r *http.Request) {
	tunnels, err := s.store.ListTunnels()
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "读取主隧道失败")
		return
	}
	allRules, err := s.store.ListRules()
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "读取映射失败")
		return
	}
	byTunnel := map[string][]*store.Rule{}
	for _, rl := range allRules {
		byTunnel[rl.TunnelID] = append(byTunnel[rl.TunnelID], rl)
	}
	today := s.todayTraffic()
	items := make([]tunnelView, 0, len(tunnels))
	for _, t := range tunnels {
		items = append(items, s.buildTunnelView(t, byTunnel[t.ID], today, false, false, r))
	}
	writeJSON(w, http.StatusOK, map[string]any{"items": items, "total": len(items)})
}

func (s *Server) handleCreateTunnel(w http.ResponseWriter, r *http.Request) {
	var req createTunnelRequest
	if !decodeJSON(w, r, &req) {
		return
	}
	req.Name = strings.TrimSpace(req.Name)
	if !validName(req.Name) {
		writeError(w, http.StatusBadRequest, "invalid_name", "主隧道名称不能为空且不超过 64 字符")
		return
	}
	t := &store.Tunnel{
		ID:       genID("t_"),
		Name:     req.Name,
		Note:     req.Note,
		AgentKey: genAgentKey(),
		Enabled:  true,
	}
	if err := s.store.CreateTunnel(t); err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "创建主隧道失败")
		return
	}
	_ = s.store.CreateAudit("tunnel", "create", t.ID, "创建主隧道 "+t.Name, "admin")
	writeJSON(w, http.StatusCreated, s.buildTunnelView(t, nil, s.todayTraffic(), true, false, r))
}

func (s *Server) handleGetTunnel(w http.ResponseWriter, r *http.Request) {
	t, rules, err := s.tunnelRules(r.PathValue("id"))
	if err != nil {
		writeError(w, http.StatusNotFound, "not_found", "主隧道不存在")
		return
	}
	writeJSON(w, http.StatusOK, s.buildTunnelView(t, rules, s.todayTraffic(), false, true, r))
}

func (s *Server) handleUpdateTunnel(w http.ResponseWriter, r *http.Request) {
	id := r.PathValue("id")
	cur, err := s.store.GetTunnel(id)
	if err != nil {
		writeError(w, http.StatusNotFound, "not_found", "主隧道不存在")
		return
	}
	var req updateTunnelRequest
	if !decodeJSON(w, r, &req) {
		return
	}
	fields := map[string]any{}
	if req.Name != nil {
		name := strings.TrimSpace(*req.Name)
		if !validName(name) {
			writeError(w, http.StatusBadRequest, "invalid_name", "主隧道名称不能为空且不超过 64 字符")
			return
		}
		fields["name"] = name
	}
	if req.Note != nil {
		fields["note"] = *req.Note
	}
	if req.Enabled != nil {
		if *req.Enabled {
			fields["enabled"] = 1
		} else {
			fields["enabled"] = 0
		}
	}
	if len(fields) == 0 {
		rules, _ := s.store.ListRulesByTunnel(id)
		writeJSON(w, http.StatusOK, s.buildTunnelView(cur, rules, s.todayTraffic(), false, false, r))
		return
	}
	if err := s.store.UpdateTunnel(id, fields); err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "更新主隧道失败")
		return
	}
	_ = s.store.CreateAudit("tunnel", "update", id, "更新主隧道 "+cur.Name, "admin")
	updated, rules, err := s.tunnelRules(id)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "读取主隧道失败")
		return
	}
	writeJSON(w, http.StatusOK, s.buildTunnelView(updated, rules, s.todayTraffic(), false, false, r))
}

func (s *Server) handleDeleteTunnel(w http.ResponseWriter, r *http.Request) {
	id := r.PathValue("id")
	t, err := s.store.GetTunnel(id)
	if err != nil {
		writeError(w, http.StatusNotFound, "not_found", "主隧道不存在")
		return
	}
	if err := s.store.DeleteTunnel(id); err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "删除主隧道失败")
		return
	}
	_ = s.store.CreateAudit("tunnel", "delete", id, "删除主隧道 "+t.Name, "admin")
	writeJSON(w, http.StatusOK, map[string]bool{"ok": true})
}

func (s *Server) handleRotateTunnelKey(w http.ResponseWriter, r *http.Request) {
	id := r.PathValue("id")
	t, err := s.store.GetTunnel(id)
	if err != nil {
		writeError(w, http.StatusNotFound, "not_found", "主隧道不存在")
		return
	}
	key := genAgentKey()
	if err := s.store.RotateTunnelKey(id, key); err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "轮换密钥失败")
		return
	}
	_ = s.store.CreateAudit("tunnel", "rotate_key", id, "轮换主隧道 "+t.Name+" 的密钥", "admin")
	t.AgentKey = key
	rules, _ := s.store.ListRulesByTunnel(id)
	writeJSON(w, http.StatusOK, s.buildTunnelView(t, rules, s.todayTraffic(), true, false, r))
}

func (s *Server) handleTunnelAccess(w http.ResponseWriter, r *http.Request) {
	id := r.PathValue("id")
	t, err := s.store.GetTunnel(id)
	if err != nil {
		writeError(w, http.StatusNotFound, "not_found", "主隧道不存在")
		return
	}
	_ = s.store.CreateAudit("tunnel", "view_access", id, "查看主隧道 "+t.Name+" 的接入命令", "admin")
	base := s.panelBase(r)
	writeJSON(w, http.StatusOK, map[string]string{
		"agent_key":   t.AgentKey,
		"install_url": base + "/api/agent/install.sh?id=" + t.ID + "&key=" + t.AgentKey,
		"config_url":  base + "/api/tunnels/" + t.ID + "/config",
	})
}

// safeFilename keeps only filesystem-safe characters for Content-Disposition.
func safeFilename(name string) string {
	var b strings.Builder
	for _, r := range name {
		switch {
		case r >= 'a' && r <= 'z', r >= 'A' && r <= 'Z', r >= '0' && r <= '9', r == '-', r == '_', r == '.':
			b.WriteRune(r)
		}
	}
	s := b.String()
	if s == "" {
		s = "tunnel"
	}
	return s
}

func (s *Server) handleTunnelConfig(w http.ResponseWriter, r *http.Request) {
	t, rules, err := s.tunnelRules(r.PathValue("id"))
	if err != nil {
		writeError(w, http.StatusNotFound, "not_found", "主隧道不存在")
		return
	}
	content := s.tunnelConfig(t, rules, r)
	w.Header().Set("Content-Type", "text/plain; charset=utf-8")
	w.Header().Set("X-Config-Hash", agentcfg.ConfigHash(content))
	w.Header().Set("Content-Disposition", `attachment; filename="frpc-`+safeFilename(t.Name)+`.toml"`)
	w.Header().Set("Cache-Control", "no-store")
	w.WriteHeader(http.StatusOK)
	_, _ = w.Write([]byte(content))
}

// ---- rules ----

type createRuleRequest struct {
	Name       string `json:"name"`
	Type       string `json:"type"`
	Domain     string `json:"domain"`
	LocalIP    string `json:"local_ip"`
	LocalPort  int    `json:"local_port"`
	RemotePort int    `json:"remote_port"`
	Enabled    *bool  `json:"enabled"`
}

type updateRuleRequest struct {
	Name       *string `json:"name"`
	Type       *string `json:"type"`
	Domain     *string `json:"domain"`
	LocalIP    *string `json:"local_ip"`
	LocalPort  *int    `json:"local_port"`
	RemotePort *int    `json:"remote_port"`
	Enabled    *bool   `json:"enabled"`
}

// validateRule validates and normalizes a rule; r.ID is the exclude id on update.
func (s *Server) validateRule(r *store.Rule) (string, int) {
	if !validName(r.Name) {
		return "映射名称不能为空且不超过 64 字符", http.StatusBadRequest
	}
	if !validTunnelType(r.Type) {
		return "映射类型必须是 http/tcp/udp", http.StatusBadRequest
	}
	if !validLocalIP(r.LocalIP) {
		return "内网地址不能为空、不含空白且不超过 64 字符", http.StatusBadRequest
	}
	if !validLocalPort(r.LocalPort) {
		return "内网端口需在 1–65535 之间", http.StatusBadRequest
	}
	panelHost := s.resolvedSettings().PanelDomain()
	platformDomain := s.resolvedSettings().Domain
	checkReserved := func(domain string) (string, bool) {
		sub, ok := agentcfg.PlatformSubdomain(domain, platformDomain)
		if !ok {
			return "", false
		}
		if reservedSubdomains[sub] || (panelHost != "" && strings.EqualFold(domain, panelHost)) {
			return "子域名 " + sub + " 被平台占用，请换一个", true
		}
		return "", false
	}
	if r.Type == "http" {
		r.RemotePort = 0
		domain := normalizeDomain(r.Domain)
		r.Domain = domain
		if domain == "" {
			return "域名不能为空", http.StatusBadRequest
		}
		if !validDomain(domain) {
			return "域名格式不合法（小写字母数字与连字符，至少两段）", http.StatusBadRequest
		}
		if msg, bad := checkReserved(domain); bad {
			return msg, http.StatusBadRequest
		}
		exists, err := s.store.DomainExists(domain, r.ID)
		if err != nil {
			return "校验域名失败", http.StatusInternalServerError
		}
		if exists {
			return "该域名已被使用", http.StatusConflict
		}
	} else {
		// TCP/UDP：域名可选，仅用于生成友好的访问地址 "<域名>:<远程端口>"。
		// 它不写入 frpc.toml（frpc 仍按 remotePort 转发），也不参与 Caddy 证书签发。
		domain := normalizeDomain(r.Domain)
		r.Domain = domain
		if domain != "" {
			if !validDomain(domain) {
				return "域名格式不合法（小写字母数字与连字符，至少两段）", http.StatusBadRequest
			}
			if msg, bad := checkReserved(domain); bad {
				return msg, http.StatusBadRequest
			}
			exists, err := s.store.DomainExists(domain, r.ID)
			if err != nil {
				return "校验域名失败", http.StatusInternalServerError
			}
			if exists {
				return "该域名已被使用", http.StatusConflict
			}
		}
		if !validRemotePort(r.RemotePort) {
			return "远程端口需在 20000–29999 之间", http.StatusBadRequest
		}
		exists, err := s.store.RemotePortExists(r.Type, r.RemotePort, r.ID)
		if err != nil {
			return "校验端口失败", http.StatusInternalServerError
		}
		if exists {
			return "该远程端口已被同类型映射占用（TCP 与 UDP 可各用一次）", http.StatusConflict
		}
	}
	return "", 0
}

func (s *Server) handleCreateRule(w http.ResponseWriter, r *http.Request) {
	tunnelID := r.PathValue("id")
	tunnel, err := s.store.GetTunnel(tunnelID)
	if err != nil {
		writeError(w, http.StatusNotFound, "not_found", "主隧道不存在")
		return
	}
	var req createRuleRequest
	if !decodeJSON(w, r, &req) {
		return
	}
	n, err := s.store.CountRulesByTunnel(tunnelID)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "读取映射失败")
		return
	}
	if n >= maxRulesPerTunnel {
		writeError(w, http.StatusBadRequest, "rule_limit", "一个主隧道最多 50 条映射")
		return
	}

	enabled := true
	if req.Enabled != nil {
		enabled = *req.Enabled
	}
	localIP := strings.TrimSpace(req.LocalIP)
	if localIP == "" {
		localIP = "127.0.0.1"
	}
	rule := &store.Rule{
		ID:         genID("r_"),
		TunnelID:   tunnelID,
		Name:       strings.TrimSpace(req.Name),
		Type:       req.Type,
		Domain:     req.Domain,
		LocalIP:    localIP,
		LocalPort:  req.LocalPort,
		RemotePort: req.RemotePort,
		Enabled:    enabled,
	}
	if msg, code := s.validateRule(rule); msg != "" {
		writeError(w, code, "invalid_rule", msg)
		return
	}
	if err := s.store.CreateRule(rule); err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "创建映射失败")
		return
	}
	_ = s.store.CreateAudit("tunnel", "create_rule", rule.ID, "创建映射 "+rule.Name, "admin")
	writeJSON(w, http.StatusCreated, s.buildRuleView(rule, tunnel.Enabled, s.tunnelOnline(tunnelID), s.todayTraffic()))
}

func (s *Server) handleUpdateRule(w http.ResponseWriter, r *http.Request) {
	tunnelID := r.PathValue("id")
	ruleID := r.PathValue("ruleID")
	cur, err := s.store.GetRule(ruleID)
	if err != nil || cur.TunnelID != tunnelID {
		writeError(w, http.StatusNotFound, "not_found", "映射不存在")
		return
	}
	var req updateRuleRequest
	if !decodeJSON(w, r, &req) {
		return
	}
	merged := *cur
	if req.Name != nil {
		merged.Name = strings.TrimSpace(*req.Name)
	}
	if req.Type != nil {
		merged.Type = *req.Type
	}
	if req.Domain != nil {
		merged.Domain = *req.Domain
	}
	if req.LocalIP != nil {
		merged.LocalIP = strings.TrimSpace(*req.LocalIP)
	}
	if req.LocalPort != nil {
		merged.LocalPort = *req.LocalPort
	}
	if req.RemotePort != nil {
		merged.RemotePort = *req.RemotePort
	}
	if req.Enabled != nil {
		merged.Enabled = *req.Enabled
	}
	if msg, code := s.validateRule(&merged); msg != "" {
		writeError(w, code, "invalid_rule", msg)
		return
	}
	fields := map[string]any{
		"name":        merged.Name,
		"type":        merged.Type,
		"domain":      merged.Domain,
		"local_ip":    merged.LocalIP,
		"local_port":  merged.LocalPort,
		"remote_port": merged.RemotePort,
	}
	if merged.Enabled {
		fields["enabled"] = 1
	} else {
		fields["enabled"] = 0
	}
	if err := s.store.UpdateRule(ruleID, fields); err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "更新映射失败")
		return
	}
	_ = s.store.CreateAudit("tunnel", "update_rule", ruleID, "更新映射 "+merged.Name, "admin")
	updated, err := s.store.GetRule(ruleID)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "读取映射失败")
		return
	}
	// Build live status with the owning tunnel.
	writeJSON(w, http.StatusOK, s.buildRuleView(updated, s.tunnelEnabled(tunnelID), s.tunnelOnline(tunnelID), s.todayTraffic()))
}

// tunnelOnline reports whether the main tunnel is currently online (poller state).
func (s *Server) tunnelOnline(tunnelID string) bool {
	if ns, ok := s.poller.TunnelState(tunnelID); ok {
		return ns.Online
	}
	return false
}

// tunnelEnabled returns the persisted enabled flag (true when the tunnel is missing).
func (s *Server) tunnelEnabled(tunnelID string) bool {
	if t, err := s.store.GetTunnel(tunnelID); err == nil {
		return t.Enabled
	}
	return true
}

func (s *Server) handleDeleteRule(w http.ResponseWriter, r *http.Request) {
	tunnelID := r.PathValue("id")
	ruleID := r.PathValue("ruleID")
	rule, err := s.store.GetRule(ruleID)
	if err != nil || rule.TunnelID != tunnelID {
		writeError(w, http.StatusNotFound, "not_found", "映射不存在")
		return
	}
	if err := s.store.DeleteRule(ruleID); err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "删除映射失败")
		return
	}
	_ = s.store.CreateAudit("tunnel", "delete_rule", ruleID, "删除映射 "+rule.Name, "admin")
	writeJSON(w, http.StatusOK, map[string]bool{"ok": true})
}
