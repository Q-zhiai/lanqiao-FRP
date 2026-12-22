package api

import (
	"net/http"
	"time"

	"lanqiao/internal/agentcfg"
	"lanqiao/internal/frps"
	"lanqiao/internal/store"
)

type tunnelView struct {
	ID              string     `json:"id"`
	Name            string     `json:"name"`
	Note            string     `json:"note"`
	Enabled         bool       `json:"enabled"`
	Online          bool       `json:"online"`
	Status          string     `json:"status"`
	StatusReason    string     `json:"status_reason,omitempty"`
	RulesCount      int        `json:"rules_count"`
	ActiveRules     int        `json:"active_rules"`
	HTTPCount       int        `json:"http_count"`
	TCPCount        int        `json:"tcp_count"`
	UDPCount        int        `json:"udp_count"`
	TrafficTodayIn  int64      `json:"traffic_today_in"`
	TrafficTodayOut int64      `json:"traffic_today_out"`
	TrafficToday    int64      `json:"traffic_today"`
	CurConns        int        `json:"cur_conns"`
	RemoteAddr      string     `json:"remote_addr,omitempty"`
	Hostname        string     `json:"hostname,omitempty"`
	Version         string     `json:"version,omitempty"`
	LastSeenAt      string     `json:"last_seen_at,omitempty"`
	ConfigHash      string     `json:"config_hash"`
	ConfigUpdatedAt string     `json:"config_updated_at"`
	AgentKeyMasked  string     `json:"agent_key_masked,omitempty"`
	AgentKey        string     `json:"agent_key,omitempty"`
	InstallURL      string     `json:"install_url,omitempty"`
	ConfigURL       string     `json:"config_url,omitempty"`
	Rules           []ruleView `json:"rules"`
	CreatedAt       string     `json:"created_at"`
	UpdatedAt       string     `json:"updated_at"`
}

type ruleView struct {
	ID              string `json:"id"`
	TunnelID        string `json:"tunnel_id"`
	Name            string `json:"name"`
	Type            string `json:"type"`
	Domain          string `json:"domain"`
	LocalIP         string `json:"local_ip"`
	LocalPort       int    `json:"local_port"`
	RemotePort      int    `json:"remote_port"`
	PublicURL       string `json:"public_url"`
	Enabled         bool   `json:"enabled"`
	Status          string `json:"status"`
	StatusReason    string `json:"status_reason,omitempty"`
	CurConns        int    `json:"cur_conns"`
	TrafficTodayIn  int64  `json:"traffic_today_in"`
	TrafficTodayOut int64  `json:"traffic_today_out"`
	TrafficToday    int64  `json:"traffic_today"`
	LastStartTime   string `json:"last_start_time,omitempty"`
	CreatedAt       string `json:"created_at"`
	UpdatedAt       string `json:"updated_at"`
}

func utcDayRange() (start, end int64) {
	now := time.Now().UTC()
	start = time.Date(now.Year(), now.Month(), now.Day(), 0, 0, 0, 0, time.UTC).Unix()
	return start, now.Unix() + 1
}

// todayTraffic returns per-rule [in, out] totals for the current UTC day.
func (s *Server) todayTraffic() map[string][2]int64 {
	start, end := utcDayRange()
	smps, err := s.store.QuerySamples(start, end)
	m := map[string][2]int64{}
	if err != nil {
		return m
	}
	for _, sm := range smps {
		v := m[sm.RuleID]
		v[0] += sm.TrafficIn
		v[1] += sm.TrafficOut
		m[sm.RuleID] = v
	}
	return m
}

func maxTimeStr(a, b string) string {
	if b > a {
		return b
	}
	return a
}

// tunnelConfig renders the frpc.toml for a main tunnel (shared by the admin
// preview/download and the agent endpoint, so both always agree).
func (s *Server) tunnelConfig(t *store.Tunnel, rules []*store.Rule, r *http.Request) string {
	return agentcfg.FrpcConfig(s.agentcfgConfig(r), t, rules)
}

