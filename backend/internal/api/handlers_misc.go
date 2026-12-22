package api

import (
	"encoding/json"
	"net/http"
	"strconv"
	"strings"
	"time"

	"lanqiao/internal/host"
	"lanqiao/internal/store"
)

type seriesPoint struct {
	Ts  string `json:"ts"`
	In  int64  `json:"in"`
	Out int64  `json:"out"`
}

func (s *Server) buildSeries(rng string) []seriesPoint {
	now := time.Now().UTC()
	var total time.Duration
	var step int64
	switch rng {
	case "7d":
		total = 7 * 24 * time.Hour
		step = 86400
	case "30d":
		total = 30 * 24 * time.Hour
		step = 86400
	default: // 24h
		total = 24 * time.Hour
		step = 3600
	}
	end := now.Unix()
	start := (end - int64(total.Seconds())) / step * step
	smps, err := s.store.QuerySamples(start, end+step)
	agg := map[int64][2]int64{}
	if err == nil {
		for _, sm := range smps {
			b := sm.Ts / step * step
			v := agg[b]
			v[0] += sm.TrafficIn
			v[1] += sm.TrafficOut
			agg[b] = v
		}
	}
	out := make([]seriesPoint, 0)
	for b := start; b <= end; b += step {
		v := agg[b]
		out = append(out, seriesPoint{Ts: time.Unix(b, 0).UTC().Format(time.RFC3339), In: v[0], Out: v[1]})
	}
	return out
}

func (s *Server) handleOverview(w http.ResponseWriter, r *http.Request) {
	rng := r.URL.Query().Get("range")
	tunnels, err := s.store.ListTunnels()
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "读取主隧道失败")
		return
	}
	rules, err := s.store.ListRules()
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "读取映射失败")
		return
	}
	byTunnel := map[string][]*store.Rule{}
	for _, rl := range rules {
		byTunnel[rl.TunnelID] = append(byTunnel[rl.TunnelID], rl)
	}
	today := s.todayTraffic()
	st := s.resolvedSettings()
	stale := s.poller.Stale()
	si := s.poller.ServerInfo()

	// server
	version := "0.72.1"
	if si != nil && si.Version != "" {
		version = si.Version
	}
	updatedAt := s.poller.LastSuccess()
	updatedStr := ""
	if !updatedAt.IsZero() {
		updatedStr = updatedAt.UTC().Format(time.RFC3339)
	}
	server := map[string]any{
		"online":       !stale,
		"version":      version,
		"public_host":  st.PublicHost,
		"panel_url":    s.panelBase(r),
		"domain_ready": st.DomainReady,
		"domain":       st.Domain,
		"updated_at":   updatedStr,
	}

	// stats
	tunnelsOnline := 0
	rulesActive := 0
	tunnelViews := make([]tunnelView, 0, len(tunnels))
	topoNodes := make([]map[string]any, 0, len(tunnels))
	for _, t := range tunnels {
		online := false
		if ns, ok := s.poller.TunnelState(t.ID); ok && ns.Online {
			online = true
		}
		if online {
			tunnelsOnline++
		}
		var ntraffic int64
		for _, rl := range byTunnel[t.ID] {
			rv := s.buildRuleView(rl, t.Enabled, online, today)
			if rv.Status == "online" {
				rulesActive++
			}
			if tr, ok := today[rl.ID]; ok {
				ntraffic += tr[0] + tr[1]
			}
		}
		topoNodes = append(topoNodes, map[string]any{
			"id":            t.ID,
			"name":          t.Name,
			"online":        online,
			"rules":         len(byTunnel[t.ID]),
			"traffic_today": ntraffic,
		})
		tunnelViews = append(tunnelViews, s.buildTunnelView(t, byTunnel[t.ID], today, false, false, r))
	}
	start, _ := utcDayRange()
	inTotal, outTotal, _ := s.store.SumTraffic(start, time.Now().Unix()+1, "")
	rateIn, rateOut := s.poller.Rates()
	stats := map[string]any{
		"tunnels_total":       len(tunnels),
		"tunnels_online":      tunnelsOnline,
		"rules_total":         len(rules),
		"rules_active":        rulesActive,
		"conns":               s.poller.TotalConns(),
		"traffic_today_in":    inTotal,
		"traffic_today_out":   outTotal,
		"traffic_today_total": inTotal + outTotal,
		"traffic_rate_in":     rateIn,
		"traffic_rate_out":    rateOut,
	}

	// host
	h := host.Snapshot(s.cfg.DataDir)

	// topology
	topology := map[string]any{
		"gateway": map[string]any{
			"label": "公网入口",
			"host":  st.PublicHost,
			"ready": !stale,
		},
		"nodes": topoNodes,
	}

	// recent activity
	recent, _ := s.store.ListAudit("", 8)
	if recent == nil {
		recent = []*store.Audit{}
	}

	writeJSON(w, http.StatusOK, map[string]any{
		"server":   server,
		"stats":    stats,
		"series":   s.buildSeries(rng),
		"host":     h,
		"topology": topology,
		"recent":   recent,
		"tunnels":  tunnelViews,
	})
}

