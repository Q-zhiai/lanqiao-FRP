package api

import (
	"crypto/rand"
	"database/sql"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"net"
	"net/http"
	"strconv"
	"strings"
	"sync"
	"time"
)

// Node 是一台 FRP 节点（云服务器）的登记信息。
type Node struct {
	ID        string `json:"id"`
	Name      string `json:"name"`
	Host      string `json:"host"`
	Domain    string `json:"domain"`
	BindPort  int    `json:"bind_port"`
	VhostPort int    `json:"vhost_port"`
	AdminPort int    `json:"admin_port"`
	RelayPort int    `json:"relay_port"`
	PortStart int    `json:"port_start"`
	PortEnd   int    `json:"port_end"`
	Token     string `json:"token,omitempty"`
	Status    string `json:"status"`
	Installed bool   `json:"installed"`
	CreatedAt string `json:"created_at"`
	LastSeen  string `json:"last_seen"`
	LastProbe string `json:"last_probe"`
	LastError string `json:"last_error"`
	// 只有创建节点时返回
	InstallCmd string `json:"install_cmd,omitempty"`
}

var nodesOnce sync.Once

func (s *Server) ensureNodes() error {
	var err error
	nodesOnce.Do(func() {
		_, err = s.store.DB().Exec(`CREATE TABLE IF NOT EXISTS frp_nodes (
			id TEXT PRIMARY KEY,
			name TEXT NOT NULL,
			host TEXT NOT NULL,
			domain TEXT NOT NULL DEFAULT '',
			bind_port INTEGER NOT NULL DEFAULT 7000,
			vhost_port INTEGER NOT NULL DEFAULT 18080,
			admin_port INTEGER NOT NULL DEFAULT 17500,
			relay_port INTEGER NOT NULL DEFAULT 18091,
			port_start INTEGER NOT NULL DEFAULT 20000,
			port_end INTEGER NOT NULL DEFAULT 29999,
			token TEXT NOT NULL,
			status TEXT NOT NULL DEFAULT 'pending',
			installed INTEGER NOT NULL DEFAULT 0,
			created_at TEXT NOT NULL,
			last_seen TEXT NOT NULL DEFAULT '',
			last_probe TEXT NOT NULL DEFAULT '',
			last_error TEXT NOT NULL DEFAULT ''
		)`)
	})
	return err
}

func randToken(n int) string {
	b := make([]byte, (n+1)/2)
	_, _ = rand.Read(b)
	return hex.EncodeToString(b)[:n]
}

func (s *Server) listNodes() ([]Node, error) {
	if err := s.ensureNodes(); err != nil {
		return nil, err
	}
	rows, err := s.store.DB().Query(`SELECT id,name,host,domain,bind_port,vhost_port,admin_port,relay_port,port_start,port_end,status,installed,created_at,last_seen,last_probe,last_error FROM frp_nodes ORDER BY created_at`)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	out := []Node{}
	for rows.Next() {
		var n Node
		var inst int
		if err := rows.Scan(&n.ID, &n.Name, &n.Host, &n.Domain, &n.BindPort, &n.VhostPort, &n.AdminPort, &n.RelayPort, &n.PortStart, &n.PortEnd, &n.Status, &inst, &n.CreatedAt, &n.LastSeen, &n.LastProbe, &n.LastError); err != nil {
			continue
		}
		n.Installed = inst == 1
		out = append(out, n)
	}
	return out, nil
}

func (s *Server) nodeByToken(tok string) (*Node, error) {
	if err := s.ensureNodes(); err != nil {
		return nil, err
	}
	var n Node
	var inst int
	err := s.store.DB().QueryRow(`SELECT id,name,host,domain,bind_port,vhost_port,admin_port,relay_port,port_start,port_end,status,installed,created_at,last_seen,last_probe,last_error FROM frp_nodes WHERE token=?`, tok).
		Scan(&n.ID, &n.Name, &n.Host, &n.Domain, &n.BindPort, &n.VhostPort, &n.AdminPort, &n.RelayPort, &n.PortStart, &n.PortEnd, &n.Status, &inst, &n.CreatedAt, &n.LastSeen, &n.LastProbe, &n.LastError)
	if err != nil {
		if err == sql.ErrNoRows {
			return nil, nil
		}
		return nil, err
	}
	n.Installed = inst == 1
	return &n, nil
}

