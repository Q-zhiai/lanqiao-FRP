package api

import (
	"archive/tar"
	"compress/gzip"
	"encoding/json"
	"fmt"
	"net/http"
	"os"
	"path/filepath"
	"regexp"
	"strings"
	"time"
)

// handleMigrationExport builds a portable migration bundle:
//
//	manifest.json  — public host / panel URL / tunnel domain / ACME email
//	lanqiao.db     — consistent SQLite snapshot (all tunnels, rules, settings, audit)
//	secrets.env    — FRPS_TOKEN / FRPS_ADMIN_USER / FRPS_ADMIN_PASSWORD
//	cloudflare.env — (optional) CF_API_TOKEN / CF_ZONE, only if present in data dir
//
// The bundle is imported on the new server by `deploy/migrate-import.sh` (called by
// `install.sh --bundle <file>`); certificates are re-issued on the new host because
// domain names (not IPs) are validated by Let's Encrypt.
func (s *Server) handleMigrationExport(w http.ResponseWriter, r *http.Request) {
	rs := s.resolvedSettings()
	tmp, err := os.CreateTemp("", "lanqiao-snapshot-*.db")
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "无法创建临时文件")
		return
	}
	snap := tmp.Name()
	_ = tmp.Close()
	_ = os.Remove(snap)
	defer os.Remove(snap)
	if err := s.store.SnapshotTo(snap); err != nil {
		s.log.Error("migration export: snapshot failed", "err", err)
		writeError(w, http.StatusInternalServerError, "internal", "数据库快照失败")
		return
	}
	dbBytes, err := os.ReadFile(snap)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "internal", "读取数据库快照失败")
		return
	}
	manifest := map[string]any{
		"format":        1,
		"exported_at":   time.Now().UTC().Format(time.RFC3339),
		"public_host":   rs.PublicHost,
		"panel_url":     rs.PanelURL,
		"domain":        rs.Domain,
		"domain_ready":  rs.DomainReady,
		"acme_email":    caddyACME_Email(),
		"frps_port":     s.cfg.FrpsServerPort,
		"root_domains":  rs.RootDomains,
		"frps_version":  "0.72.1",
	}
	manifestBytes, _ := json.MarshalIndent(manifest, "", "  ")
	secrets := fmt.Sprintf("FRPS_TOKEN=%s\nFRPS_ADMIN_USER=%s\nFRPS_ADMIN_PASSWORD=%s\n",
		s.cfg.FrpsToken, s.cfg.FrpsAPIUser, s.cfg.FrpsAPIPassword)

	name := "lanqiao-migrate-" + time.Now().Format("20060102-150405") + ".tar.gz"
	w.Header().Set("Content-Type", "application/gzip")
	w.Header().Set("Content-Disposition", `attachment; filename="`+name+`"`)
	w.Header().Set("Cache-Control", "no-store")
	gz := gzip.NewWriter(w)
	tw := tar.NewWriter(gz)
	add := func(entry string, data []byte) {
		_ = tw.WriteHeader(&tar.Header{Name: entry, Mode: 0600, Size: int64(len(data)), ModTime: time.Now()})
		_, _ = tw.Write(data)
	}
	add("manifest.json", manifestBytes)
	add("lanqiao.db", dbBytes)
	add("secrets.env", []byte(secrets))
	// Optional Cloudflare credentials for automatic DNS switch on the new server
	// (stored in /opt/lanqiao/data/cloudflare.env, 0600 lanqiao; not returned via API).
	if cf, err := os.ReadFile(filepath.Join(s.cfg.DataDir, "cloudflare.env")); err == nil && len(cf) > 0 {
		add("cloudflare.env", cf)
	}
	_ = tw.Close()
	_ = gz.Close()
	_ = s.store.CreateAudit("system", "migration_export", "migration", "导出迁移包 "+name, "admin")
}

// caddyACME_Email reads the contact email from the local Caddyfile (best effort).
// setup-https.sh renders `email <addr>` into /etc/caddy/Caddyfile (0644).
func caddyACME_Email() string {
	b, err := os.ReadFile("/etc/caddy/Caddyfile")
	if err != nil {
		return ""
	}
	m := regexp.MustCompile(`(?m)^\s*email\s+(\S+)`).FindSubmatch(b)
	if len(m) < 2 {
		return ""
	}
	return strings.TrimSpace(string(m[1]))
}
