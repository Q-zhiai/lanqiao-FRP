package store

import (
	"database/sql"
	"encoding/json"
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"sort"
	"strings"
	"sync"
	"time"

	_ "modernc.org/sqlite"
)

var ErrNotFound = errors.New("not found")

// Store wraps the SQLite database.
type Store struct {
	db  *sql.DB
	dir string
	mu  sync.Mutex // serializes writes where multi-step transactions are needed
}

// Open opens (creating if necessary) the SQLite database under dataDir.
func Open(dataDir string) (*Store, error) {
	if err := os.MkdirAll(dataDir, 0o700); err != nil {
		return nil, fmt.Errorf("创建数据目录失败: %w", err)
	}
	dbPath := filepath.Join(dataDir, "lanqiao.db")
	dsn := "file:" + dbPath + "?_pragma=busy_timeout(5000)&_pragma=foreign_keys(1)"
	db, err := sql.Open("sqlite", dsn)
	if err != nil {
		return nil, fmt.Errorf("打开数据库失败: %w", err)
	}
	db.SetMaxOpenConns(4)
	db.SetConnMaxIdleTime(5 * time.Minute)

	if _, err := db.Exec("PRAGMA journal_mode=WAL"); err != nil {
		db.Close()
		return nil, fmt.Errorf("启用 WAL 失败: %w", err)
	}
	if _, err := db.Exec("PRAGMA synchronous=NORMAL"); err != nil {
		db.Close()
		return nil, fmt.Errorf("设置 synchronous 失败: %w", err)
	}

	s := &Store{db: db, dir: dataDir}
	if err := s.migrate(); err != nil {
		db.Close()
		return nil, err
	}
	// Best-effort: keep the database readable by the service user only.
	_ = os.Chmod(dbPath, 0o600)
	return s, nil
}

// baseStmts create the tables that are unchanged between v1 and v2 (except
// that samples.tunnel_id / events.node_id now carry v2 identifiers).
var baseStmts = []string{
	`CREATE TABLE IF NOT EXISTS settings (
		key TEXT PRIMARY KEY,
		value TEXT NOT NULL
	)`,
	`CREATE TABLE IF NOT EXISTS audit (
		id INTEGER PRIMARY KEY AUTOINCREMENT,
		ts TEXT NOT NULL,
		category TEXT NOT NULL,
		action TEXT NOT NULL,
		target TEXT NOT NULL DEFAULT '',
		detail TEXT NOT NULL DEFAULT '',
		actor TEXT NOT NULL DEFAULT ''
	)`,
	`CREATE INDEX IF NOT EXISTS idx_audit_ts ON audit(ts)`,
	`CREATE TABLE IF NOT EXISTS samples (
		ts INTEGER NOT NULL,
		tunnel_id TEXT NOT NULL,
		traffic_in INTEGER NOT NULL DEFAULT 0,
		traffic_out INTEGER NOT NULL DEFAULT 0,
		conns INTEGER NOT NULL DEFAULT 0,
		PRIMARY KEY (ts, tunnel_id)
	)`,
	`CREATE INDEX IF NOT EXISTS idx_samples_ts ON samples(ts)`,
	`CREATE TABLE IF NOT EXISTS events (
		id INTEGER PRIMARY KEY AUTOINCREMENT,
		ts TEXT NOT NULL,
		node_id TEXT NOT NULL DEFAULT '',
		tunnel_id TEXT NOT NULL DEFAULT '',
		type TEXT NOT NULL,
		message TEXT NOT NULL DEFAULT ''
	)`,
	`CREATE INDEX IF NOT EXISTS idx_events_ts ON events(ts)`,
	`CREATE TABLE IF NOT EXISTS persist (
		key TEXT PRIMARY KEY,
		value TEXT NOT NULL
	)`,
}

