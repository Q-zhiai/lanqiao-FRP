package frps

import (
	"context"
	"log/slog"
	"sync"
	"time"

	"lanqiao/internal/store"
)

// ProxyState is the derived per-rule state from a matched frps proxy.
type ProxyState struct {
	Status        string // raw frps status: online|offline|...
	CurConns      int
	TodayIn       int64
	TodayOut      int64
	LastStartTime string // RFC3339 UTC, empty if unknown
}

// TunnelState is the derived per-main-tunnel state from a matched frps client.
type TunnelState struct {
	Online     bool
	RemoteAddr string
	Version    string
	Hostname   string
	LastSeenAt time.Time
}

// TunnelStatus computes the user-facing status of a main tunnel.
func TunnelStatus(enabled, online, stale bool) (status, reason string) {
	if !enabled {
		return "disabled", ""
	}
	if stale {
		return "unknown", "frps 数据延迟，暂无法判断"
	}
	if online {
		return "online", ""
	}
	return "offline", ""
}

// RuleStatus computes the user-facing status of a rule.
func RuleStatus(ruleEnabled, tunnelEnabled, tunnelOnline, stale bool, proxy *ProxyState) (status, reason string) {
	if !ruleEnabled {
		return "disabled", ""
	}
	if !tunnelEnabled {
		return "disabled", "主隧道已禁用"
	}
	if stale {
		return "unknown", "frps 数据延迟，暂无法判断"
	}
	if !tunnelOnline {
		return "offline", "主隧道离线"
	}
	if proxy != nil && proxy.Status == "online" {
		return "online", ""
	}
	return "pending", "主隧道在线，映射尚未在 frps 注册"
}

// Poller periodically polls frps and maintains live state.
type Poller struct {
	client *Client
	store  *store.Store

	mu          sync.RWMutex
	lastSuccess time.Time
	lastErr     error
	server      *ServerInfo
	tunnels     map[string]*TunnelState
	proxies     map[string]*ProxyState

	counters map[string][2]int64 // ruleID -> [todayIn, todayOut]

	lastSample  time.Time
	rateIn      float64
	rateOut     float64
	initialized bool // first successful poll only establishes a baseline (no transition events)

	sampleInterval time.Duration
}

func NewPoller(client *Client, st *store.Store) *Poller {
	return &Poller{
		client:         client,
		store:          st,
		tunnels:        map[string]*TunnelState{},
		proxies:        map[string]*ProxyState{},
		counters:       map[string][2]int64{},
		sampleInterval: 15 * time.Second,
	}
}

// SetSampleInterval overrides the traffic sample cadence (mainly for tests).
func (p *Poller) SetSampleInterval(d time.Duration) {
	p.mu.Lock()
	defer p.mu.Unlock()
	p.sampleInterval = d
}

// LoadCounters restores persisted counters so a restart never double-counts.
func (p *Poller) LoadCounters() {
	if m, err := p.store.LoadCounters(); err == nil {
		p.mu.Lock()
		p.counters = m
		p.mu.Unlock()
	}
}

func (p *Poller) LastSuccess() time.Time {
	p.mu.RLock()
	defer p.mu.RUnlock()
	return p.lastSuccess
}

func (p *Poller) Stale() bool {
	p.mu.RLock()
	defer p.mu.RUnlock()
	if p.lastSuccess.IsZero() {
		return true
	}
	return time.Since(p.lastSuccess) > 10*time.Second
}

func (p *Poller) ServerInfo() *ServerInfo {
	p.mu.RLock()
	defer p.mu.RUnlock()
	return p.server
}

func (p *Poller) TunnelState(id string) (*TunnelState, bool) {
	p.mu.RLock()
	defer p.mu.RUnlock()
	ns, ok := p.tunnels[id]
	return ns, ok
}

func (p *Poller) ProxyState(ruleID string) (*ProxyState, bool) {
	p.mu.RLock()
	defer p.mu.RUnlock()
	ps, ok := p.proxies[ruleID]
	return ps, ok
}

func (p *Poller) Rates() (in, out float64) {
	p.mu.RLock()
	defer p.mu.RUnlock()
	return p.rateIn, p.rateOut
}

