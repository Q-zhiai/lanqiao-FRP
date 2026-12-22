package frps

import (
	"context"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"path/filepath"
	"strings"
	"testing"
	"time"

	"lanqiao/internal/store"
)

func newTestStore(t *testing.T) *store.Store {
	t.Helper()
	st, err := store.Open(filepath.Join(t.TempDir(), "data"))
	if err != nil {
		t.Fatalf("open store: %v", err)
	}
	t.Cleanup(func() { st.Close() })
	return st
}

type fakeFrps struct {
	info    ServerInfo
	clients []ClientInfo
	proxies map[string][]ProxyInfo // type -> proxies
}

func (f *fakeFrps) handler() http.Handler {
	mux := http.NewServeMux()
	mux.HandleFunc("/api/serverinfo", func(w http.ResponseWriter, r *http.Request) {
		_ = json.NewEncoder(w).Encode(f.info)
	})
	mux.HandleFunc("/api/clients", func(w http.ResponseWriter, r *http.Request) {
		_ = json.NewEncoder(w).Encode(f.clients)
	})
	mux.HandleFunc("/api/proxy/", func(w http.ResponseWriter, r *http.Request) {
		typ := strings.TrimPrefix(r.URL.Path, "/api/proxy/")
		ps := f.proxies[typ]
		if ps == nil {
			ps = []ProxyInfo{}
		}
		_ = json.NewEncoder(w).Encode(map[string]any{"proxies": ps})
	})
	return mux
}

func TestTunnelStatus(t *testing.T) {
	cases := []struct {
		name    string
		enabled bool
		online  bool
		stale   bool
		want    string
	}{
		{"disabled", false, true, false, "disabled"},
		{"stale", true, true, true, "unknown"},
		{"offline", true, false, false, "offline"},
		{"online", true, true, false, "online"},
	}
	for _, c := range cases {
		t.Run(c.name, func(t *testing.T) {
			if got, _ := TunnelStatus(c.enabled, c.online, c.stale); got != c.want {
				t.Fatalf("got %q want %q", got, c.want)
			}
		})
	}
}

func TestRuleStatus(t *testing.T) {
	cases := []struct {
		name         string
		ruleEnabled  bool
		tunnelEnable bool
		tunnelOnline bool
		stale        bool
		proxy        *ProxyState
		want         string
	}{
		{"rule disabled", false, true, true, false, &ProxyState{Status: "online"}, "disabled"},
		{"tunnel disabled", true, false, true, false, &ProxyState{Status: "online"}, "disabled"},
		{"stale", true, true, true, true, &ProxyState{Status: "online"}, "unknown"},
		{"tunnel offline", true, true, false, false, nil, "offline"},
		{"online", true, true, true, false, &ProxyState{Status: "online"}, "online"},
		{"pending", true, true, true, false, &ProxyState{Status: "offline"}, "pending"},
		{"pending nil", true, true, true, false, nil, "pending"},
	}
	for _, c := range cases {
		t.Run(c.name, func(t *testing.T) {
			if got, _ := RuleStatus(c.ruleEnabled, c.tunnelEnable, c.tunnelOnline, c.stale, c.proxy); got != c.want {
				t.Fatalf("got %q want %q", got, c.want)
			}
		})
	}
}

func TestParseStartTime(t *testing.T) {
	loc := time.FixedZone("CST", 8*3600)
	ref := time.Date(2026, 12, 21, 10, 0, 0, 0, loc)
	got := ParseStartTime("12-21 09:30:15", ref)
	if got.IsZero() {
		t.Fatal("should parse")
	}
	if got.Hour() != 9 || got.Minute() != 30 || got.Second() != 15 {
		t.Fatalf("unexpected time %v", got)
	}
	if got.Year() != 2026 || got.Month() != 12 || got.Day() != 21 {
		t.Fatalf("year/date not taken from reference: %v", got)
	}
	// Year rollover: "12-31 23:59:00" read on Jan 1st belongs to the previous year.
	refNewYear := time.Date(2027, 1, 1, 0, 0, 30, 0, loc)
	got = ParseStartTime("12-31 23:59:00", refNewYear)
	if got.Year() != 2026 {
		t.Fatalf("rollover year = %d, want 2026 (%v)", got.Year(), got)
	}
	if ParseStartTime("", ref).IsZero() == false {
		t.Fatal("empty should be zero")
	}
}

func TestProxyNameAndUser(t *testing.T) {
	if ProxyName("t_x", "r_y") != "lq-t_x--r_y" {
		t.Fatal("bad proxy name")
	}
	if User("t_x") != "lq-t_x" {
		t.Fatal("bad user")
	}
}