// v2Stmts create the v2 main-tunnel and rule tables.
var v2Stmts = []string{
	`CREATE TABLE IF NOT EXISTS tunnels (
		id         TEXT PRIMARY KEY,
		name       TEXT NOT NULL,
		note       TEXT NOT NULL DEFAULT '',
		agent_key  TEXT NOT NULL,
		enabled    INTEGER NOT NULL DEFAULT 1,
		created_at TEXT NOT NULL,
		updated_at TEXT NOT NULL
	)`,
	`CREATE TABLE IF NOT EXISTS rules (
		id          TEXT PRIMARY KEY,
		tunnel_id   TEXT NOT NULL REFERENCES tunnels(id) ON DELETE CASCADE,
		name        TEXT NOT NULL,
		type        TEXT NOT NULL,
		domain      TEXT NOT NULL DEFAULT '',
		local_ip    TEXT NOT NULL,
		local_port  INTEGER NOT NULL,
		remote_port INTEGER NOT NULL DEFAULT 0,
		enabled     INTEGER NOT NULL DEFAULT 1,
		created_at  TEXT NOT NULL,
		updated_at  TEXT NOT NULL
	)`,
	`CREATE INDEX IF NOT EXISTS idx_rules_tunnel ON rules(tunnel_id)`,
	`CREATE UNIQUE INDEX IF NOT EXISTS uq_rules_domain ON rules(domain) WHERE domain <> ''`,
	`CREATE UNIQUE INDEX IF NOT EXISTS uq_rules_port ON rules(type, remote_port) WHERE remote_port > 0`,
}

func (s *Store) execStatements(stmts []string) error {
	for _, st := range stmts {
		if _, err := s.db.Exec(st); err != nil {
			return fmt.Errorf("迁移失败: %w", err)
		}
	}
	return nil
}

func (s *Store) tableExists(name string) bool {
	var n int
	err := s.db.QueryRow(`SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?`, name).Scan(&n)
	return err == nil && n > 0
}

func (s *Store) tableHasColumn(table, column string) bool {
	rows, err := s.db.Query(`PRAGMA table_info(` + table + `)`)
	if err != nil {
		return false
	}
	defer rows.Close()
	for rows.Next() {
		var cid, notnull, pk int
		var name, typ string
		var dflt any
		if err := rows.Scan(&cid, &name, &typ, &notnull, &dflt, &pk); err != nil {
			return false
		}
		if name == column {
			return true
		}
	}
	return false
}

func (s *Store) countTable(name string) int {
	var n int
	if err := s.db.QueryRow(`SELECT COUNT(*) FROM ` + name).Scan(&n); err != nil {
		return 0
	}
	return n
}

func (s *Store) renameTable(from, to string) error {
	_, err := s.db.Exec(`ALTER TABLE ` + from + ` RENAME TO ` + to)
	return err
}

// migrate creates the v2 schema and performs the one-time v1→v2 data
// migration (nodes→tunnels, old tunnels→rules, old tables renamed legacy_*).
// It is idempotent: legacy tables are renamed away on the first run, so a
// subsequent Open() sees no `nodes` table and skips the data copy.
func (s *Store) migrate() error {
	if err := s.execStatements(baseStmts); err != nil {
		return err
	}

	// Rename legacy v1 tables out of the way before creating the new `tunnels`
	// table (whose name collides with the v1 tunnels table).
	if s.tableExists("nodes") {
		if err := s.renameTable("nodes", "legacy_nodes"); err != nil {
			return fmt.Errorf("迁移失败（改名 nodes）: %w", err)
		}
	}
	// The v1 tunnels table has a node_id column; the v2 tunnels table has agent_key.
	if s.tableExists("tunnels") && s.tableHasColumn("tunnels", "node_id") {
		if err := s.renameTable("tunnels", "legacy_tunnels"); err != nil {
			return fmt.Errorf("迁移失败（改名 tunnels）: %w", err)
		}
	}

	if err := s.execStatements(v2Stmts); err != nil {
		return err
	}

	// Data migration: only when legacy records exist and the new tunnels table
	// is still empty (never overwrites already-migrated data).
	hasLegacy := s.tableExists("legacy_nodes") || s.tableExists("legacy_tunnels")
	if hasLegacy && s.countTable("tunnels") == 0 {
		if err := s.migrateV1Data(); err != nil {
			return err
		}
	}

	// Record the schema version (v2).
	if err := s.SetSetting("schema_version", "2"); err != nil {
		return fmt.Errorf("迁移失败（写入 schema_version）: %w", err)
	}
	return nil
}