func (p *Poller) TotalConns() int {
	p.mu.RLock()
	defer p.mu.RUnlock()
	total := 0
	for _, ps := range p.proxies {
		if ps.Status == "online" {
			total += ps.CurConns
		}
	}
	return total
}

// Run polls every 5 seconds until ctx is cancelled.
func (p *Poller) Run(ctx context.Context) {
	p.LoadCounters()
	ticker := time.NewTicker(5 * time.Second)
	defer ticker.Stop()
	p.poll(ctx)
	for {
		select {
		case <-ctx.Done():
			return
		case <-ticker.C:
			p.poll(ctx)
		}
	}
}

// PollOnce performs a single poll cycle; exported for tests/integration.
func (p *Poller) PollOnce(ctx context.Context) {
	p.poll(ctx)
}

func (p *Poller) poll(ctx context.Context) {
	now := time.Now()
	si, err := p.client.ServerInfo()
	if err != nil {
		p.mu.Lock()
		p.lastErr = err
		p.mu.Unlock()
		return
	}
	clients, err := p.client.Clients()
	if err != nil {
		p.mu.Lock()
		p.lastErr = err
		p.mu.Unlock()
		return
	}
	var allProxies []ProxyInfo
	for _, typ := range []string{"http", "tcp", "udp"} {
		ps, err := p.client.Proxies(typ)
		if err != nil {
			p.mu.Lock()
			p.lastErr = err
			p.mu.Unlock()
			return
		}
		allProxies = append(allProxies, ps...)
	}

	tunnels, err := p.store.ListTunnels()
	if err != nil {
		slog.Warn("poller list tunnels", "err", err)
		return
	}
	rules, err := p.store.ListRules()
	if err != nil {
		slog.Warn("poller list rules", "err", err)
		return
	}

	clientByUser := map[string]ClientInfo{}
	for _, c := range clients {
		clientByUser[c.User] = c
	}
	proxyByRule := map[string]ProxyInfo{}
	for _, pr := range allProxies {
		for _, r := range rules {
			if pr.User != User(r.TunnelID) {
				continue
			}
			if containsName(pr.Name, ProxyName(r.TunnelID, r.ID)) {
				proxyByRule[r.ID] = pr
			}
		}
	}

	newTunnels := map[string]*TunnelState{}
	newProxies := map[string]*ProxyState{}

	for _, t := range tunnels {
		ns := &TunnelState{}
		if c, ok := clientByUser[User(t.ID)]; ok && c.Online {
			ns.Online = true
			ns.RemoteAddr = c.ClientIP
			ns.Version = c.Version
			ns.Hostname = c.Hostname
			ns.LastSeenAt = now
		} else if prev, ok := p.tunnels[t.ID]; ok {
			ns.LastSeenAt = prev.LastSeenAt
			ns.RemoteAddr = prev.RemoteAddr
			ns.Version = prev.Version
			ns.Hostname = prev.Hostname
		}
		newTunnels[t.ID] = ns
	}

	for _, r := range rules {
		pr, ok := proxyByRule[r.ID]
		if !ok {
			if prev, ok2 := p.proxies[r.ID]; ok2 {
				newProxies[r.ID] = &ProxyState{Status: "offline", LastStartTime: prev.LastStartTime}
			}
			continue
		}
		ps := &ProxyState{
			Status:        pr.Status,
			CurConns:      pr.CurConns,
			TodayIn:       pr.TodayTrafficIn,
			TodayOut:      pr.TodayTrafficOut,
			LastStartTime: formatStart(pr.LastStartTime, now),
		}
		if ps.LastStartTime == "" {
			if prev, ok2 := p.proxies[r.ID]; ok2 {
				ps.LastStartTime = prev.LastStartTime
			}
		}
		newProxies[r.ID] = ps
	}

	p.recordTransitions(tunnels, rules, newTunnels, newProxies, now)

	p.mu.Lock()
	p.tunnels = newTunnels
	p.proxies = newProxies
	p.server = si
	p.lastSuccess = now
	p.lastErr = nil
	p.initialized = true
	p.mu.Unlock()

	p.mu.Lock()
	doSample := p.lastSample.IsZero() || now.Sub(p.lastSample) >= p.sampleInterval
	if doSample {
		p.lastSample = now
	}
	p.mu.Unlock()
	p.sample(now, rules)
}

