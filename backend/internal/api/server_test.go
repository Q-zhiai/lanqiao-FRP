package api

import (
	"bytes"
	"encoding/json"
	"io"
	"log/slog"
	"net/http"
	"net/http/httptest"
	"path/filepath"
	"testing"

	"golang.org/x/crypto/bcrypt"

	"lanqiao/internal/frps"
	"lanqiao/internal/store"
)

func newTestServer(t *testing.T) (*Server, *store.Store) {
	t.Helper()
	st, err := store.Open(filepath.Join(t.TempDir(), "data"))
	if err != nil {
		t.Fatalf("open store: %v", err)
	}
	t.Cleanup(func() { st.Close() })

	if err := st.SeedSettings(map[string]string{
		"public_host":         "203.0.113.10",
		"panel_url":           "",
		"domain":              "frp.example.com",
		"domain_ready":        "false",
		"client_download_url": "",
		"server_timezone":     "Asia/Shanghai",
	}); err != nil {
		t.Fatal(err)
	}
	hash, _ := bcrypt.GenerateFromPassword([]byte("admin123"), 10)
	if err := st.SetAdminHash(string(hash)); err != nil {
		t.Fatal(err)
	}

	cfg := Config{
		DataDir:        filepath.Join(t.TempDir(), "data"),
		FrpsToken:      "test-token",
		PublicHost:     "203.0.113.10",
		Domain:         "frp.example.com",
		ServerTimezone: "Asia/Shanghai",
		Logger:         slog.New(slog.NewTextHandler(io.Discard, nil)),
	}
	// frps is unreachable in these tests; the API must still work.
	p := frps.NewPoller(frps.NewClient("http://127.0.0.1:1", "admin", "pw"), st)
	srv := NewServer(cfg, st, p)
	return srv, st
}

func doReq(t *testing.T, ts *httptest.Server, method, path string, body any, cookie string, headers map[string]string) *http.Response {
	t.Helper()
	var rd io.Reader
	if body != nil {
		b, err := json.Marshal(body)
		if err != nil {
			t.Fatal(err)
		}
		rd = bytes.NewReader(b)
	}
	req, err := http.NewRequest(method, ts.URL+path, rd)
	if err != nil {
		t.Fatal(err)
	}
	if body != nil {
		req.Header.Set("Content-Type", "application/json")
	}
	if cookie != "" {
		req.Header.Set("Cookie", "lq_session="+cookie)
	}
	for k, v := range headers {
		req.Header.Set(k, v)
	}
	resp, err := ts.Client().Do(req)
	if err != nil {
		t.Fatalf("%s %s: %v", method, path, err)
	}
	return resp
}

func decodeBody(t *testing.T, resp *http.Response, dst any) {
	t.Helper()
	defer resp.Body.Close()
	if err := json.NewDecoder(resp.Body).Decode(dst); err != nil {
		t.Fatalf("decode response: %v", err)
	}
}

func loginCookie(t *testing.T, ts *httptest.Server) string {
	t.Helper()
	resp := doReq(t, ts, "POST", "/api/auth/login", map[string]string{"username": "admin", "password": "admin123"}, "", nil)
	defer resp.Body.Close()
	if resp.StatusCode != http.StatusOK {
		t.Fatalf("login status %d", resp.StatusCode)
	}
	for _, c := range resp.Cookies() {
		if c.Name == "lq_session" {
			return c.Value
		}
	}
	t.Fatal("no session cookie")
	return ""
}

func createTunnel(t *testing.T, ts *httptest.Server, cookie, name string) tunnelView {
	t.Helper()
	resp := doReq(t, ts, "POST", "/api/tunnels", map[string]string{"name": name}, cookie, nil)
	if resp.StatusCode != http.StatusCreated {
		b, _ := io.ReadAll(resp.Body)
		resp.Body.Close()
		t.Fatalf("create tunnel status %d body %s", resp.StatusCode, b)
	}
	var v tunnelView
	decodeBody(t, resp, &v)
	return v
}