// migrateV1Data copies legacy_nodes → tunnels and legacy_tunnels → rules.
// The main tunnel keeps the node ID and the rule keeps the old tunnel ID, so
// frpc `user = lq-<id>` and proxy names stay byte-identical for existing agents.
func (s *Store) migrateV1Data() error {
	domain := ""
	if v, err := s.GetSetting("domain"); err == nil {
		domain = strings.ToLower(strings.TrimSuffix(strings.TrimSpace(v), "."))
	}
	if domain == "" {
		// Default platform domain (matches LQ_DOMAIN default) for legacy DBs
		// where the domain setting was never seeded.
		domain = "frp.example.com"
	}

	now := time.Now().UTC().Format(time.RFC3339)

	if s.tableExists("legacy_nodes") {
		rows, err := s.db.Query(`SELECT id,name,agent_key,note,created_at FROM legacy_nodes ORDER BY rowid ASC`)
		if err != nil {
			return fmt.Errorf("迁移失败（读取 legacy_nodes）: %w", err)
		}
		type oldNode struct {
			id, name, agentKey, note, createdAt string
		}
		var nodes []oldNode
		for rows.Next() {
			var n oldNode
			if err := rows.Scan(&n.id, &n.name, &n.agentKey, &n.note, &n.createdAt); err != nil {
				rows.Close()
				return err
			}
			nodes = append(nodes, n)
		}
		rows.Close()
		if err := rows.Err(); err != nil {
			return err
		}
		for _, n := range nodes {
			if _, err := s.db.Exec(`INSERT INTO tunnels(id,name,note,agent_key,enabled,created_at,updated_at) VALUES(?,?,?,?,1,?,?)`,
				n.id, n.name, n.note, n.agentKey, n.createdAt, now); err != nil {
				return fmt.Errorf("迁移失败（写入主隧道）: %w", err)
			}
		}
	}

	if s.tableExists("legacy_tunnels") {
		rows, err := s.db.Query(`SELECT id,name,type,node_id,subdomain,local_ip,local_port,remote_port,enabled,created_at,updated_at FROM legacy_tunnels ORDER BY rowid ASC`)
		if err != nil {
			return fmt.Errorf("迁移失败（读取 legacy_tunnels）: %w", err)
		}
		type oldTunnel struct {
			id, name, typ, nodeID, subdomain, localIP, createdAt, updatedAt string
			localPort, remotePort, enabled                                  int
		}
		var tunnels []oldTunnel
		for rows.Next() {
			var t oldTunnel
			if err := rows.Scan(&t.id, &t.name, &t.typ, &t.nodeID, &t.subdomain, &t.localIP,
				&t.localPort, &t.remotePort, &t.enabled, &t.createdAt, &t.updatedAt); err != nil {
				rows.Close()
				return err
			}
			tunnels = append(tunnels, t)
		}
		rows.Close()
		if err := rows.Err(); err != nil {
			return err
		}
		for _, t := range tunnels {
			ruleDomain := ""
			if t.typ == "http" {
				if sub := strings.ToLower(strings.TrimSpace(t.subdomain)); sub != "" {
					ruleDomain = sub + "." + domain
				}
			}
			if _, err := s.db.Exec(`INSERT INTO rules(id,tunnel_id,name,type,domain,local_ip,local_port,remote_port,enabled,created_at,updated_at) VALUES(?,?,?,?,?,?,?,?,?,?,?)`,
				t.id, t.nodeID, t.name, t.typ, ruleDomain, t.localIP, t.localPort, t.remotePort,
				t.enabled, t.createdAt, t.updatedAt); err != nil {
				return fmt.Errorf("迁移失败（写入规则）: %w", err)
			}
		}
	}
	return nil
}