func TestPollerMatching(t *testing.T) {
	st := newTestStore(t)
	if err := st.CreateTunnel(&store.Tunnel{ID: "t_x", Name: "home-ubuntu", AgentKey: "abcdef0123456789"}); err != nil {
		t.Fatal(err)
	}
	if err := st.CreateRule(&store.Rule{ID: "r_1", TunnelID: "t_x", Name: "nas", Type: "http", Domain: "nas.frp.example.com", LocalIP: "127.0.0.1", LocalPort: 8080, Enabled: true}); err != nil {
		t.Fatal(err)
	}
	if err := st.CreateRule(&store.Rule{ID: "r_2", TunnelID: "t_x", Name: "ssh", Type: "tcp", LocalIP: "127.0.0.1", LocalPort: 22, RemotePort: 20000, Enabled: true}); err != nil {
		t.Fatal(err)
	}

	f := &fakeFrps{
		info: ServerInfo{Version: "0.72.1", ClientCounts: 1},
		clients: []ClientInfo{
			{User: "lq-t_x", ClientID: "abc", Version: "0.72.1", Hostname: "h1", ClientIP: "1.2.3.4", Online: true},
		},
		proxies: map[string][]ProxyInfo{
			"http": {{Name: "lq-t_x.lq-t_x--r_1", User: "lq-t_x", Status: "online", TodayTrafficIn: 100, TodayTrafficOut: 200, CurConns: 2, LastStartTime: "12-21 10:00:00"}},
			"tcp":  {{Name: "lq-t_x.lq-t_x--r_2", User: "lq-t_x", Status: "online"}},
		},
	}
	ts := httptest.NewServer(f.handler())
	defer ts.Close()

	p := NewPoller(NewClient(ts.URL, "admin", "pw"), st)
	p.SetSampleInterval(0)
	p.PollOnce(context.Background())

	ns, ok := p.TunnelState("t_x")
	if !ok || !ns.Online {
		t.Fatalf("tunnel t_x should be online, got %+v ok=%v", ns, ok)
	}
	if ns.RemoteAddr != "1.2.3.4" {
		t.Fatalf("remote addr mismatch: %q", ns.RemoteAddr)
	}
	ps, ok := p.ProxyState("r_1")
	if !ok || ps.Status != "online" {
		t.Fatalf("r_1 should be online, got %+v ok=%v", ps, ok)
	}
	if ps.LastStartTime == "" {
		t.Fatal("last start time should be set")
	}
	if p.Stale() {
		t.Fatal("should not be stale after successful poll")
	}
	if p.TotalConns() != 2 {
		t.Fatalf("total conns = %d, want 2", p.TotalConns())
	}
}

func TestPollerTrafficIncrement(t *testing.T) {
	st := newTestStore(t)
	if err := st.CreateTunnel(&store.Tunnel{ID: "t_x", Name: "home", AgentKey: "key"}); err != nil {
		t.Fatal(err)
	}
	if err := st.CreateRule(&store.Rule{ID: "r_1", TunnelID: "t_x", Name: "nas", Type: "http", Domain: "nas.example.com", LocalIP: "127.0.0.1", LocalPort: 80, Enabled: true}); err != nil {
		t.Fatal(err)
	}

	f := &fakeFrps{
		info:    ServerInfo{Version: "0.72.1"},
		clients: []ClientInfo{{User: "lq-t_x", Online: true}},
		proxies: map[string][]ProxyInfo{
			"http": {{Name: "lq-t_x.lq-t_x--r_1", User: "lq-t_x", Status: "online", TodayTrafficIn: 0, TodayTrafficOut: 0}},
		},
	}
	ts := httptest.NewServer(f.handler())
	defer ts.Close()

	p := NewPoller(NewClient(ts.URL, "a", "b"), st)
	p.SetSampleInterval(0)

	p.PollOnce(context.Background()) // establish baseline (no delta)

	set := func(in, out int64) {
		f.proxies["http"][0].TodayTrafficIn = in
		f.proxies["http"][0].TodayTrafficOut = out
	}
	set(100, 50)
	p.PollOnce(context.Background()) // delta 100/50
	set(250, 60)
	p.PollOnce(context.Background()) // delta 150/10
	set(30, 0)
	p.PollOnce(context.Background()) // decrease -> take current: 30/0

	start := time.Now().Add(-2 * time.Hour).Unix()
	in, out, err := st.SumTraffic(start, time.Now().Add(time.Hour).Unix(), "r_1")
	if err != nil {
		t.Fatal(err)
	}
	if in != 280 {
		t.Fatalf("total in = %d, want 280", in)
	}
	if out != 60 {
		t.Fatalf("total out = %d, want 60", out)
	}

	// Counters should persist and survive a "restart" of the poller.
	if m, err := st.LoadCounters(); err != nil || m["r_1"][0] != 30 {
		t.Fatalf("persisted counter mismatch: %v err=%v", m["r_1"], err)
	}
}

func TestPollerUnreachable(t *testing.T) {
	st := newTestStore(t)
	// Point at a closed port; poll must not panic or block the caller.
	p := NewPoller(NewClient("http://127.0.0.1:1", "a", "b"), st)
	p.PollOnce(context.Background())
	if !p.Stale() {
		t.Fatal("should be stale when frps unreachable")
	}
}
