#!/usr/bin/env bash
# ============================================================================
# 岚桥 LANQIAO · playd 反穿部署脚本（家里 / 内网 Ubuntu，无公网 IP）
#   本机安装 playd（用户端网页 + 联机服务端）+ frpc，主动连云上 frps（7000），
#   把 https://<DOMAIN> 的流量经云上 Caddy → frps:18080 → 本机 frpc → playd:18090 送达。
#
# 用法（root）：
#   sudo bash install-play-behind-frp.sh --domain play.example.com \
#        --panel https://panel.example.com --token '<FRPS_TOKEN>' --admin-password '<联机管理密码>'
#
# 参数：
#   --domain <域名>          用户端域名（必须 = <子域>.<平台根域>，如 play.example.com）
#   --panel <URL>            后台面板地址（https://panel.example.com）
#   --token <TOKEN>          云上 /etc/lanqiao/lanqiao.env 的 LQ_FRPS_TOKEN
#   --admin-password <pw>    联机管理密码（不填则随机生成并打印）
#   --frps-host <host>       frps 主机名（默认取 --panel 的主机名）
#   --frps-port <port>       frps 控制端口（默认 7000）
#   --port <port>            playd 本地端口（默认 18090）
#   --playd-file <路径>      离线使用本地 playd 二进制
#   --release-url <URL>      自定义 playd 下载地址
# ============================================================================
set -euo pipefail

DOMAIN="" PANEL="" FRP_TOKEN="" ADMIN_PASS="" FRPS_HOST="" FRPS_PORT="7000" PORT="18090"
PLAYD_FILE="" RELEASE_URL=""
GH_REPO="${GH_REPO:-Q-zhiai/lanqiao-FRP}"
INSTALL_DIR="/opt/lanqiao-play" DATA_DIR="/opt/lanqiao-play/data"
say()  { echo -e "\033[1;32m[岚桥]\033[0m $*"; }
warn() { echo -e "\033[1;33m[注意]\033[0m $*"; }
die()  { echo -e "\033[1;31m[错误]\033[0m $*" >&2; exit 1; }

while [ $# -gt 0 ]; do
  case "$1" in
    --domain) DOMAIN="${2:-}"; shift 2 ;;
    --panel) PANEL="${2:-}"; shift 2 ;;
    --token) FRP_TOKEN="${2:-}"; shift 2 ;;
    --admin-password) ADMIN_PASS="${2:-}"; shift 2 ;;
    --frps-host) FRPS_HOST="${2:-}"; shift 2 ;;
    --frps-port) FRPS_PORT="${2:-}"; shift 2 ;;
    --port) PORT="${2:-}"; shift 2 ;;
    --playd-file) PLAYD_FILE="${2:-}"; shift 2 ;;
    --release-url) RELEASE_URL="${2:-}"; shift 2 ;;
    -h|--help) sed -n '2,25p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) die "未知参数：$1（--help 看用法）" ;;
  esac
done

[ "$(id -u)" = "0" ] || die "请用 root 运行（sudo bash …）"
[ -n "$DOMAIN" ] && [ -n "$PANEL" ] && [ -n "$FRP_TOKEN" ] || die "缺少必填参数：--domain / --panel / --token（--help 看用法）"
PANEL="${PANEL%/}"
case "$DOMAIN" in *.*.*) : ;; *) die "--domain 必须是 <子域>.<根域> 形式，例如 play.example.com" ;; esac
SUB="${DOMAIN%%.*}"; ROOT="${DOMAIN#*.}"
[ -z "$FRPS_HOST" ] && FRPS_HOST="$(printf '%s' "$PANEL" | sed -E 's#^https?://##; s#/.*$##; s#:[0-9]+$##')"
if [ -z "$ADMIN_PASS" ]; then ADMIN_PASS="$(head -c 12 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' | head -c 14)"; fi

say "开始：域名 $DOMAIN（frps: $FRPS_HOST:$FRPS_PORT，面板: $PANEL）"
export DEBIAN_FRONTEND=noninteractive
command -v curl >/dev/null 2>&1 || { apt-get update -y -qq >/dev/null 2>&1 || true; apt-get install -y -qq curl ca-certificates tar >/dev/null 2>&1 || true; }

# ---------- 1. playd ----------
TMPD="$(mktemp -d)"; trap 'rm -rf "$TMPD"' EXIT
if [ -n "$PLAYD_FILE" ] && [ -s "$PLAYD_FILE" ]; then
  cp -f "$PLAYD_FILE" "$TMPD/playd"