func (s *Store) DB() *sql.DB      { return s.db }
func (s *Store) Close() error { return s.db.Close() }

func (s *Store) DBPath() string { return filepath.Join(s.dir, "lanqiao.db") }

// SnapshotTo writes a consistent standalone copy of the database to dst.
// Used by the migration export endpoint (VACUUM INTO keeps WAL state consistent).
func (s *Store) SnapshotTo(dst string) error {
	if err := os.Remove(dst); err != nil && !os.IsNotExist(err) {
		return err
	}
	_, err := s.db.Exec(`VACUUM INTO ?`, dst)
	return err
}

func (s *Store) Dir() string { return s.dir }

// ---- settings ----

func (s *Store) GetSetting(key string) (string, error) {
	var v string
	err := s.db.QueryRow(`SELECT value FROM settings WHERE key=?`, key).Scan(&v)
	if errors.Is(err, sql.ErrNoRows) {
		return "", ErrNotFound
	}
	return v, err
}

func (s *Store) Settings() (map[string]string, error) {
	rows, err := s.db.Query(`SELECT key, value FROM settings`)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	m := map[string]string{}
	for rows.Next() {
		var k, v string
		if err := rows.Scan(&k, &v); err != nil {
			return nil, err
		}
		m[k] = v
	}
	return m, rows.Err()
}

func (s *Store) SetSetting(key, value string) error {
	_, err := s.db.Exec(`INSERT INTO settings(key,value) VALUES(?,?)
		ON CONFLICT(key) DO UPDATE SET value=excluded.value`, key, value)
	return err
}

// SeedSettings inserts settings only when missing.
func (s *Store) SeedSettings(defaults map[string]string) error {
	for k, v := range defaults {
		if _, err := s.GetSetting(k); errors.Is(err, ErrNotFound) {
			if err := s.SetSetting(k, v); err != nil {
				return err
			}
		}
	}
	return nil
}

// ---- admin ----

func (s *Store) GetAdminHash() (string, error) {
	v, err := s.GetSetting("admin_password_hash")
	if errors.Is(err, ErrNotFound) {
		return "", ErrNotFound
	}
	return v, err
}

func (s *Store) SetAdminHash(hash string) error {
	return s.SetSetting("admin_password_hash", hash)
}

// ---- tunnels (main tunnels) ----

func scanTunnel(row interface{ Scan(...any) error }) (*Tunnel, error) {
	t := &Tunnel{}
	var enabled int
	if err := row.Scan(&t.ID, &t.Name, &t.Note, &t.AgentKey, &enabled, &t.CreatedAt, &t.UpdatedAt); err != nil {
		return nil, err
	}
	t.Enabled = enabled != 0
	return t, nil
}

const tunnelCols = `id, name, note, agent_key, enabled, created_at, updated_at`

func (s *Store) ListTunnels() ([]*Tunnel, error) {
	rows, err := s.db.Query(`SELECT ` + tunnelCols + ` FROM tunnels ORDER BY created_at ASC, rowid ASC`)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	var out []*Tunnel
	for rows.Next() {
		t, err := scanTunnel(rows)
		if err != nil {
			return nil, err
		}
		out = append(out, t)
	}
	return out, rows.Err()
}

func (s *Store) GetTunnel(id string) (*Tunnel, error) {
	t, err := scanTunnel(s.db.QueryRow(`SELECT `+tunnelCols+` FROM tunnels WHERE id=?`, id))
	if errors.Is(err, sql.ErrNoRows) {
		return nil, ErrNotFound
	}
	return t, err
}

func (s *Store) CreateTunnel(t *Tunnel) error {
	enabled := 0
	if t.Enabled {
		enabled = 1
	}
	now := time.Now().UTC().Format(time.RFC3339)
	t.CreatedAt, t.UpdatedAt = now, now
	_, err := s.db.Exec(`INSERT INTO tunnels(id,name,note,agent_key,enabled,created_at,updated_at)
		VALUES(?,?,?,?,?,?,?)`,
		t.ID, t.Name, t.Note, t.AgentKey, enabled, t.CreatedAt, t.UpdatedAt)
	return err
}