func (s *Server) buildRuleView(r *store.Rule, tunnelEnabled, tunnelOnline bool, today map[string][2]int64) ruleView {
	st := s.resolvedSettings()
	v := ruleView{
		ID:         r.ID,
		TunnelID:   r.TunnelID,
		Name:       r.Name,
		Type:       r.Type,
		Domain:     r.Domain,
		LocalIP:    r.LocalIP,
		LocalPort:  r.LocalPort,
		RemotePort: r.RemotePort,
		Enabled:    r.Enabled,
		CreatedAt:  r.CreatedAt,
		UpdatedAt:  r.UpdatedAt,
	}

	if r.Type == "http" {
		scheme := "http"
		if st.DomainReady {
			scheme = "https"
		}
		if r.Domain != "" {
			v.PublicURL = scheme + "://" + r.Domain
		}
	} else if r.RemotePort > 0 {
		host := st.PublicHost
		if r.Domain != "" {
			host = r.Domain // TCP/UDP 的可选访问域名：仅用于显示 域名:端口
		}
		v.PublicURL = host + ":" + itoa(r.RemotePort)
	}

	stale := s.poller.Stale()
	var ps *frps.ProxyState
	if p, ok := s.poller.ProxyState(r.ID); ok {
		ps = p
	}
	v.Status, v.StatusReason = frps.RuleStatus(r.Enabled, tunnelEnabled, tunnelOnline, stale, ps)
	if ps != nil {
		v.CurConns = ps.CurConns
		v.LastStartTime = ps.LastStartTime
	}

	if tr, ok := today[r.ID]; ok {
		v.TrafficTodayIn = tr[0]
		v.TrafficTodayOut = tr[1]
		v.TrafficToday = tr[0] + tr[1]
	}
	return v
}

// buildTunnelView builds a main-tunnel view. rules are the tunnel's rules
// (already filtered). includeSecret controls agent_key/install_url; includeRules
// attaches the detailed rule list.
func (s *Server) buildTunnelView(t *store.Tunnel, rules []*store.Rule, today map[string][2]int64, includeSecret, includeRules bool, r *http.Request) tunnelView {
	v := tunnelView{
		ID:             t.ID,
		Name:           t.Name,
		Note:           t.Note,
		Enabled:        t.Enabled,
		AgentKeyMasked: maskKey(t.AgentKey),
		CreatedAt:      t.CreatedAt,
		UpdatedAt:      t.UpdatedAt,
	}

	stale := s.poller.Stale()
	online := false
	if ns, ok := s.poller.TunnelState(t.ID); ok {
		online = ns.Online
		if ns.Online {
			v.RemoteAddr = ns.RemoteAddr
			v.Version = ns.Version
			v.Hostname = ns.Hostname
			v.LastSeenAt = ns.LastSeenAt.UTC().Format(time.RFC3339)
		}
	}
	v.Online = online
	v.Status, v.StatusReason = frps.TunnelStatus(t.Enabled, online, stale)

	ruleViews := make([]ruleView, 0, len(rules))
	for _, r := range rules {
		rv := s.buildRuleView(r, t.Enabled, online, today)
		ruleViews = append(ruleViews, rv)
		v.RulesCount++
		switch r.Type {
		case "http":
			v.HTTPCount++
		case "tcp":
			v.TCPCount++
		case "udp":
			v.UDPCount++
		}
		if rv.Status == "online" {
			v.ActiveRules++
		}
		v.CurConns += rv.CurConns
		if tr, ok := today[r.ID]; ok {
			v.TrafficTodayIn += tr[0]
			v.TrafficTodayOut += tr[1]
		}
	}
	v.TrafficToday = v.TrafficTodayIn + v.TrafficTodayOut

	// Config hash + timestamp (for the "saved/synced" indicator).
	v.ConfigHash = agentcfg.ConfigHash(s.tunnelConfig(t, rules, r))
	v.ConfigUpdatedAt = t.UpdatedAt
	for _, r := range rules {
		v.ConfigUpdatedAt = maxTimeStr(v.ConfigUpdatedAt, r.UpdatedAt)
	}

	if includeSecret {
		v.AgentKey = t.AgentKey
		v.InstallURL = s.panelBase(r) + "/api/agent/install.sh?id=" + t.ID + "&key=" + t.AgentKey
	}
	v.ConfigURL = s.panelBase(r) + "/api/tunnels/" + t.ID + "/config"

	if includeRules {
		v.Rules = ruleViews
	} else {
		v.Rules = []ruleView{}
	}
	return v
}
