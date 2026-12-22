package store

import (
	"database/sql"
	"path/filepath"
	"testing"
	"time"

	_ "modernc.org/sqlite"
)

func timeNow() time.Time { return time.Now() }

func openTest(t *testing.T) *Store {
	t.Helper()
	st, err := Open(filepath.Join(t.TempDir(), "data"))
	if err != nil {
		t.Fatalf("open: %v", err)
	}
	t.Cleanup(func() { st.Close() })
	return st
}

func TestSettingsSeedAndUpdate(t *testing.T) {
	st := openTest(t)
	if err := st.SeedSettings(map[string]string{"domain": "frp.example.com", "public_host": "1.2.3.4"}); err != nil {
		t.Fatal(err)
	}
	if err := st.SetSetting("domain", "changed.example"); err != nil {
		t.Fatal(err)
	}
	if err := st.SeedSettings(map[string]string{"domain": "frp.example.com"}); err != nil {
		t.Fatal(err)
	}
	v, err := st.GetSetting("domain")
	if err != nil || v != "changed.example" {
		t.Fatalf("domain = %q err=%v", v, err)
	}
	if _, err := st.GetSetting("missing"); err != ErrNotFound {
		t.Fatalf("missing key should be ErrNotFound, got %v", err)
	}
	if v, err := st.GetSetting("schema_version"); err != nil || v != "2" {
		t.Fatalf("schema_version = %q err=%v", v, err)
	}
}

func TestTunnelCRUD(t *testing.T) {
	st := openTest(t)
	if err := st.CreateTunnel(&Tunnel{ID: "t_1", Name: "home", Note: "n", AgentKey: "k1", Enabled: true}); err != nil {
		t.Fatal(err)
	}
	got, err := st.GetTunnel("t_1")
	if err != nil || got.Name != "home" || got.AgentKey != "k1" || !got.Enabled {
		t.Fatalf("tunnel = %+v err=%v", got, err)
	}
	if err := st.UpdateTunnel("t_1", map[string]any{"name": "renamed", "note": "n2", "enabled": 0}); err != nil {
		t.Fatal(err)
	}
	got, _ = st.GetTunnel("t_1")
	if got.Name != "renamed" || got.Note != "n2" || got.Enabled {
		t.Fatalf("updated tunnel = %+v", got)
	}
	if err := st.RotateTunnelKey("t_1", "newkey"); err != nil {
		t.Fatal(err)
	}
	got, _ = st.GetTunnel("t_1")
	if got.AgentKey != "newkey" {
		t.Fatal("key not rotated")
	}
	if _, err := st.GetTunnel("missing"); err != ErrNotFound {
		t.Fatalf("missing tunnel should be ErrNotFound, got %v", err)
	}
}

func TestRuleCRUDAndCascade(t *testing.T) {
	st := openTest(t)
	_ = st.CreateTunnel(&Tunnel{ID: "t_1", Name: "home", AgentKey: "k"})
	r := &Rule{ID: "r_1", TunnelID: "t_1", Name: "nas", Type: "http", Domain: "nas.example.com", LocalIP: "127.0.0.1", LocalPort: 8080, Enabled: true}
	if err := st.CreateRule(r); err != nil {
		t.Fatal(err)
	}
	if err := st.CreateRule(&Rule{ID: "r_2", TunnelID: "t_1", Name: "ssh", Type: "tcp", LocalIP: "127.0.0.1", LocalPort: 22, RemotePort: 20000, Enabled: true}); err != nil {
		t.Fatal(err)
	}

	rules, err := st.ListRulesByTunnel("t_1")
	if err != nil || len(rules) != 2 {
		t.Fatalf("rules = %v err=%v", rules, err)
	}
	if n, _ := st.CountRulesByTunnel("t_1"); n != 2 {
		t.Fatalf("count = %d", n)
	}

	if err := st.UpdateRule("r_1", map[string]any{"name": "nas2", "enabled": 0}); err != nil {
		t.Fatal(err)
	}
	got, _ := st.GetRule("r_1")
	if got.Name != "nas2" || got.Enabled {
		t.Fatalf("updated rule = %+v", got)
	}

	// Delete tunnel cascades rules.
	if err := st.DeleteTunnel("t_1"); err != nil {
		t.Fatal(err)
	}
	if _, err := st.GetRule("r_1"); err != ErrNotFound {
		t.Fatal("rule should be cascade-deleted")
	}
	if _, err := st.GetRule("r_2"); err != ErrNotFound {
		t.Fatal("rule r_2 should be cascade-deleted")
	}
	if _, err := st.GetTunnel("t_1"); err != ErrNotFound {
		t.Fatal("tunnel should be gone")
	}
}