// UpdateTunnel applies a partial update via a field map (keys are fixed by the caller).
func (s *Store) UpdateTunnel(id string, fields map[string]any) error {
	if len(fields) == 0 {
		return nil
	}
	fields["updated_at"] = time.Now().UTC().Format(time.RFC3339)
	keys := make([]string, 0, len(fields))
	for k := range fields {
		keys = append(keys, k)
	}
	sort.Strings(keys)
	sets := make([]string, 0, len(keys))
	args := make([]any, 0, len(keys)+1)
	for _, k := range keys {
		sets = append(sets, k+"=?")
		args = append(args, fields[k])
	}
	args = append(args, id)
	_, err := s.db.Exec(`UPDATE tunnels SET `+strings.Join(sets, ", ")+` WHERE id=?`, args...)
	return err
}

func (s *Store) RotateTunnelKey(id, newKey string) error {
	_, err := s.db.Exec(`UPDATE tunnels SET agent_key=?, updated_at=? WHERE id=?`,
		newKey, time.Now().UTC().Format(time.RFC3339), id)
	return err
}

// DeleteTunnel removes a main tunnel; rules are cascade-deleted via FK,
// samples are preserved (they reference rule IDs, no FK).
func (s *Store) DeleteTunnel(id string) error {
	_, err := s.db.Exec(`DELETE FROM tunnels WHERE id=?`, id)
	return err
}

// ---- rules ----

func scanRule(row interface{ Scan(...any) error }) (*Rule, error) {
	r := &Rule{}
	var enabled int
	if err := row.Scan(&r.ID, &r.TunnelID, &r.Name, &r.Type, &r.Domain, &r.LocalIP,
		&r.LocalPort, &r.RemotePort, &enabled, &r.CreatedAt, &r.UpdatedAt); err != nil {
		return nil, err
	}
	r.Enabled = enabled != 0
	return r, nil
}

const ruleCols = `id, tunnel_id, name, type, domain, local_ip, local_port, remote_port, enabled, created_at, updated_at`

func (s *Store) ListRules() ([]*Rule, error) {
	rows, err := s.db.Query(`SELECT ` + ruleCols + ` FROM rules ORDER BY created_at ASC, rowid ASC`)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	var out []*Rule
	for rows.Next() {
		r, err := scanRule(rows)
		if err != nil {
			return nil, err
		}
		out = append(out, r)
	}
	return out, rows.Err()
}

func (s *Store) ListRulesByTunnel(tunnelID string) ([]*Rule, error) {
	rows, err := s.db.Query(`SELECT `+ruleCols+` FROM rules WHERE tunnel_id=? ORDER BY created_at ASC, rowid ASC`, tunnelID)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	var out []*Rule
	for rows.Next() {
		r, err := scanRule(rows)
		if err != nil {
			return nil, err
		}
		out = append(out, r)
	}
	return out, rows.Err()
}

func (s *Store) GetRule(id string) (*Rule, error) {
	r, err := scanRule(s.db.QueryRow(`SELECT `+ruleCols+` FROM rules WHERE id=?`, id))
	if errors.Is(err, sql.ErrNoRows) {
		return nil, ErrNotFound
	}
	return r, err
}

func (s *Store) CreateRule(r *Rule) error {
	enabled := 0
	if r.Enabled {
		enabled = 1
	}
	now := time.Now().UTC().Format(time.RFC3339)
	r.CreatedAt, r.UpdatedAt = now, now
	_, err := s.db.Exec(`INSERT INTO rules(id,tunnel_id,name,type,domain,local_ip,local_port,remote_port,enabled,created_at,updated_at)
		VALUES(?,?,?,?,?,?,?,?,?,?,?)`,
		r.ID, r.TunnelID, r.Name, r.Type, r.Domain, r.LocalIP, r.LocalPort, r.RemotePort, enabled, r.CreatedAt, r.UpdatedAt)
	return err
}