func (s *Server) controlBase(r *http.Request) string {
	if u := s.resolvedSettings().PanelURL; strings.HasPrefix(u, "http") {
		return strings.TrimRight(u, "/")
	}
	scheme := "http"
	if r.TLS != nil || strings.EqualFold(r.Header.Get("X-Forwarded-Proto"), "https") {
		scheme = "https"
	}
	return scheme + "://" + r.Host
}

func (s *Server) nodeInstallCmd(r *http.Request, n Node) string {
	base := s.controlBase(r)
	return fmt.Sprintf("curl -fsSL '%s/api/node/install.sh?token=%s' | sudo bash", base, n.Token)
}

// handleListNodes GET /api/nodes
func (s *Server) handleListNodes(w http.ResponseWriter, r *http.Request) {
	nodes, err := s.listNodes()
	if err != nil {
		writeError(w, http.StatusInternalServerError, "INTERNAL", "读取节点失败")
		return
	}
	base := s.controlBase(r)
	defaults := map[string]any{
		"bind_port": 7000, "vhost_port": 18080, "admin_port": 17500, "relay_port": 18091,
		"port_start": 20000, "port_end": 29999,
		"domain_suggest": "node1." + strings.TrimPrefix(s.resolvedSettings().Domain, "."),
		"control_url":    base,
	}
	writeJSON(w, http.StatusOK, map[string]any{"nodes": nodes, "defaults": defaults})
}

// handleCreateNode POST /api/nodes
func (s *Server) handleCreateNode(w http.ResponseWriter, r *http.Request) {
	var req struct {
		Name      string `json:"name"`
		Host      string `json:"host"`
		Domain    string `json:"domain"`
		BindPort  int    `json:"bind_port"`
		VhostPort int    `json:"vhost_port"`
		AdminPort int    `json:"admin_port"`
		RelayPort int    `json:"relay_port"`
		PortStart int    `json:"port_start"`
		PortEnd   int    `json:"port_end"`
	}
	if !decodeJSON(w, r, &req) {
		return
	}
	name := strings.TrimSpace(req.Name)
	host := strings.TrimSpace(req.Host)
	if name == "" {
		writeError(w, http.StatusBadRequest, "VALIDATION_ERROR", "请填写节点名称")
		return
	}
	if net.ParseIP(host) == nil {
		writeError(w, http.StatusBadRequest, "VALIDATION_ERROR", "请填写正确的服务器公网 IP")
		return
	}
	def := func(v, d int) int {
		if v <= 0 {
			return d
		}
		return v
	}
	n := Node{
		ID: "n_" + randToken(8), Name: name, Host: host,
		Domain: strings.TrimSpace(req.Domain),
		BindPort: def(req.BindPort, 7000), VhostPort: def(req.VhostPort, 18080),
		AdminPort: def(req.AdminPort, 17500), RelayPort: def(req.RelayPort, 18091),
		PortStart: def(req.PortStart, 20000), PortEnd: def(req.PortEnd, 29999),
		Token: randToken(32), Status: "pending", CreatedAt: time.Now().UTC().Format(time.RFC3339),
	}
	if n.PortStart < 1024 || n.PortEnd > 65535 || n.PortStart >= n.PortEnd {
		writeError(w, http.StatusBadRequest, "VALIDATION_ERROR", "远程端口范围不正确")
		return
	}
	if err := s.ensureNodes(); err != nil {
		writeError(w, http.StatusInternalServerError, "INTERNAL", "初始化节点表失败")
		return
	}
	_, err := s.store.DB().Exec(`INSERT INTO frp_nodes(id,name,host,domain,bind_port,vhost_port,admin_port,relay_port,port_start,port_end,token,status,installed,created_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,0,?)`,
		n.ID, n.Name, n.Host, n.Domain, n.BindPort, n.VhostPort, n.AdminPort, n.RelayPort, n.PortStart, n.PortEnd, n.Token, n.Status, n.CreatedAt)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "INTERNAL", "创建节点失败")
		return
	}
	n.InstallCmd = s.nodeInstallCmd(r, n)
	writeJSON(w, http.StatusCreated, map[string]any{"node": n})
}