func containsName(name, want string) bool {
	if len(want) == 0 {
		return false
	}
	for i := 0; i+len(want) <= len(name); i++ {
		if name[i:i+len(want)] == want {
			return true
		}
	}
	return false
}

func formatStart(s string, now time.Time) string {
	t := ParseStartTime(s, now)
	if t.IsZero() {
		return ""
	}
	return t.UTC().Format(time.RFC3339)
}

func (p *Poller) recordTransitions(tunnels []*store.Tunnel, rules []*store.Rule, newTunnels map[string]*TunnelState, newProxies map[string]*ProxyState, now time.Time) {
	first := !p.initialized // baseline poll after startup: no events for already-online resources
	for _, t := range tunnels {
		prev, had := p.tunnels[t.ID]
		cur := newTunnels[t.ID]
		if cur == nil {
			continue
		}
		wasOnline := had && prev.Online
		if cur.Online && !wasOnline {
			if !first {
				_ = p.store.CreateEvent(now, t.ID, "", "online", "主隧道 "+t.Name+" 上线")
			}
		} else if !cur.Online && wasOnline {
			_ = p.store.CreateEvent(now, t.ID, "", "offline", "主隧道 "+t.Name+" 离线")
		}
	}

	if first {
		return
	}
	for _, r := range rules {
		prev, had := p.proxies[r.ID]
		cur := newProxies[r.ID]
		prevOnline := had && prev != nil && prev.Status == "online"
		curOnline := cur != nil && cur.Status == "online"
		if prevOnline && !curOnline && r.Enabled {
			_ = p.store.CreateEvent(now, r.TunnelID, r.ID, "offline", "映射 "+r.Name+" 已下线")
		} else if !prevOnline && curOnline {
			_ = p.store.CreateEvent(now, r.TunnelID, r.ID, "online", "映射 "+r.Name+" 已上线")
		}
	}
}

func (p *Poller) sample(now time.Time, rules []*store.Rule) {
	hourTs := now.Unix() / 3600 * 3600

	valid := make(map[string]bool, len(rules))
	for _, r := range rules {
		valid[r.ID] = true
	}

	p.mu.RLock()
	proxies := make(map[string]*ProxyState, len(p.proxies))
	for k, v := range p.proxies {
		proxies[k] = v
	}
	counters := make(map[string][2]int64, len(p.counters))
	for k, v := range p.counters {
		if valid[k] {
			counters[k] = v
		}
	}
	p.mu.RUnlock()

	var sumDIn, sumDOut int64
	for id, ps := range proxies {
		if ps.Status != "online" {
			continue
		}
		last, ok := counters[id]
		var dIn, dOut int64
		if !ok {
			// First observation: establish baseline.
			if ps.TodayIn != 0 {
				dIn = ps.TodayIn
			}
			if ps.TodayOut != 0 {
				dOut = ps.TodayOut
			}
		} else {
			if ps.TodayIn < last[0] {
				dIn = ps.TodayIn // frps restarted / day rolled over
			} else {
				dIn = ps.TodayIn - last[0]
			}
			if ps.TodayOut < last[1] {
				dOut = ps.TodayOut
			} else {
				dOut = ps.TodayOut - last[1]
			}
		}
		counters[id] = [2]int64{ps.TodayIn, ps.TodayOut}
		if dIn != 0 || dOut != 0 || ps.CurConns > 0 {
			if err := p.store.UpsertSample(hourTs, id, dIn, dOut, int64(ps.CurConns)); err != nil {
				slog.Warn("sample write", "err", err)
			}
		}
		sumDIn += dIn
		sumDOut += dOut
	}

	p.mu.Lock()
	p.counters = counters
	p.mu.Unlock()

	if err := p.store.SaveCounters(counters); err != nil {
		slog.Warn("save counters", "err", err)
	}

	p.mu.Lock()
	p.rateIn = float64(sumDIn) / 15.0
	p.rateOut = float64(sumDOut) / 15.0
	p.mu.Unlock()
}