func TestAuthFlow(t *testing.T) {
	srv, _ := newTestServer(t)
	ts := httptest.NewServer(srv.Routes())
	defer ts.Close()

	// Wrong password.
	resp := doReq(t, ts, "POST", "/api/auth/login", map[string]string{"username": "admin", "password": "nope"}, "", nil)
	if resp.StatusCode != http.StatusUnauthorized {
		t.Fatalf("wrong password should be 401, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	cookie := loginCookie(t, ts)

	// me
	resp = doReq(t, ts, "GET", "/api/auth/me", nil, cookie, nil)
	var me map[string]any
	decodeBody(t, resp, &me)
	user, _ := me["user"].(map[string]any)
	if user["name"] != "admin" {
		t.Fatalf("me user = %v", me)
	}

	// Unauthorized access without cookie.
	resp = doReq(t, ts, "GET", "/api/tunnels", nil, "", nil)
	if resp.StatusCode != http.StatusUnauthorized {
		t.Fatalf("no cookie should be 401, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	// Logout.
	resp = doReq(t, ts, "POST", "/api/auth/logout", nil, cookie, nil)
	var lo map[string]bool
	decodeBody(t, resp, &lo)
	if !lo["ok"] {
		t.Fatal("logout should return ok")
	}
	resp = doReq(t, ts, "GET", "/api/auth/me", nil, cookie, nil)
	if resp.StatusCode != http.StatusUnauthorized {
		t.Fatalf("after logout me should be 401, got %d", resp.StatusCode)
	}
	resp.Body.Close()
}

func TestLoginRateLimit(t *testing.T) {
	srv, _ := newTestServer(t)
	ts := httptest.NewServer(srv.Routes())
	defer ts.Close()

	for i := 0; i < 5; i++ {
		resp := doReq(t, ts, "POST", "/api/auth/login", map[string]string{"username": "admin", "password": "bad"}, "", nil)
		resp.Body.Close()
	}
	resp := doReq(t, ts, "POST", "/api/auth/login", map[string]string{"username": "admin", "password": "admin123"}, "", nil)
	if resp.StatusCode != http.StatusTooManyRequests {
		t.Fatalf("6th attempt should be 429, got %d", resp.StatusCode)
	}
	resp.Body.Close()
}

func TestTunnelCRUD(t *testing.T) {
	srv, _ := newTestServer(t)
	ts := httptest.NewServer(srv.Routes())
	defer ts.Close()
	cookie := loginCookie(t, ts)

	created := createTunnel(t, ts, cookie, "home-ubuntu")
	if created.AgentKey == "" || len(created.AgentKey) != 32 {
		t.Fatalf("agent_key should be 32 hex, got %q", created.AgentKey)
	}
	if created.InstallURL == "" || created.InstallURL != "http://"+ts.Listener.Addr().String()+"/api/agent/install.sh?id="+created.ID+"&key="+created.AgentKey {
		t.Fatalf("install_url unexpected: %q", created.InstallURL)
	}
	if created.ConfigURL != "http://"+ts.Listener.Addr().String()+"/api/tunnels/"+created.ID+"/config" {
		t.Fatalf("config_url unexpected: %q", created.ConfigURL)
	}

	// List must NOT include full key.
	resp := doReq(t, ts, "GET", "/api/tunnels", nil, cookie, nil)
	var list struct {
		Items []tunnelView `json:"items"`
		Total int          `json:"total"`
	}
	decodeBody(t, resp, &list)
	if list.Total != 1 {
		t.Fatalf("total = %d", list.Total)
	}
	if list.Items[0].AgentKey != "" {
		t.Fatal("list must not leak agent_key")
	}
	if list.Items[0].AgentKeyMasked == "" {
		t.Fatal("list should include masked key")
	}
	if list.Items[0].ConfigHash == "" {
		t.Fatal("list should include config_hash")
	}

	// Single tunnel GET includes rules.
	resp = doReq(t, ts, "GET", "/api/tunnels/"+created.ID, nil, cookie, nil)
	var single tunnelView
	decodeBody(t, resp, &single)
	if single.Rules == nil {
		t.Fatal("single tunnel should include rules array")
	}

	// Rotate key.
	resp = doReq(t, ts, "POST", "/api/tunnels/"+created.ID+"/rotate-key", nil, cookie, nil)
	var rotated tunnelView
	decodeBody(t, resp, &rotated)
	if rotated.AgentKey == created.AgentKey {
		t.Fatal("rotate should change key")
	}

	// Access endpoint.
	resp = doReq(t, ts, "GET", "/api/tunnels/"+created.ID+"/access", nil, cookie, nil)
	var access map[string]string
	decodeBody(t, resp, &access)
	if access["agent_key"] != rotated.AgentKey || access["install_url"] == "" || access["config_url"] == "" {
		t.Fatalf("access = %v", access)
	}

	// Delete.
	resp = doReq(t, ts, "DELETE", "/api/tunnels/"+created.ID, nil, cookie, nil)
	var del map[string]bool
	decodeBody(t, resp, &del)
	if !del["ok"] {
		t.Fatal("delete should return ok")
	}
}

func TestRuleValidation(t *testing.T) {
	srv, _ := newTestServer(t)
	ts := httptest.NewServer(srv.Routes())
	defer ts.Close()
	cookie := loginCookie(t, ts)
	tun := createTunnel(t, ts, cookie, "home")

	// Reserved platform subdomain.
	resp := doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "x", "type": "http", "domain": "frp.frp.example.com", "local_port": 80}, cookie, nil)
	if resp.StatusCode != http.StatusBadRequest {
		t.Fatalf("reserved subdomain should be 400, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	// Common labels such as www are allowed for the owner's own services.
	resp = doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "www", "type": "http", "domain": "www.frp.example.com", "local_port": 80}, cookie, nil)
	if resp.StatusCode != http.StatusCreated {
		t.Fatalf("www subdomain should be allowed, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	// Invalid domain (single segment).
	resp = doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "x", "type": "http", "domain": "localhost", "local_port": 80}, cookie, nil)
	if resp.StatusCode != http.StatusBadRequest {
		t.Fatalf("single-segment domain should be 400, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	// Domain with scheme + path gets normalized.
	resp = doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "nas", "type": "http", "domain": "http://NAS.Example.com/path", "local_port": 80}, cookie, nil)
	if resp.StatusCode != http.StatusCreated {
		b, _ := io.ReadAll(resp.Body)
		resp.Body.Close()
		t.Fatalf("normalized domain status %d body %s", resp.StatusCode, b)
	}
	var created ruleView
	decodeBody(t, resp, &created)
	if created.Domain != "nas.example.com" {
		t.Fatalf("domain not normalized: %q", created.Domain)
	}
	if created.PublicURL != "http://nas.example.com" {
		t.Fatalf("public_url = %q", created.PublicURL)
	}

	// Duplicate domain (case-insensitive) -> 409.
	resp = doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "nas2", "type": "http", "domain": "NAS.Example.com", "local_port": 81}, cookie, nil)
	if resp.StatusCode != http.StatusConflict {
		t.Fatalf("duplicate domain should be 409, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	// Platform subdomain is valid.
	resp = doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "nasplat", "type": "http", "domain": "nas.frp.example.com", "local_port": 82}, cookie, nil)
	if resp.StatusCode != http.StatusCreated {
		b, _ := io.ReadAll(resp.Body)
		resp.Body.Close()
		t.Fatalf("platform subdomain status %d body %s", resp.StatusCode, b)
	}
	resp.Body.Close()

	// Invalid remote port.
	resp = doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "ssh", "type": "tcp", "local_port": 22, "remote_port": 100}, cookie, nil)
	if resp.StatusCode != http.StatusBadRequest {
		t.Fatalf("invalid remote port should be 400, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	// Valid tcp.
	resp = doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "ssh", "type": "tcp", "local_port": 22, "remote_port": 20000}, cookie, nil)
	if resp.StatusCode != http.StatusCreated {
		t.Fatalf("create tcp status %d", resp.StatusCode)
	}
	resp.Body.Close()

	// Duplicate tcp remote port.
	resp = doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "ssh2", "type": "tcp", "local_port": 23, "remote_port": 20000}, cookie, nil)
	if resp.StatusCode != http.StatusConflict {
		t.Fatalf("duplicate tcp port should be 409, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	// Same port, different type (udp) is allowed.
	resp = doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "dns", "type": "udp", "local_port": 53, "remote_port": 20000}, cookie, nil)
	if resp.StatusCode != http.StatusCreated {
		t.Fatalf("udp same port should be allowed, got %d", resp.StatusCode)
	}
	resp.Body.Close()
}