elif [ -n "$RELEASE_URL" ]; then
  say "下载 playd：$RELEASE_URL"; curl -fsSL --max-time 180 -o "$TMPD/playd" "$RELEASE_URL" || die "下载失败"
else
  say "下载 playd（GitHub Release 最新版 playd-linux-amd64）"
  for prefix in "" "https://ghproxy.net/" "https://gh.ddlc.top/"; do
    curl -fsSL --max-time 120 -o "$TMPD/playd" "${prefix}https://github.com/$GH_REPO/releases/latest/download/playd-linux-amd64" 2>/dev/null && [ "$(head -c 2 "$TMPD/playd" 2>/dev/null | od -An -tx1 | tr -d ' \n')" = "7f45" ] && break
    rm -f "$TMPD/playd"
  done
  if [ ! -s "$TMPD/playd" ]; then
    if command -v git >/dev/null 2>&1 && command -v go >/dev/null 2>&1; then
      say "Release 没有二进制，改为从源码构建 playd…"
      git clone --depth 1 "https://github.com/$GH_REPO" "$TMPD/src" >/dev/null 2>&1 || die "git clone 失败"
      ( cd "$TMPD/src/backend" && CGO_ENABLED=0 GOOS=linux GOARCH=amd64 go build -trimpath -ldflags '-s -w' -o "$TMPD/playd" ./cmd/playd ) || die "go build 失败"
    else
      die "下载 playd 失败：请用 --playd-file 指定本地二进制，或用 --release-url 指定地址"
    fi
  fi
fi
[ "$(head -c 2 "$TMPD/playd" | od -An -tx1 | tr -d ' \n')" = "7f45" ] || die "playd 不是有效的 Linux 可执行文件"

id lanqiao >/dev/null 2>&1 || useradd --system --home-dir "$INSTALL_DIR" --shell /usr/sbin/nologin lanqiao
install -d -m 0755 "$INSTALL_DIR" "$INSTALL_DIR/bin" "$DATA_DIR" "$DATA_DIR/updates" /etc/lanqiao-play
install -m 0755 -o root -g root "$TMPD/playd" "$INSTALL_DIR/bin/playd"
chown -R lanqiao:lanqiao "$INSTALL_DIR"; chmod 700 "$DATA_DIR"

cat > /etc/lanqiao-play/play.env <<EOF
# 岚桥联机 LANQIAO PLAY · playd（反穿部署，由 install-play-behind-frp.sh 生成）
PLAY_ADDR=127.0.0.1:${PORT}
PLAY_DATA_DIR=${DATA_DIR}
PLAY_PUBLIC_URL=https://${DOMAIN}
PLAY_ADMIN_PASSWORD=${ADMIN_PASS}
PLAY_ADMIN_PATH=
PLAY_PANEL_URL=${PANEL}
PLAY_GITHUB_URL=https://github.com/${GH_REPO}/releases
PLAY_FRP_TOKEN=${FRP_TOKEN}
PLAY_FRP_SERVER_ADDR=${FRPS_HOST}
PLAY_FRP_SERVER_PORT=${FRPS_PORT}
PLAY_FRP_ROOT_DOMAIN=${ROOT}
PLAY_FRP_NODE_NAME=主节点
PLAY_PANEL_INTERNAL_URL=${PANEL}
# 邮件验证码（需要时取消注释并填自己的 SMTP；QQ 邮箱 PASS 填授权码）
#PLAY_SMTP_HOST=smtp.qq.com
#PLAY_SMTP_PORT=465
#PLAY_SMTP_USER=you@example.com
#PLAY_SMTP_PASS=
#PLAY_SMTP_FROM=you@example.com
#PLAY_SMTP_MODE=ssl
EOF
chmod 600 /etc/lanqiao-play/play.env

cat > /etc/systemd/system/lanqiao-play.service <<'EOF'
[Unit]
Description=Lanqiao Play (岚桥联机服务端)
After=network-online.target
Wants=network-online.target

[Service]
Type=simple
User=lanqiao
Group=lanqiao
EnvironmentFile=/etc/lanqiao-play/play.env
ExecStart=/opt/lanqiao-play/bin/playd
Restart=always
RestartSec=3
NoNewPrivileges=true
ProtectSystem=strict
ReadWritePaths=/opt/lanqiao-play/data
ProtectHome=true
PrivateTmp=true
LimitNOFILE=65536
MemoryMax=160M

