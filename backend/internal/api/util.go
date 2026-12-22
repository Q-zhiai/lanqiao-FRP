package api

import (
	"crypto/rand"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"net/http"
	"regexp"
	"strings"
)

var subdomainRe = regexp.MustCompile(`^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$`)

// domainRe validates a full hostname (lowercase, at least two labels, ≤63 per label).
var domainRe = regexp.MustCompile(`^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)+$`)

// reservedSubdomains 只保留真正被平台占用的名字。
// 这是单管理员自用部署：除面板主机名（frp.xxx）外，www/api/admin/blog 等
// 常见标签都开放给所有者自己的服务；平台域名之外的完整域名（自定义域名）不受此限制。
var reservedSubdomains = map[string]bool{
	"frp": true,
}

// genID returns a short random id like "n_abc123de".
func genID(prefix string) string {
	buf := make([]byte, 5) // 10 hex chars
	_, _ = rand.Read(buf)
	return prefix + hex.EncodeToString(buf)
}

// genAgentKey returns 32 hex chars (16 random bytes).
func genAgentKey() string {
	buf := make([]byte, 16)
	_, _ = rand.Read(buf)
	return hex.EncodeToString(buf)
}

func maskKey(key string) string {
	if len(key) <= 8 {
		return strings.Repeat("*", len(key))
	}
	return key[:4] + "****" + key[len(key)-4:]
}

type errorBody struct {
	Error apiError `json:"error"`
}

type apiError struct {
	Code    string `json:"code"`
	Message string `json:"message"`
}

func writeError(w http.ResponseWriter, status int, code, message string) {
	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	w.WriteHeader(status)
	_ = json.NewEncoder(w).Encode(errorBody{Error: apiError{Code: code, Message: message}})
}

func writeJSON(w http.ResponseWriter, status int, v any) {
	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	w.WriteHeader(status)
	_ = json.NewEncoder(w).Encode(v)
}

// decodeJSON reads and decodes a JSON body with a size limit. Write endpoints
// require Content-Type: application/json (charset suffix allowed).
func decodeJSON(w http.ResponseWriter, r *http.Request, dst any) bool {
	ct := r.Header.Get("Content-Type")
	mt := ct
	if i := strings.IndexByte(ct, ';'); i >= 0 {
		mt = ct[:i]
	}
	if !strings.EqualFold(strings.TrimSpace(mt), "application/json") {
		writeError(w, http.StatusUnsupportedMediaType, "unsupported_media_type", "Content-Type 必须为 application/json")
		return false
	}
	r.Body = http.MaxBytesReader(w, r.Body, 1<<20) // 1 MiB
	dec := json.NewDecoder(r.Body)
	dec.DisallowUnknownFields()
	if err := dec.Decode(dst); err != nil {
		writeError(w, http.StatusBadRequest, "invalid_json", "请求体不是合法的 JSON："+err.Error())
		return false
	}
	return true
}

// ---- validators ----

// normalizeDomain lowercases and strips scheme / path / trailing dot.
func normalizeDomain(d string) string {
	d = strings.ToLower(strings.TrimSpace(d))
	if i := strings.Index(d, "://"); i >= 0 {
		d = d[i+3:]
	}
	if i := strings.IndexByte(d, '/'); i >= 0 {
		d = d[:i]
	}
	return strings.TrimSuffix(d, ".")
}

func validTunnelType(t string) bool {
	return t == "http" || t == "tcp" || t == "udp"
}

func validSubdomain(s string) bool {
	return subdomainRe.MatchString(s)
}

func validDomain(s string) bool {
	return len(s) <= 253 && domainRe.MatchString(s)
}

func validRemotePort(p int) bool {
	return p >= 20000 && p <= 29999
}

func validLocalPort(p int) bool {
	return p >= 1 && p <= 65535
}

func validName(s string) bool {
	s = strings.TrimSpace(s)
	return len(s) >= 1 && len(s) <= 64
}

func validLocalIP(s string) bool {
	s = strings.TrimSpace(s)
	return len(s) >= 1 && len(s) <= 64 && !strings.ContainsAny(s, " \t\n")
}

func fmtErr(msg string, args ...any) string {
	if len(args) == 0 {
		return msg
	}
	return fmt.Sprintf(msg, args...)
}