func TestRuleLimit(t *testing.T) {
	srv, _ := newTestServer(t)
	ts := httptest.NewServer(srv.Routes())
	defer ts.Close()
	cookie := loginCookie(t, ts)
	tun := createTunnel(t, ts, cookie, "home")

	for i := 0; i < maxRulesPerTunnel; i++ {
		resp := doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "r", "type": "tcp", "local_port": 22, "remote_port": 20000 + i}, cookie, nil)
		if resp.StatusCode != http.StatusCreated {
			b, _ := io.ReadAll(resp.Body)
			resp.Body.Close()
			t.Fatalf("rule %d status %d body %s", i, resp.StatusCode, b)
		}
		resp.Body.Close()
	}
	// 51st rule should be rejected.
	resp := doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "r", "type": "tcp", "local_port": 22, "remote_port": 20000 + maxRulesPerTunnel}, cookie, nil)
	if resp.StatusCode != http.StatusBadRequest {
		t.Fatalf("51st rule should be 400, got %d", resp.StatusCode)
	}
	resp.Body.Close()
}

func TestAgentConfigAndDownload(t *testing.T) {
	srv, _ := newTestServer(t)
	ts := httptest.NewServer(srv.Routes())
	defer ts.Close()
	cookie := loginCookie(t, ts)
	tun := createTunnel(t, ts, cookie, "home")

	// Create one HTTP platform-subdomain rule and one custom-domain rule.
	resp := doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "nas", "type": "http", "domain": "nas.frp.example.com", "local_port": 80}, cookie, nil)
	if resp.StatusCode != http.StatusCreated {
		b, _ := io.ReadAll(resp.Body)
		resp.Body.Close()
		t.Fatalf("create rule %d %s", resp.StatusCode, b)
	}
	resp.Body.Close()
	doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "custom", "type": "http", "domain": "nas.example.com", "local_port": 81}, cookie, nil).Body.Close()

	// Agent config (no login, key auth).
	resp = doReq(t, ts, "GET", "/api/agent/config?id="+tun.ID+"&key="+tun.AgentKey, nil, "", nil)
	if resp.StatusCode != http.StatusOK {
		t.Fatalf("agent config status %d", resp.StatusCode)
	}
	body, _ := io.ReadAll(resp.Body)
	hash1 := resp.Header.Get("X-Config-Hash")
	resp.Body.Close()
	if !bytes.Contains(body, []byte("lq-"+tun.ID+"--")) {
		t.Fatalf("config missing proxy name: %s", body)
	}
	if !bytes.Contains(body, []byte(`subdomain = "nas"`)) || !bytes.Contains(body, []byte(`customDomains = ["nas.example.com"]`)) {
		t.Fatalf("config missing domain mappings: %s", body)
	}
	if hash1 == "" {
		t.Fatal("missing X-Config-Hash")
	}

	// Admin download endpoint.
	resp = doReq(t, ts, "GET", "/api/tunnels/"+tun.ID+"/config", nil, cookie, nil)
	if resp.StatusCode != http.StatusOK {
		t.Fatalf("download status %d", resp.StatusCode)
	}
	dlBody, _ := io.ReadAll(resp.Body)
	cd := resp.Header.Get("Content-Disposition")
	resp.Body.Close()
	if !bytes.Contains(dlBody, []byte("lq-"+tun.ID+"--")) {
		t.Fatalf("download missing proxy: %s", dlBody)
	}
	if cd != `attachment; filename="frpc-home.toml"` {
		t.Fatalf("content-disposition = %q", cd)
	}
	if resp.Header.Get("X-Config-Hash") != hash1 {
		t.Fatal("admin download hash should match agent config hash")
	}

	// Wrong key -> 401.
	resp = doReq(t, ts, "GET", "/api/agent/config?id="+tun.ID+"&key=deadbeef", nil, "", nil)
	if resp.StatusCode != http.StatusUnauthorized {
		t.Fatalf("bad key should be 401, got %d", resp.StatusCode)
	}
	resp.Body.Close()
}