func (s *Server) handleDeleteNode(w http.ResponseWriter, r *http.Request) {
	if err := s.ensureNodes(); err != nil {
		writeError(w, http.StatusInternalServerError, "INTERNAL", "初始化节点表失败")
		return
	}
	if _, err := s.store.DB().Exec(`DELETE FROM frp_nodes WHERE id=?`, r.PathValue("id")); err != nil {
		writeError(w, http.StatusInternalServerError, "INTERNAL", "删除失败")
		return
	}
	writeJSON(w, http.StatusOK, map[string]any{"ok": true})
}

func probeTCP(host string, port int, timeout time.Duration) error {
	conn, err := net.DialTimeout("tcp", net.JoinHostPort(host, strconv.Itoa(port)), timeout)
	if err != nil {
		return err
	}
	_ = conn.Close()
	return nil
}

// probeNode 探测节点是否可达：bind 端口 TCP 能连上即「在线」。
func (s *Server) probeNode(n Node) Node {
	now := time.Now().UTC().Format(time.RFC3339)
	err := probeTCP(n.Host, n.BindPort, 2500*time.Millisecond)
	status := "pending"
	errs := ""
	if err == nil {
		status = "online"
	} else {
		errs = err.Error()
		if n.Installed {
			status = "offline"
		}
	}
	if n.Installed {
		_, _ = s.store.DB().Exec(`UPDATE frp_nodes SET status=?, last_probe=?, last_error=? WHERE id=?`, status, now, errs, n.ID)
	} else {
		_, _ = s.store.DB().Exec(`UPDATE frp_nodes SET status=?, last_probe=?, last_error=? WHERE id=?`, status, now, errs, n.ID)
	}
	n.Status = status
	n.LastProbe = now
	if status == "online" {
		n.LastError = ""
	} else {
		n.LastError = errs
	}
	return n
}

func (s *Server) handleProbeNode(w http.ResponseWriter, r *http.Request) {
	nodes, err := s.listNodes()
	if err != nil {
		writeError(w, http.StatusInternalServerError, "INTERNAL", "读取节点失败")
		return
	}
	var target *Node
	for i := range nodes {
		if nodes[i].ID == r.PathValue("id") {
			target = &nodes[i]
			break
		}
	}
	if target == nil {
		writeError(w, http.StatusNotFound, "NOT_FOUND", "节点不存在")
		return
	}
	n := s.probeNode(*target)
	writeJSON(w, http.StatusOK, map[string]any{"node": n})
}

// StartNodeProbes 后台每 15 秒探测一遍节点（在 main 中调用一次）。
func (s *Server) StartNodeProbes() {
	go func() {
		time.Sleep(5 * time.Second)
		for {
			if nodes, err := s.listNodes(); err == nil {
				for _, n := range nodes {
					s.probeNode(n)
				}
			}
			time.Sleep(15 * time.Second)
		}
	}()
}

// ================= 节点端回调（公开接口，用 join token 校验） =================

func (s *Server) handleNodeRegister(w http.ResponseWriter, r *http.Request) {
	var req struct {
		Token    string `json:"token"`
		Hostname string `json:"hostname"`
	}
	if err := json.NewDecoder(r.Body).Decode(&req); err != nil {
		writeError(w, http.StatusBadRequest, "BAD_REQUEST", "请求格式不正确")
		return
	}
	n, err := s.nodeByToken(strings.TrimSpace(req.Token))
	if err != nil {
		writeError(w, http.StatusInternalServerError, "INTERNAL", "查询失败")
		return
	}
	if n == nil {
		writeError(w, http.StatusNotFound, "NOT_FOUND", "节点 token 无效")
		return
	}
	now := time.Now().UTC().Format(time.RFC3339)
	_, _ = s.store.DB().Exec(`UPDATE frp_nodes SET installed=1, last_seen=?, status=CASE WHEN status='pending' THEN 'installed' ELSE status END WHERE id=?`, now, n.ID)
	go func(id string, nn Node) { s.probeNode(nn) }(n.ID, *n)
	writeJSON(w, http.StatusOK, map[string]any{"ok": true, "node_id": n.ID, "name": n.Name})
}