// UpdateRule applies a partial update via a field map (keys are fixed by the caller).
func (s *Store) UpdateRule(id string, fields map[string]any) error {
	if len(fields) == 0 {
		return nil
	}
	fields["updated_at"] = time.Now().UTC().Format(time.RFC3339)
	keys := make([]string, 0, len(fields))
	for k := range fields {
		keys = append(keys, k)
	}
	sort.Strings(keys)
	sets := make([]string, 0, len(keys))
	args := make([]any, 0, len(keys)+1)
	for _, k := range keys {
		sets = append(sets, k+"=?")
		args = append(args, fields[k])
	}
	args = append(args, id)
	_, err := s.db.Exec(`UPDATE rules SET `+strings.Join(sets, ", ")+` WHERE id=?`, args...)
	return err
}

func (s *Store) DeleteRule(id string) error {
	_, err := s.db.Exec(`DELETE FROM rules WHERE id=?`, id)
	return err
}

func (s *Store) CountRulesByTunnel(tunnelID string) (int, error) {
	var n int
	err := s.db.QueryRow(`SELECT COUNT(*) FROM rules WHERE tunnel_id=?`, tunnelID).Scan(&n)
	return n, err
}

// DomainExists reports whether another HTTP rule already uses the (normalized, lowercase) domain.
func (s *Store) DomainExists(domain, excludeRuleID string) (bool, error) {
	var n int
	if excludeRuleID == "" {
		err := s.db.QueryRow(`SELECT COUNT(*) FROM rules WHERE domain=?`, domain).Scan(&n)
		return n > 0, err
	}
	err := s.db.QueryRow(`SELECT COUNT(*) FROM rules WHERE domain=? AND id<>?`, domain, excludeRuleID).Scan(&n)
	return n > 0, err
}

// RemotePortExists reports whether the port is already used for the given type by another rule.
func (s *Store) RemotePortExists(typ string, port int, excludeRuleID string) (bool, error) {
	var n int
	if excludeRuleID == "" {
		err := s.db.QueryRow(`SELECT COUNT(*) FROM rules WHERE type=? AND remote_port=?`, typ, port).Scan(&n)
		return n > 0, err
	}
	err := s.db.QueryRow(`SELECT COUNT(*) FROM rules WHERE type=? AND remote_port=? AND id<>?`, typ, port, excludeRuleID).Scan(&n)
	return n > 0, err
}

// ---- audit ----

func (s *Store) CreateAudit(category, action, target, detail, actor string) error {
	ts := time.Now().UTC().Format(time.RFC3339)
	_, err := s.db.Exec(`INSERT INTO audit(ts,category,action,target,detail,actor) VALUES(?,?,?,?,?,?)`,
		ts, category, action, target, detail, actor)
	return err
}

func (s *Store) ListAudit(category string, limit int) ([]*Audit, error) {
	if limit <= 0 || limit > 500 {
		limit = 50
	}
	q := `SELECT id,ts,category,action,target,detail,actor FROM audit`
	args := []any{}
	if category != "" {
		q += ` WHERE category=?`
		args = append(args, category)
	}
	q += ` ORDER BY id DESC LIMIT ?`
	args = append(args, limit)
	rows, err := s.db.Query(q, args...)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	var out []*Audit
	for rows.Next() {
		a := &Audit{}
		if err := rows.Scan(&a.ID, &a.Ts, &a.Category, &a.Action, &a.Target, &a.Detail, &a.Actor); err != nil {
			return nil, err
		}
		out = append(out, a)
	}
	return out, rows.Err()
}

func (s *Store) CountAudit(category string) (int64, error) {
	q := `SELECT COUNT(*) FROM audit`
	args := []any{}
	if category != "" {
		q += ` WHERE category=?`
		args = append(args, category)
	}
	var n int64
	err := s.db.QueryRow(q, args...).Scan(&n)
	return n, err
}

// ---- samples ----

