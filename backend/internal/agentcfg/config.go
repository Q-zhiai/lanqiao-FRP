// Package agentcfg generates frpc configuration and the agent install/sync
// scripts, compatible with official frp v0.72.1.
package agentcfg

import (
	"crypto/sha256"
	"encoding/hex"
	"fmt"
	"strconv"
	"strings"

	"lanqiao/internal/frps"
	"lanqiao/internal/store"
)

// Config holds the settings needed to render agent artifacts.
type Config struct {
	PublicHost     string
	ServerPort     int
	FrpsToken      string
	ClientDownload string // settings.client_download_url (may be empty -> default)
	PanelBaseURL   string // absolute http(s)://host[:port] for the panel
	Domain         string // settings.domain: platform domain (frp subDomainHost)
}

// tomlString escapes a Go string into a TOML basic string.
func tomlString(s string) string {
	var b strings.Builder
	for _, r := range s {
		switch r {
		case '\\':
			b.WriteString(`\\`)
		case '"':
			b.WriteString(`\"`)
		case '\n':
			b.WriteString(`\n`)
		case '\r':
			b.WriteString(`\r`)
		case '\t':
			b.WriteString(`\t`)
		default:
			if r < 0x20 {
				b.WriteString(fmt.Sprintf(`\u%04X`, r))
			} else {
				b.WriteRune(r)
			}
		}
	}
	return b.String()
}

// PlatformSubdomain reports whether the (already normalized) domain is a
// platform subdomain under platformDomain, returning the single-segment
// subdomain prefix. A prefix containing "." (e.g. "a.b.frp.example.com") is
// treated as a custom domain, because frp's `subdomain` supports only one
// segment.
func PlatformSubdomain(domain, platformDomain string) (string, bool) {
	pd := strings.ToLower(strings.TrimSuffix(strings.TrimSpace(platformDomain), "."))
	if pd == "" {
		return "", false
	}
	d := strings.ToLower(strings.TrimSpace(domain))
	suffix := "." + pd
	if !strings.HasSuffix(d, suffix) {
		return "", false
	}
	prefix := strings.TrimSuffix(d, suffix)
	if prefix == "" || strings.Contains(prefix, ".") {
		return "", false
	}
	return prefix, true
}

// FrpcConfig renders frpc.toml for one main tunnel and its enabled rules.
// Only enabled=1 rules are emitted; a disabled main tunnel emits just the
// header (no proxies, the client can still log in).
func FrpcConfig(cfg Config, tunnel *store.Tunnel, rules []*store.Rule) string {
	var b strings.Builder
	b.WriteString("serverAddr = ")
	b.WriteString(strconv.Quote(cfg.PublicHost))
	b.WriteString("\n")
	fmt.Fprintf(&b, "serverPort = %d\n", cfg.ServerPort)
	fmt.Fprintf(&b, "user = %s\n", strconv.Quote(frps.User(tunnel.ID)))
	b.WriteString("loginFailExit = false\n")
	b.WriteString("auth.method = \"token\"\n")
	fmt.Fprintf(&b, "auth.token = %s\n", strconv.Quote(cfg.FrpsToken))
	// 实测（2026-12-21，203.0.113.10）：明文 frp 登录在公网路径上会被中间设备
	// 立即断开（frpc 报 session shutdown，frps 侧只看到 prelogin 超时），
	// 而同一份配置走 TLS 可正常登录。因此客户端默认启用 TLS，服务端 force=true。
	b.WriteString("transport.tls.enable = true\n")
	b.WriteString("log.level = \"info\"\n")

	if !tunnel.Enabled {
		return b.String()
	}

	for _, r := range rules {
		if !r.Enabled {
			continue
		}
		b.WriteString("\n[[proxies]]\n")
		fmt.Fprintf(&b, "name = %s\n", strconv.Quote(frps.ProxyName(tunnel.ID, r.ID)))
		fmt.Fprintf(&b, "type = %s\n", strconv.Quote(r.Type))
		fmt.Fprintf(&b, "localIP = %s\n", strconv.Quote(r.LocalIP))
		fmt.Fprintf(&b, "localPort = %d\n", r.LocalPort)
		switch r.Type {
		case "http":
			if sub, ok := PlatformSubdomain(r.Domain, cfg.Domain); ok {
				fmt.Fprintf(&b, "subdomain = %s\n", strconv.Quote(sub))
			} else {
				fmt.Fprintf(&b, "customDomains = [%s]\n", strconv.Quote(r.Domain))
			}
		case "tcp", "udp":
			fmt.Fprintf(&b, "remotePort = %d\n", r.RemotePort)
		}
	}
	return b.String()
}

// ConfigHash returns the hex sha256 of the given content.
func ConfigHash(content string) string {
	sum := sha256.Sum256([]byte(content))
	return hex.EncodeToString(sum[:])
}