func (s *Server) handleNodeHeartbeat(w http.ResponseWriter, r *http.Request) {
	var req struct {
		Token string `json:"token"`
	}
	_ = json.NewDecoder(r.Body).Decode(&req)
	n, err := s.nodeByToken(strings.TrimSpace(req.Token))
	if err != nil || n == nil {
		writeError(w, http.StatusNotFound, "NOT_FOUND", "节点 token 无效")
		return
	}
	now := time.Now().UTC().Format(time.RFC3339)
	_, _ = s.store.DB().Exec(`UPDATE frp_nodes SET last_seen=? WHERE id=?`, now, n.ID)
	writeJSON(w, http.StatusOK, map[string]any{"ok": true})
}

// ================= 节点安装脚本 =================

func (s *Server) handleNodeInstallScript(w http.ResponseWriter, r *http.Request) {
	tok := strings.TrimSpace(r.URL.Query().Get("token"))
	n, err := s.nodeByToken(tok)
	if err != nil || n == nil {
		http.Error(w, "invalid token", http.StatusNotFound)
		return
	}
	base := s.controlBase(r)
	root := s.resolvedSettings().Domain
	if root == "" {
		root = "fmjj.top"
	}
	ip := r.Header.Get("X-Forwarded-For")
	if ip == "" {
		ip = n.Host
	}
	rep := strings.NewReplacer(
		"{{ID}}", n.ID,
		"{{NAME}}", n.Name,
		"{{TOKEN}}", n.Token,
		"{{CONTROL}}", base,
		"{{FRPS_TOKEN}}", s.cfg.FrpsToken,
		"{{ADMIN_USER}}", s.cfg.FrpsAPIUser,
		"{{ADMIN_PASS}}", s.cfg.FrpsAPIPassword,
		"{{BIND_PORT}}", strconv.Itoa(n.BindPort),
		"{{VHOST_PORT}}", strconv.Itoa(n.VhostPort),
		"{{ADMIN_PORT}}", strconv.Itoa(n.AdminPort),
		"{{RELAY_PORT}}", strconv.Itoa(n.RelayPort),
		"{{PORT_START}}", strconv.Itoa(n.PortStart),
		"{{PORT_END}}", strconv.Itoa(n.PortEnd),
		"{{ROOT_DOMAIN}}", root,
	)
	script := rep.Replace(nodeInstallScriptTmpl)
	script = strings.ReplaceAll(script, "\r\n", "\n")
	w.Header().Set("Content-Type", "text/x-shellscript; charset=utf-8")
	w.Header().Set("Cache-Control", "no-store")
	_, _ = w.Write([]byte(script))
}