// UpsertSample adds traffic deltas into the hour bucket for a rule.
func (s *Store) UpsertSample(ts int64, ruleID string, in, out, conns int64) error {
	_, err := s.db.Exec(`INSERT INTO samples(ts,tunnel_id,traffic_in,traffic_out,conns) VALUES(?,?,?,?,?)
		ON CONFLICT(ts,tunnel_id) DO UPDATE SET
		traffic_in=traffic_in+excluded.traffic_in,
		traffic_out=traffic_out+excluded.traffic_out,
		conns=excluded.conns`,
		ts, ruleID, in, out, conns)
	return err
}

// QuerySamples returns samples in [start, end).
func (s *Store) QuerySamples(start, end int64) ([]*Sample, error) {
	rows, err := s.db.Query(`SELECT ts,tunnel_id,traffic_in,traffic_out,conns FROM samples WHERE ts>=? AND ts<? ORDER BY ts ASC`, start, end)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	var out []*Sample
	for rows.Next() {
		sm := &Sample{}
		if err := rows.Scan(&sm.Ts, &sm.RuleID, &sm.TrafficIn, &sm.TrafficOut, &sm.Conns); err != nil {
			return nil, err
		}
		out = append(out, sm)
	}
	return out, rows.Err()
}

// SumTraffic sums samples in [start, end); ruleID "" means all rules.
func (s *Store) SumTraffic(start, end int64, ruleID string) (in, out int64, err error) {
	q := `SELECT COALESCE(SUM(traffic_in),0), COALESCE(SUM(traffic_out),0) FROM samples WHERE ts>=? AND ts<?`
	args := []any{start, end}
	if ruleID != "" {
		q += ` AND tunnel_id=?`
		args = append(args, ruleID)
	}
	err = s.db.QueryRow(q, args...).Scan(&in, &out)
	return in, out, err
}

// ---- events ----

func (s *Store) CreateEvent(ts time.Time, tunnelID, ruleID, typ, message string) error {
	_, err := s.db.Exec(`INSERT INTO events(ts,node_id,tunnel_id,type,message) VALUES(?,?,?,?,?)`,
		ts.UTC().Format(time.RFC3339), tunnelID, ruleID, typ, message)
	return err
}

func (s *Store) ListEvents(limit int) ([]*Event, error) {
	if limit <= 0 || limit > 500 {
		limit = 50
	}
	rows, err := s.db.Query(`SELECT id,ts,node_id,tunnel_id,type,message FROM events ORDER BY id DESC LIMIT ?`, limit)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	var out []*Event
	for rows.Next() {
		e := &Event{}
		if err := rows.Scan(&e.ID, &e.Ts, &e.TunnelID, &e.RuleID, &e.Type, &e.Message); err != nil {
			return nil, err
		}
		out = append(out, e)
	}
	return out, rows.Err()
}

// ---- persist (generic key/value for counters) ----

func (s *Store) GetPersist(key string) (string, error) {
	var v string
	err := s.db.QueryRow(`SELECT value FROM persist WHERE key=?`, key).Scan(&v)
	if errors.Is(err, sql.ErrNoRows) {
		return "", ErrNotFound
	}
	return v, err
}

func (s *Store) SetPersist(key, value string) error {
	_, err := s.db.Exec(`INSERT INTO persist(key,value) VALUES(?,?)
		ON CONFLICT(key) DO UPDATE SET value=excluded.value`, key, value)
	return err
}

// LoadCounters reads the persisted per-rule traffic counters.
func (s *Store) LoadCounters() (map[string][2]int64, error) {
	raw, err := s.GetPersist("traffic_counters")
	if errors.Is(err, ErrNotFound) || raw == "" {
		return map[string][2]int64{}, nil
	}
	var m map[string][2]int64
	if err := json.Unmarshal([]byte(raw), &m); err != nil {
		return map[string][2]int64{}, nil
	}
	return m, nil
}

// SaveCounters persists the per-rule traffic counters.
func (s *Store) SaveCounters(m map[string][2]int64) error {
	b, err := json.Marshal(m)
	if err != nil {
		return err
	}
	return s.SetPersist("traffic_counters", string(b))
}
