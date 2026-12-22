package agentcfg

import (
	"crypto/sha256"
	"encoding/hex"
	"strings"
	"testing"

	"lanqiao/internal/store"
)

func TestFrpcConfig(t *testing.T) {
	cfg := Config{
		PublicHost:   "203.0.113.10",
		ServerPort:   7000,
		FrpsToken:    "secret-token",
		PanelBaseURL: "http://203.0.113.10:8088",
		Domain:       "frp.example.com",
	}
	tunnel := &store.Tunnel{ID: "t_x", Name: "home", Enabled: true}
	rules := []*store.Rule{
		{ID: "r_1", TunnelID: "t_x", Type: "http", Domain: "nas.frp.example.com", LocalIP: "127.0.0.1", LocalPort: 8080, Enabled: true},
		{ID: "r_2", TunnelID: "t_x", Type: "http", Domain: "nas.example.com", LocalIP: "127.0.0.1", LocalPort: 8081, Enabled: true},
		{ID: "r_3", TunnelID: "t_x", Type: "tcp", LocalIP: "127.0.0.1", LocalPort: 22, RemotePort: 20000, Enabled: true},
		{ID: "r_4", TunnelID: "t_x", Type: "udp", LocalIP: "127.0.0.1", LocalPort: 53, RemotePort: 20001, Enabled: false}, // disabled -> excluded
	}
	out := FrpcConfig(cfg, tunnel, rules)

	for _, want := range []string{
		`serverAddr = "203.0.113.10"`,
		"serverPort = 7000",
		`user = "lq-t_x"`,
		"loginFailExit = false",
		`auth.method = "token"`,
		`auth.token = "secret-token"`,
		"transport.tls.enable = true",
		`name = "lq-t_x--r_1"`,
		`subdomain = "nas"`, // platform subdomain
		`name = "lq-t_x--r_2"`,
		`customDomains = ["nas.example.com"]`, // custom domain
		`name = "lq-t_x--r_3"`,
		`type = "tcp"`,
		"remotePort = 20000",
	} {
		if !strings.Contains(out, want) {
			t.Errorf("config missing %q\n---\n%s", want, out)
		}
	}
	// disabled rule must not appear
	if strings.Contains(out, "r_4") {
		t.Errorf("disabled rule must be excluded\n---\n%s", out)
	}
	// no server-side fields must leak into frpc config
	for _, bad := range []string{"webServer", "bindPort", "vhostHTTPPort", "allowPorts", "subDomainHost"} {
		if strings.Contains(out, bad) {
			t.Errorf("frpc config must not contain server field %q\n---\n%s", bad, out)
		}
	}
}

func TestFrpcConfigDisabledTunnel(t *testing.T) {
	cfg := Config{PublicHost: "1.2.3.4", ServerPort: 7000, FrpsToken: "t", Domain: "frp.example.com"}
	tunnel := &store.Tunnel{ID: "t_x", Name: "home", Enabled: false}
	rules := []*store.Rule{
		{ID: "r_1", TunnelID: "t_x", Type: "tcp", LocalIP: "127.0.0.1", LocalPort: 22, RemotePort: 20000, Enabled: true},
	}
	out := FrpcConfig(cfg, tunnel, rules)
	if !strings.Contains(out, `user = "lq-t_x"`) {
		t.Fatalf("header must be present\n---\n%s", out)
	}
	if strings.Contains(out, "[[proxies]]") {
		t.Fatalf("disabled tunnel must emit no proxies\n---\n%s", out)
	}
}

func TestPlatformSubdomain(t *testing.T) {
	cases := []struct {
		domain  string
		plat    string
		wantSub string
		wantOK  bool
	}{
		{"nas.frp.example.com", "frp.example.com", "nas", true},
		{"nas.example.com", "frp.example.com", "", false},
		{"a.b.frp.example.com", "frp.example.com", "", false}, // prefix has dot -> custom
		{"frp.example.com", "frp.example.com", "", false},     // no prefix
		{"NAS.FRP.EXAMPLE.COM", "frp.example.com", "nas", true},
	}
	for _, c := range cases {
		sub, ok := PlatformSubdomain(c.domain, c.plat)
		if ok != c.wantOK || sub != c.wantSub {
			t.Errorf("PlatformSubdomain(%q,%q) = %q,%v want %q,%v", c.domain, c.plat, sub, ok, c.wantSub, c.wantOK)
		}
	}
}

func TestConfigHash(t *testing.T) {
	content := "serverAddr = \"x\"\n"
	sum := sha256.Sum256([]byte(content))
	if ConfigHash(content) != hex.EncodeToString(sum[:]) {
		t.Fatal("hash mismatch")
	}
	if ConfigHash("a") == ConfigHash("b") {
		t.Fatal("hashes should differ")
	}
}

func TestTomlStringEscaping(t *testing.T) {
	if tomlString(`a"b\c`) != `a\"b\\c` {
		t.Fatalf("escape mismatch: %q", tomlString(`a"b\c`))
	}
}

func TestInstallScriptContainsSync(t *testing.T) {
	cfg := Config{PanelBaseURL: "https://frp.example.com", ClientDownload: ""}
	s := InstallScript(cfg, "t_x", "abcdef0123456789")
	for _, want := range []string{
		"#!/usr/bin/env bash",
		`PANEL_URL="https://frp.example.com"`,
		"$PANEL_URL/api/agent/config?id=$NODE_ID&key=$NODE_KEY",
		"/usr/local/bin/frpc-lanqiao",
		"lanqiao-frpc.service",
		"lanqiao-frpc-sync.timer",
		"OnUnitActiveSec=20s",
		"frp_0.72.1_linux_amd64.tar.gz",
		"sha256sum",
		"--frpc-url",
	} {
		if !strings.Contains(s, want) {
			t.Errorf("install script missing %q", want)
		}
	}
	if !strings.Contains(s, `NODE_ID="t_x"`) {
		t.Errorf("install script should embed tunnel id\n---\n%s", s)
	}
	// no unreplaced placeholders
	if strings.Contains(s, "__") {
		t.Errorf("install script has unreplaced placeholder: %q", s)
	}
}