const nodeInstallScriptTmpl = `#!/usr/bin/env bash
# 岚桥 LANQIAO · FRP 节点一键安装脚本（由控制面动态生成）
# 节点: {{NAME}} ({{ID}})
set -euo pipefail

NODE_ID="{{ID}}"
JOIN_TOKEN="{{TOKEN}}"
CONTROL_URL="{{CONTROL}}"
FRPS_TOKEN="{{FRPS_TOKEN}}"
ADMIN_USER="{{ADMIN_USER}}"
ADMIN_PASS="{{ADMIN_PASS}}"
BIND_PORT={{BIND_PORT}}
VHOST_PORT={{VHOST_PORT}}
ADMIN_PORT={{ADMIN_PORT}}
PORT_START={{PORT_START}}
PORT_END={{PORT_END}}
ROOT_DOMAIN="{{ROOT_DOMAIN}}"

if [ "$(id -u)" != "0" ]; then echo "[x] 请用 root 运行（sudo bash）"; exit 1; fi
echo "== 岚桥节点安装: $NODE_ID =="

export DEBIAN_FRONTEND=noninteractive
apt-get update -y -qq >/dev/null 2>&1 || true
apt-get install -y -qq curl ca-certificates tar >/dev/null 2>&1 || true

FRP_VER="0.72.1"
case "$(uname -m)" in
  x86_64|amd64) FRP_ARCH=amd64 ;;
  aarch64|arm64) FRP_ARCH=arm64 ;;
  *) echo "[x] 不支持的架构: $(uname -m)"; exit 1 ;;
esac

if [ ! -x /usr/local/bin/frps ]; then
  TMP=$(mktemp -d)
  OK=0
  for URL in \
    "https://github.com/fatedier/frp/releases/download/v${FRP_VER}/frp_${FRP_VER}_linux_${FRP_ARCH}.tar.gz" \
    "https://ghproxy.net/https://github.com/fatedier/frp/releases/download/v${FRP_VER}/frp_${FRP_VER}_linux_${FRP_ARCH}.tar.gz"; do
    echo "[*] 下载 frps: $URL"
    if curl -fsSL --max-time 180 -o "$TMP/frp.tgz" "$URL"; then OK=1; break; fi
  done
  if [ "$OK" != "1" ]; then echo "[x] frps 下载失败（网络问题）"; exit 1; fi
  tar -xzf "$TMP/frp.tgz" -C "$TMP"
  install -m 0755 "$TMP"/frp_*/frps /usr/local/bin/frps
  rm -rf "$TMP"
fi
/usr/local/bin/frps --version || true

mkdir -p /etc/lanqiao-node
cat > /etc/lanqiao-node/frps.toml <<EOF
bindAddr = "0.0.0.0"
bindPort = ${BIND_PORT}
vhostHTTPPort = ${VHOST_PORT}
subDomainHost = "${ROOT_DOMAIN}"
auth.method = "token"
auth.token = "${FRPS_TOKEN}"
transport.tls.force = true
allowPorts = [{ start = ${PORT_START}, end = ${PORT_END} }]
webServer.addr = "127.0.0.1"
webServer.port = ${ADMIN_PORT}
webServer.user = "${ADMIN_USER}"
webServer.password = "${ADMIN_PASS}"
EOF

cat > /etc/systemd/system/lanqiao-frps-node.service <<'EOF'
[Unit]
Description=Lanqiao FRP node (frps)
After=network-online.target
Wants=network-online.target

[Service]
ExecStart=/usr/local/bin/frps -c /etc/lanqiao-node/frps.toml
Restart=always
RestartSec=3
LimitNOFILE=1048576

[Install]
WantedBy=multi-user.target
EOF

systemctl daemon-reload
systemctl enable --now lanqiao-frps-node
sleep 1
if ! systemctl is-active --quiet lanqiao-frps-node; then
  echo "[x] frps 启动失败，日志："; journalctl -u lanqiao-frps-node -n 20 --no-pager || true; exit 1
fi
echo "[ok] frps 已启动 (bind ${BIND_PORT} / vhost ${VHOST_PORT})"

# 系统防火墙自动放行（云厂商安全组仍需控制台放行）
if command -v ufw >/dev/null 2>&1; then
  ufw allow ${BIND_PORT}/tcp >/dev/null 2>&1 || true
  ufw allow ${VHOST_PORT}/tcp >/dev/null 2>&1 || true
  ufw allow ${PORT_START}:${PORT_END}/tcp >/dev/null 2>&1 || true
  ufw allow ${PORT_START}:${PORT_END}/udp >/dev/null 2>&1 || true
  echo "[ok] 已尝试在 ufw 放行端口（如果启用了 ufw）"
fi

# 向控制面登记
if curl -fsS --max-time 15 -X POST "${CONTROL_URL}/api/node/register" \
  -H 'Content-Type: application/json' \
  -d "{\"token\":\"${JOIN_TOKEN}\",\"hostname\":\"$(hostname)\"}"; then
  echo; echo "[ok] 已向控制面登记"
else
  echo "[!] 登记失败（控制面地址 ${CONTROL_URL} 不可达？）"
fi

echo
echo "================================================"
echo "  ⚠ 请到云厂商控制台 → 安全组 → 入方向 放行："
echo "     TCP ${BIND_PORT}  (FRP 控制连接)"
echo "     TCP ${VHOST_PORT}  (HTTP 隧道入口 / 后续 Caddy 反代)"
echo "     TCP ${PORT_START}-${PORT_END}  (TCP 隧道)"
echo "     UDP ${PORT_START}-${PORT_END}  (UDP 隧道)"
echo "  放行后，后台管理端会自动探测并上线本节点。"
echo "================================================"
`