func TestConfigHashChangesOnRuleEdit(t *testing.T) {
	srv, _ := newTestServer(t)
	ts := httptest.NewServer(srv.Routes())
	defer ts.Close()
	cookie := loginCookie(t, ts)
	tun := createTunnel(t, ts, cookie, "home")

	resp := doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "ssh", "type": "tcp", "local_port": 22, "remote_port": 20000}, cookie, nil)
	var rule ruleView
	decodeBody(t, resp, &rule)

	resp = doReq(t, ts, "GET", "/api/agent/config?id="+tun.ID+"&key="+tun.AgentKey, nil, "", nil)
	h1 := resp.Header.Get("X-Config-Hash")
	resp.Body.Close()

	// Edit remote port -> config changes.
	doReq(t, ts, "PATCH", "/api/tunnels/"+tun.ID+"/rules/"+rule.ID, map[string]any{"remote_port": 20001}, cookie, nil).Body.Close()

	resp = doReq(t, ts, "GET", "/api/agent/config?id="+tun.ID+"&key="+tun.AgentKey, nil, "", nil)
	h2 := resp.Header.Get("X-Config-Hash")
	resp.Body.Close()
	if h1 == h2 {
		t.Fatal("config hash should change after rule edit")
	}

	// Disable the rule -> it is excluded, hash changes again.
	doReq(t, ts, "PATCH", "/api/tunnels/"+tun.ID+"/rules/"+rule.ID, map[string]any{"enabled": false}, cookie, nil).Body.Close()
	resp = doReq(t, ts, "GET", "/api/agent/config?id="+tun.ID+"&key="+tun.AgentKey, nil, "", nil)
	body, _ := io.ReadAll(resp.Body)
	h3 := resp.Header.Get("X-Config-Hash")
	resp.Body.Close()
	if h2 == h3 {
		t.Fatal("config hash should change after disabling rule")
	}
	if bytes.Contains(body, []byte("[[proxies]]")) {
		t.Fatalf("disabled rule should be excluded: %s", body)
	}
}