func TestDomainUniqueness(t *testing.T) {
	st := openTest(t)
	_ = st.CreateTunnel(&Tunnel{ID: "t_1", Name: "home", AgentKey: "k"})
	if err := st.CreateRule(&Rule{ID: "r_1", TunnelID: "t_1", Name: "a", Type: "http", Domain: "nas.example.com", LocalIP: "127.0.0.1", LocalPort: 80}); err != nil {
		t.Fatal(err)
	}
	if ok, _ := st.DomainExists("nas.example.com", ""); !ok {
		t.Fatal("domain should exist")
	}
	if ok, _ := st.DomainExists("nas.example.com", "r_1"); ok {
		t.Fatal("should exclude self")
	}
	if ok, _ := st.DomainExists("other.example.com", ""); ok {
		t.Fatal("other domain should not exist")
	}
	// Unique index rejects a duplicate domain (even across different tunnels).
	_ = st.CreateTunnel(&Tunnel{ID: "t_2", Name: "home2", AgentKey: "k2"})
	if err := st.CreateRule(&Rule{ID: "r_2", TunnelID: "t_2", Name: "a", Type: "http", Domain: "nas.example.com", LocalIP: "127.0.0.1", LocalPort: 80}); err == nil {
		t.Fatal("duplicate domain should violate unique index")
	}
}

func TestPortUniquenessPerType(t *testing.T) {
	st := openTest(t)
	_ = st.CreateTunnel(&Tunnel{ID: "t_1", Name: "home", AgentKey: "k"})
	if err := st.CreateRule(&Rule{ID: "r_tcp", TunnelID: "t_1", Name: "ssh", Type: "tcp", LocalIP: "127.0.0.1", LocalPort: 22, RemotePort: 20000}); err != nil {
		t.Fatal(err)
	}
	if ok, _ := st.RemotePortExists("tcp", 20000, ""); !ok {
		t.Fatal("tcp port should exist")
	}
	if ok, _ := st.RemotePortExists("udp", 20000, ""); ok {
		t.Fatal("udp port should not conflict with tcp")
	}
	if ok, _ := st.RemotePortExists("tcp", 20000, "r_tcp"); ok {
		t.Fatal("should exclude self")
	}
}

func TestSamplesAndCounters(t *testing.T) {
	st := openTest(t)
	if err := st.UpsertSample(3600, "r_1", 10, 20, 1); err != nil {
		t.Fatal(err)
	}
	if err := st.UpsertSample(3600, "r_1", 5, 5, 2); err != nil {
		t.Fatal(err)
	}
	if err := st.UpsertSample(7200, "r_1", 100, 0, 0); err != nil {
		t.Fatal(err)
	}
	in, out, err := st.SumTraffic(0, 3601, "r_1")
	if err != nil || in != 15 || out != 25 {
		t.Fatalf("sum = %d/%d err=%v", in, out, err)
	}
	smps, err := st.QuerySamples(0, 10000)
	if err != nil || len(smps) != 2 {
		t.Fatalf("samples = %v err=%v", smps, err)
	}
	if smps[0].RuleID != "r_1" {
		t.Fatalf("sample rule id = %q", smps[0].RuleID)
	}
	if err := st.SaveCounters(map[string][2]int64{"r_1": {7, 8}}); err != nil {
		t.Fatal(err)
	}
	m, err := st.LoadCounters()
	if err != nil || m["r_1"][0] != 7 || m["r_1"][1] != 8 {
		t.Fatalf("counters = %v err=%v", m, err)
	}
}

func TestAuditAndEvents(t *testing.T) {
	st := openTest(t)
	for i := 0; i < 3; i++ {
		if err := st.CreateAudit("tunnel", "create", "t_1", "x", "admin"); err != nil {
			t.Fatal(err)
		}
	}
	if err := st.CreateAudit("gateway", "update", "public_host", "y", "admin"); err != nil {
		t.Fatal(err)
	}
	items, err := st.ListAudit("tunnel", 2)
	if err != nil || len(items) != 2 {
		t.Fatalf("audit = %v err=%v", items, err)
	}
	n, _ := st.CountAudit("tunnel")
	if n != 3 {
		t.Fatalf("count = %d", n)
	}
	if err := st.CreateEvent(timeNow(), "t_1", "r_1", "online", "up"); err != nil {
		t.Fatal(err)
	}
	evs, err := st.ListEvents(10)
	if err != nil || len(evs) != 1 || evs[0].Type != "online" || evs[0].TunnelID != "t_1" || evs[0].RuleID != "r_1" {
		t.Fatalf("events = %v err=%v", evs, err)
	}
}