[Install]
WantedBy=multi-user.target
EOF
systemctl daemon-reload
systemctl enable --now lanqiao-play
sleep 2
systemctl is-active --quiet lanqiao-play || { journalctl -u lanqiao-play -n 20 --no-pager; die "playd 启动失败"; }
curl -fsS --max-time 6 "http://127.0.0.1:${PORT}/api/health" >/dev/null || die "playd 健康检查失败"
say "playd 已启动：127.0.0.1:${PORT}"

# ---------- 2. frpc ----------
FRPC_BIN="/usr/local/bin/frpc-lanqiao"
if [ ! -x "$FRPC_BIN" ]; then
  say "下载 frpc（frp v0.72.1 官方发布包）"
  FRP_VER="0.72.1"; FRP_ARCH="amd64"
  case "$(uname -m)" in aarch64|arm64) FRP_ARCH=arm64 ;; esac
  OK=0
  for prefix in "" "https://ghproxy.net/" "https://gh.ddlc.top/"; do
    if curl -fsSL --max-time 180 -o "$TMPD/frp.tgz" "${prefix}https://github.com/fatedier/frp/releases/download/v${FRP_VER}/frp_${FRP_VER}_linux_${FRP_ARCH}.tar.gz"; then OK=1; break; fi
  done
  [ "$OK" = "1" ] || die "frpc 下载失败：请手动把 frpc 放到 $FRPC_BIN 后重试"
  tar -xzf "$TMPD/frp.tgz" -C "$TMPD"
  install -m 0755 "$TMPD"/frp_*/frpc "$FRPC_BIN"
fi

install -d -m 0700 /etc/lanqiao-client
cat > /etc/lanqiao-client/frpc-play.toml <<EOF
serverAddr = "${FRPS_HOST}"
serverPort = ${FRPS_PORT}
loginFailExit = false
auth.method = "token"
auth.token = "${FRP_TOKEN}"
transport.tls.enable = true
log.level = "info"

[[proxies]]
name = "play-web-${SUB}-1"
type = "http"
localIP = "127.0.0.1"
localPort = ${PORT}
subdomain = "${SUB}"
EOF
chmod 600 /etc/lanqiao-client/frpc-play.toml

cat > /etc/systemd/system/lanqiao-frpc-play.service <<EOF
[Unit]
Description=LANQIAO frpc for ${DOMAIN} (${SUB} -> 127.0.0.1:${PORT})
After=network-online.target
Wants=network-online.target

[Service]
ExecStart=${FRPC_BIN} -c /etc/lanqiao-client/frpc-play.toml
Restart=always
RestartSec=5
LimitNOFILE=65536

[Install]
WantedBy=multi-user.target
EOF
systemctl daemon-reload
systemctl enable --now lanqiao-frpc-play
sleep 3
systemctl is-active --quiet lanqiao-frpc-play || { journalctl -u lanqiao-frpc-play -n 20 --no-pager; die "frpc 启动失败"; }
journalctl -u lanqiao-frpc-play -n 12 --no-pager --output=cat | grep -q "start proxy success" || warn "未在日志里看到 start proxy success，请看 journalctl -u lanqiao-frpc-play -n 30（常见：token 不对 / frps 7000 未放行 / 子域拼写）"
say "frpc 已启动：${SUB}.${ROOT} -> frps ${FRPS_HOST}:${FRPS_PORT} -> 127.0.0.1:${PORT}"

cat <<EOF

====================================================================
 ✔ 家里（本机）部分完成

 联机管理密码：${ADMIN_PASS}
 配置：/etc/lanqiao-play/play.env（600）、/etc/lanqiao-client/frpc-play.toml
 服务：lanqiao-play、lanqiao-frpc-play

 ▶ 还差云服务器上 2 步（SSH 到面板那台）：

 1) 编辑 /etc/caddy/Caddyfile，把 ${DOMAIN} 站点块的上游改为 frps 18080：

    ${DOMAIN} {
        encode zstd gzip
        reverse_proxy 127.0.0.1:18080 {
            flush_interval -1
            transport http {
                read_timeout 0
                write_timeout 0
                dial_timeout 5s
            }
        }
    }

    然后： caddy validate --config /etc/caddy/Caddyfile && systemctl reload caddy

 2) 让后台「联机管理」能调到本机 playd：

    sed -i 's|^LQ_PLAY_ADMIN_URL=.*|LQ_PLAY_ADMIN_URL=https://${DOMAIN}|' /etc/lanqiao/lanqiao.env
    systemctl restart lanqiao

 3) 验证： curl -sS https://${DOMAIN}/api/health
====================================================================
EOF