func TestTLSAsk(t *testing.T) {
	srv, _ := newTestServer(t)
	ts := httptest.NewServer(srv.Routes())
	defer ts.Close()
	cookie := loginCookie(t, ts)
	tun := createTunnel(t, ts, cookie, "home")

	doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "nas", "type": "http", "domain": "nas.frp.example.com", "local_port": 80}, cookie, nil).Body.Close()
	doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{"name": "custom", "type": "http", "domain": "nas.example.com", "local_port": 81}, cookie, nil).Body.Close()

	// Platform subdomain.
	resp := doReq(t, ts, "GET", "/api/tls/ask?domain=nas.frp.example.com", nil, "", nil)
	if resp.StatusCode != http.StatusOK {
		t.Fatalf("platform subdomain should be 200, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	// Custom domain.
	resp = doReq(t, ts, "GET", "/api/tls/ask?domain=nas.example.com", nil, "", nil)
	if resp.StatusCode != http.StatusOK {
		t.Fatalf("custom domain should be 200, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	// Unknown domain.
	resp = doReq(t, ts, "GET", "/api/tls/ask?domain=missing.frp.example.com", nil, "", nil)
	if resp.StatusCode != http.StatusNotFound {
		t.Fatalf("unknown domain should be 404, got %d", resp.StatusCode)
	}
	resp.Body.Close()
}

func TestOriginCheck(t *testing.T) {
	srv, _ := newTestServer(t)
	ts := httptest.NewServer(srv.Routes())
	defer ts.Close()
	cookie := loginCookie(t, ts)

	resp := doReq(t, ts, "POST", "/api/tunnels", map[string]string{"name": "n1"}, cookie, map[string]string{"Origin": "https://evil.example"})
	if resp.StatusCode != http.StatusForbidden {
		t.Fatalf("cross-origin should be 403, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	resp = doReq(t, ts, "POST", "/api/tunnels", map[string]string{"name": "n2"}, cookie, nil)
	if resp.StatusCode != http.StatusCreated {
		t.Fatalf("no origin should be allowed, got %d", resp.StatusCode)
	}
	resp.Body.Close()
}

func TestSettingsAndOverview(t *testing.T) {
	srv, _ := newTestServer(t)
	ts := httptest.NewServer(srv.Routes())
	defer ts.Close()
	cookie := loginCookie(t, ts)

	resp := doReq(t, ts, "GET", "/api/settings", nil, cookie, nil)
	var settings map[string]any
	decodeBody(t, resp, &settings)
	gw, _ := settings["gateway"].(map[string]any)
	if gw["public_host"] != "203.0.113.10" {
		t.Fatalf("gateway public_host = %v", gw["public_host"])
	}
	if gw["frps_port"].(float64) != 7000 {
		t.Fatalf("frps_port = %v", gw["frps_port"])
	}

	resp = doReq(t, ts, "PATCH", "/api/settings", map[string]any{"public_host": "1.2.3.4"}, cookie, nil)
	decodeBody(t, resp, &settings)
	gw, _ = settings["gateway"].(map[string]any)
	if gw["public_host"] != "1.2.3.4" {
		t.Fatalf("patched public_host = %v", gw["public_host"])
	}

	// Root domains for the mapping UI: default [platform domain], custom list persists,
	// normalization strips scheme/path and dedupes; invalid values are rejected.
	roots, _ := gw["root_domains"].([]any)
	if len(roots) != 1 || roots[0] != "frp.example.com" {
		t.Fatalf("default root_domains = %v", gw["root_domains"])
	}
	resp = doReq(t, ts, "PATCH", "/api/settings", map[string]any{"root_domains": []string{"EXAMPLE.COM", "https://Other.Example/path", "example.com"}}, cookie, nil)
	if resp.StatusCode != http.StatusOK {
		t.Fatalf("patch root_domains status %d", resp.StatusCode)
	}
	decodeBody(t, resp, &settings)
	gw, _ = settings["gateway"].(map[string]any)
	roots, _ = gw["root_domains"].([]any)
	if len(roots) != 2 || roots[0] != "example.com" || roots[1] != "other.example" {
		t.Fatalf("root_domains = %v", gw["root_domains"])
	}
	resp = doReq(t, ts, "PATCH", "/api/settings", map[string]any{"root_domains": []string{"bad domain"}}, cookie, nil)
	if resp.StatusCode != http.StatusBadRequest {
		t.Fatalf("invalid root domain should be 400, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	// Overview with empty data still works and exposes the v2 stats shape.
	resp = doReq(t, ts, "GET", "/api/overview?range=24h", nil, cookie, nil)
	if resp.StatusCode != http.StatusOK {
		t.Fatalf("overview status %d", resp.StatusCode)
	}
	var ov map[string]any
	decodeBody(t, resp, &ov)
	series, _ := ov["series"].([]any)
	if series == nil || len(series) == 0 {
		t.Fatal("24h series should have buckets")
	}
	stats, _ := ov["stats"].(map[string]any)
	for _, k := range []string{"tunnels_total", "tunnels_online", "rules_total", "rules_active", "conns", "traffic_today_in", "traffic_today_out", "traffic_today_total", "traffic_rate_in", "traffic_rate_out"} {
		if _, ok := stats[k]; !ok {
			t.Fatalf("overview.stats missing %q: %v", k, stats)
		}
	}
	if _, ok := stats["nodes_total"]; ok {
		t.Fatal("overview.stats must not contain nodes_total")
	}
	if _, ok := ov["nodes"]; ok {
		t.Fatal("overview must not contain nodes")
	}
	topo, _ := ov["topology"].(map[string]any)
	if _, ok := topo["nodes"]; !ok {
		t.Fatal("overview.topology.nodes missing")
	}
	if _, ok := ov["tunnels"]; !ok {
		t.Fatal("overview.tunnels missing")
	}
}

func TestHealthPublic(t *testing.T) {
	srv, _ := newTestServer(t)
	ts := httptest.NewServer(srv.Routes())
	defer ts.Close()
	resp := doReq(t, ts, "GET", "/api/health", nil, "", nil)
	if resp.StatusCode != http.StatusOK {
		t.Fatalf("health status %d", resp.StatusCode)
	}
	var h map[string]any
	decodeBody(t, resp, &h)
	if h["ok"] != true {
		t.Fatal("health ok should be true")
	}
}

func TestNonHTTPRuleDomainName(t *testing.T) {
	srv, _ := newTestServer(t)
	ts := httptest.NewServer(srv.Routes())
	defer ts.Close()
	cookie := loginCookie(t, ts)
	tun := createTunnel(t, ts, cookie, "home")

	// TCP rule with an optional domain: public_url becomes domain:port.
	resp := doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{
		"name": "SSH", "type": "tcp", "domain": "SSH.frp.example.com", "local_ip": "127.0.0.1", "local_port": 22, "remote_port": 20022,
	}, cookie, nil)
	if resp.StatusCode != http.StatusCreated {
		t.Fatalf("tcp rule with domain should be 201, got %d", resp.StatusCode)
	}
	var tcpRule map[string]any
	decodeBody(t, resp, &tcpRule)
	if tcpRule["domain"] != "ssh.frp.example.com" || tcpRule["public_url"] != "ssh.frp.example.com:20022" {
		t.Fatalf("tcp rule domain/public_url = %v / %v", tcpRule["domain"], tcpRule["public_url"])
	}

	// The same domain cannot be used twice (even across rule types).
	resp = doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{
		"name": "dup", "type": "http", "domain": "ssh.frp.example.com", "local_port": 80,
	}, cookie, nil)
	if resp.StatusCode != http.StatusConflict {
		t.Fatalf("duplicate domain should be 409, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	// Invalid domain is rejected.
	resp = doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{
		"name": "bad", "type": "udp", "domain": "not a domain", "local_port": 53, "remote_port": 20053,
	}, cookie, nil)
	if resp.StatusCode != http.StatusBadRequest {
		t.Fatalf("invalid domain should be 400, got %d", resp.StatusCode)
	}
	resp.Body.Close()

	// UDP without a domain keeps host:port.
	resp = doReq(t, ts, "POST", "/api/tunnels/"+tun.ID+"/rules", map[string]any{
		"name": "DNS", "type": "udp", "local_ip": "127.0.0.1", "local_port": 53, "remote_port": 20053,
	}, cookie, nil)
	if resp.StatusCode != http.StatusCreated {
		t.Fatalf("udp rule without domain should be 201, got %d", resp.StatusCode)
	}
	var udpRule map[string]any
	decodeBody(t, resp, &udpRule)
	if udpRule["public_url"] != "203.0.113.10:20053" || udpRule["domain"] != "" {
		t.Fatalf("udp public_url/domain = %v / %v", udpRule["public_url"], udpRule["domain"])
	}

	// The tcp/udp domain must not leak into the frpc config (frps would reject customDomains on tcp).
	resp = doReq(t, ts, "GET", "/api/tunnels/"+tun.ID+"/config", nil, cookie, nil)
	cfg, _ := io.ReadAll(resp.Body)
	resp.Body.Close()
	if bytes.Contains(cfg, []byte("customDomains")) || bytes.Contains(cfg, []byte(`subdomain = "ssh"`)) {
		t.Fatalf("tcp/udp domain leaked into frpc config: %s", cfg)
	}
	if !bytes.Contains(cfg, []byte("remotePort = 20022")) {
		t.Fatalf("tcp config missing remotePort: %s", cfg)
	}

	// TLS ask must NOT whitelist a tcp/udp-only domain.
	resp = doReq(t, ts, "GET", "/api/tls/ask?domain=ssh.frp.example.com", nil, "", nil)
	if resp.StatusCode != http.StatusNotFound {
		t.Fatalf("tcp domain should not be TLS-ask whitelisted, got %d", resp.StatusCode)
	}
	resp.Body.Close()
}