// createV1DB builds a v1-schema database in dir and returns its path.
func createV1DB(t *testing.T, dir string) {
	t.Helper()
	db, err := sql.Open("sqlite", "file:"+filepath.Join(dir, "lanqiao.db"))
	if err != nil {
		t.Fatal(err)
	}
	defer db.Close()
	stmts := []string{
		`CREATE TABLE nodes (
			id TEXT PRIMARY KEY, name TEXT NOT NULL, agent_key TEXT NOT NULL,
			note TEXT NOT NULL DEFAULT '', created_at TEXT NOT NULL,
			last_seen_at TEXT, remote_addr TEXT NOT NULL DEFAULT '',
			version TEXT NOT NULL DEFAULT '', hostname TEXT NOT NULL DEFAULT '')`,
		`CREATE TABLE tunnels (
			id TEXT PRIMARY KEY, name TEXT NOT NULL,
			type TEXT NOT NULL CHECK (type IN ('http','tcp','udp')),
			node_id TEXT NOT NULL REFERENCES nodes(id) ON DELETE CASCADE,
			subdomain TEXT NOT NULL DEFAULT '',
			local_ip TEXT NOT NULL, local_port INTEGER NOT NULL,
			remote_port INTEGER NOT NULL DEFAULT 0, enabled INTEGER NOT NULL DEFAULT 1,
			created_at TEXT NOT NULL, updated_at TEXT NOT NULL, revision INTEGER NOT NULL DEFAULT 1)`,
		`CREATE INDEX idx_tunnels_node ON tunnels(node_id)`,
		`CREATE INDEX idx_tunnels_subdomain ON tunnels(subdomain)`,
		`CREATE INDEX idx_tunnels_remote ON tunnels(type, remote_port)`,
		`CREATE TABLE settings (key TEXT PRIMARY KEY, value TEXT NOT NULL)`,
	}
	for _, st := range stmts {
		if _, err := db.Exec(st); err != nil {
			t.Fatal(err)
		}
	}
	inserts := []string{
		`INSERT INTO nodes(id,name,agent_key,note,created_at) VALUES('n_1','home','abcdef0123456789','note','2026-12-01T00:00:00Z')`,
		`INSERT INTO settings(key,value) VALUES('domain','frp.example.com')`,
		`INSERT INTO tunnels(id,name,type,node_id,subdomain,local_ip,local_port,remote_port,enabled,created_at,updated_at,revision)
			VALUES('t_1','nas','http','n_1','nas','127.0.0.1',8080,0,1,'2026-12-01T01:00:00Z','2026-12-01T01:00:00Z',1)`,
		`INSERT INTO tunnels(id,name,type,node_id,subdomain,local_ip,local_port,remote_port,enabled,created_at,updated_at,revision)
			VALUES('t_2','ssh','tcp','n_1','','127.0.0.1',22,20022,1,'2026-12-01T01:00:00Z','2026-12-01T01:00:00Z',1)`,
		`INSERT INTO tunnels(id,name,type,node_id,subdomain,local_ip,local_port,remote_port,enabled,created_at,updated_at,revision)
			VALUES('t_3','dns','udp','n_1','','127.0.0.1',53,20053,0,'2026-12-01T01:00:00Z','2026-12-01T01:00:00Z',1)`,
	}
	for _, st := range inserts {
		if _, err := db.Exec(st); err != nil {
			t.Fatal(err)
		}
	}
}

func TestMigrateV1ToV2(t *testing.T) {
	dir := t.TempDir()
	createV1DB(t, dir)

	st, err := Open(dir)
	if err != nil {
		t.Fatalf("open migrated store: %v", err)
	}
	defer st.Close()

	// Main tunnel keeps the node id, name, key and created_at.
	tunnels, err := st.ListTunnels()
	if err != nil || len(tunnels) != 1 {
		t.Fatalf("tunnels = %v err=%v", tunnels, err)
	}
	tu := tunnels[0]
	if tu.ID != "n_1" || tu.Name != "home" || tu.AgentKey != "abcdef0123456789" || tu.Note != "note" {
		t.Fatalf("migrated tunnel = %+v", tu)
	}
	if tu.CreatedAt != "2026-12-01T00:00:00Z" {
		t.Fatalf("created_at not preserved: %q", tu.CreatedAt)
	}

	// Rules: old tunnel id preserved, HTTP domain = nas.<platform domain>.
	rules, err := st.ListRules()
	if err != nil || len(rules) != 3 {
		t.Fatalf("rules = %v err=%v", rules, err)
	}
	byID := map[string]*Rule{}
	for _, r := range rules {
		byID[r.ID] = r
	}
	httpRule := byID["t_1"]
	if httpRule == nil || httpRule.Type != "http" || httpRule.Domain != "nas.frp.example.com" || httpRule.TunnelID != "n_1" {
		t.Fatalf("http rule = %+v", httpRule)
	}
	if tcp := byID["t_2"]; tcp == nil || tcp.Type != "tcp" || tcp.RemotePort != 20022 {
		t.Fatalf("tcp rule = %+v", tcp)
	}
	if udp := byID["t_3"]; udp == nil || udp.Type != "udp" || udp.Enabled {
		t.Fatalf("udp rule = %+v", udp)
	}

	// Legacy tables exist.
	if !st.tableExists("legacy_nodes") || !st.tableExists("legacy_tunnels") {
		t.Fatal("legacy tables should exist")
	}
	if st.tableExists("nodes") {
		t.Fatal("nodes should be renamed away")
	}

	// schema_version = 2.
	if v, err := st.GetSetting("schema_version"); err != nil || v != "2" {
		t.Fatalf("schema_version = %q err=%v", v, err)
	}

	// Idempotent: re-opening must not duplicate anything.
	st.Close()
	st2, err := Open(dir)
	if err != nil {
		t.Fatalf("reopen: %v", err)
	}
	defer st2.Close()
	if n := st2.countTable("tunnels"); n != 1 {
		t.Fatalf("after reopen tunnels = %d", n)
	}
	if n := st2.countTable("rules"); n != 3 {
		t.Fatalf("after reopen rules = %d", n)
	}
}