func (s *Server) handleActivity(w http.ResponseWriter, r *http.Request) {
	category := r.URL.Query().Get("category")
	limit := 50
	if v := r.URL.Query().Get("limit"); v != "" {
		if n, err := strconv.Atoi(v); err == nil && n > 0 {
			limit = n
		}
	}
	items, err := s.store.ListAudit(category, limit)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "读取活动失败")
		return
	}
	total, _ := s.store.CountAudit(category)
	if items == nil {
		items = []*store.Audit{}
	}
	writeJSON(w, http.StatusOK, map[string]any{"items": items, "total": total})
}

func (s *Server) handleGetSettings(w http.ResponseWriter, r *http.Request) {
	writeJSON(w, http.StatusOK, s.settingsResponse(r))
}

func (s *Server) settingsResponse(r *http.Request) map[string]any {
	st := s.resolvedSettings()
	si := s.poller.ServerInfo()
	version := "0.72.1"
	if si != nil && si.Version != "" {
		version = si.Version
	}
	tokenMasked := "****"
	if s.cfg.FrpsToken != "" {
		tokenMasked = maskKey(s.cfg.FrpsToken)
	}
	port := s.cfg.FrpsServerPort
	if port <= 0 {
		port = 7000
	}
	return map[string]any{
		"admin": map[string]any{"name": "admin"},
		"gateway": map[string]any{
			"public_host":       st.PublicHost,
			"panel_url":         s.panelBase(r),
			"domain":            st.Domain,
			"domain_ready":      st.DomainReady,
			"frps_version":      version,
			"frps_port":         port,
			"remote_port_range": "20000-29999",
			"frps_token_masked": tokenMasked,
			"root_domains":      st.RootDomains,
		},
		"client": map[string]any{
			"frpc_download_url": st.ClientDownloadURL,
			"server_timezone":   st.ServerTimezone,
		},
	}
}

type updateSettingsRequest struct {
	PublicHost        *string   `json:"public_host"`
	Domain            *string   `json:"domain"`
	DomainReady       *bool     `json:"domain_ready"`
	ClientDownloadURL *string   `json:"client_download_url"`
	RootDomains       *[]string `json:"root_domains"`
}

func (s *Server) handleUpdateSettings(w http.ResponseWriter, r *http.Request) {
	var req updateSettingsRequest
	if !decodeJSON(w, r, &req) {
		return
	}
	if req.PublicHost != nil {
		if strings.TrimSpace(*req.PublicHost) == "" {
			writeError(w, http.StatusBadRequest, "invalid_public_host", "公网入口地址不能为空")
			return
		}
		if err := s.store.SetSetting("public_host", strings.TrimSpace(*req.PublicHost)); err != nil {
			writeError(w, http.StatusInternalServerError, "internal", "保存设置失败")
			return
		}
		_ = s.store.CreateAudit("gateway", "update", "public_host", "公网入口改为 "+*req.PublicHost, "admin")
	}
	if req.Domain != nil {
		d := strings.TrimSpace(*req.Domain)
		if d == "" {
			writeError(w, http.StatusBadRequest, "invalid_domain", "域名不能为空")
			return
		}
		if err := s.store.SetSetting("domain", d); err != nil {
			writeError(w, http.StatusInternalServerError, "internal", "保存设置失败")
			return
		}
		_ = s.store.CreateAudit("gateway", "update", "domain", "域名改为 "+d, "admin")
	}
	if req.DomainReady != nil {
		v := "false"
		if *req.DomainReady {
			v = "true"
		}
		if err := s.store.SetSetting("domain_ready", v); err != nil {
			writeError(w, http.StatusInternalServerError, "internal", "保存设置失败")
			return
		}
		_ = s.store.CreateAudit("gateway", "update", "domain_ready", "域名阶段就绪状态改为 "+v, "admin")
	}
	if req.ClientDownloadURL != nil {
		if err := s.store.SetSetting("client_download_url", *req.ClientDownloadURL); err != nil {
			writeError(w, http.StatusInternalServerError, "internal", "保存设置失败")
			return
		}
		_ = s.store.CreateAudit("gateway", "update", "client_download_url", "客户端下载地址已更新", "admin")
	}
	if req.RootDomains != nil {
		seen := map[string]bool{}
		roots := make([]string, 0, len(*req.RootDomains))
		for _, raw := range *req.RootDomains {
			rd := strings.TrimPrefix(normalizeDomain(raw), "*.")
			if rd == "" || !validDomain(rd) {
				writeError(w, http.StatusBadRequest, "invalid_root_domain",
					"根域名格式不合法："+raw+"（应类似 example.com，不含协议、路径或通配符）")
				return
			}
			if seen[rd] {
				continue
			}
			seen[rd] = true
			roots = append(roots, rd)
		}
		if len(roots) == 0 {
			writeError(w, http.StatusBadRequest, "invalid_root_domain", "至少保留一个根域名")
			return
		}
		if len(roots) > 20 {
			writeError(w, http.StatusBadRequest, "too_many_root_domains", "根域名最多 20 个")
			return
		}
		b, _ := json.Marshal(roots)
		if err := s.store.SetSetting("root_domains", string(b)); err != nil {
			writeError(w, http.StatusInternalServerError, "internal", "保存设置失败")
			return
		}
		_ = s.store.CreateAudit("gateway", "update", "root_domains", "根域名列表更新为 "+strings.Join(roots, ", "), "admin")
	}
	writeJSON(w, http.StatusOK, s.settingsResponse(r))
}
