#!/usr/bin/env bash
# ============================================================================
# 岚桥联机 LANQIAO PLAY · 一键安装脚本
#   安装：联机服务端 playd（/opt/lanqiao-play）+ systemd 服务 + Caddy 自动 HTTPS
#   同时准备好：客户端单文件 exe（server.txt 自动写好指向本机域名）
#
# 用法（新服务器，root）：
#   curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install-play.sh | sudo bash
#   # 或者：curl -fsSL ... -o install-play.sh && sudo bash install-play.sh
#   # 非交互：sudo bash install-play.sh --domain play.example.com --email you@example.com --yes
#
# 可选参数：
#   --domain <域名>        联机域名，如 play.example.com（必填）
#   --email <邮箱>         Caddy/Let's Encrypt 通知邮箱（默认 admin@<域名>）
#   --ip <服务器公网IP>    默认自动探测；仅用于 DNS 检查提示
#   --admin-password <pw>  联机管理密码（默认沿用已有/随机生成）
#   --admin-path <path>    独立管理页隐藏路径（默认沿用已有；没装主面板时随机生成）
#   --port <端口>          服务端监听端口（默认 18090，仅本机回环）
#   --yes, -y              非交互（全部用默认/已有配置）
#   --skip-caddy           不配置 Caddy（已有反代时用）
#   --skip-panel           不自动接入岚桥主面板
#   --help
# 也可用环境变量：DOMAIN EMAIL IP ADMIN_PASSWORD ADMIN_PATH PLAY_PORT
#               SMTP_HOST SMTP_PORT SMTP_USER SMTP_PASS SMTP_FROM SMTP_MODE
# ============================================================================
set -euo pipefail

GH_REPO="${GH_REPO:-Q-zhiai/lanqiao-FRP}"
PORT="${PLAY_PORT:-18090}"
INSTALL_DIR="/opt/lanqiao-play"
ENV_DIR="/etc/lanqiao-play"
ENV_FILE="$ENV_DIR/play.env"
SERVICE="lanqiao-play"
CLIENT_VERSION="${PLAY_CLIENT_VERSION:-}"

DOMAIN="${DOMAIN:-}"
EMAIL="${EMAIL:-}"
IP="${IP:-}"
ADMIN_PASSWORD="${ADMIN_PASSWORD:-}"
ADMIN_PATH="${ADMIN_PATH:-}"
ADMIN_PATH_SET=0
YES=0
SKIP_CADDY=0
SKIP_PANEL=0

say()  { printf '\n\033[1;32m==>\033[0m %s\n' "$*"; }
warn() { printf '\033[1;33m[!]\033[0m %s\n' "$*"; }
die()  { printf '\033[1;31m[x]\033[0m %s\n' "$*" >&2; exit 1; }
have_tty() { [ -r /dev/tty ] && [ -w /dev/tty ]; }

while [ $# -gt 0 ]; do
  case "$1" in
    --domain) DOMAIN="${2:-}"; shift 2 ;;
    --domain=*) DOMAIN="${1#*=}"; shift ;;
    --email) EMAIL="${2:-}"; shift 2 ;;
    --email=*) EMAIL="${1#*=}"; shift ;;
    --ip) IP="${2:-}"; shift 2 ;;
    --ip=*) IP="${1#*=}"; shift ;;
    --admin-password) ADMIN_PASSWORD="${2:-}"; shift 2 ;;
    --admin-password=*) ADMIN_PASSWORD="${1#*=}"; shift ;;
    --admin-path) ADMIN_PATH="${2:-}"; ADMIN_PATH_SET=1; shift 2 ;;
    --admin-path=*) ADMIN_PATH="${1#*=}"; ADMIN_PATH_SET=1; shift ;;
    --port) PORT="${2:-}"; shift 2 ;;
    --port=*) PORT="${1#*=}"; shift ;;
    --yes|-y) YES=1; shift ;;
    --skip-caddy) SKIP_CADDY=1; shift ;;
    --skip-panel) SKIP_PANEL=1; shift ;;
    --help|-h) sed -n '2,30p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) die "未知参数：$1（--help 查看用法）" ;;
  esac
done

[ "$(id -u)" = "0" ] || die "请用 root 运行（sudo bash install-play.sh）"
command -v apt-get >/dev/null 2>&1 || die "此脚本支持 Ubuntu / Debian（apt-get）。其他系统请参考 docs/PLAY.md 手动部署。"

# ---------- 小工具 ----------
old_env() { [ -f "$ENV_FILE" ] && sed -n "s/^$1=//p" "$ENV_FILE" | tail -1 || true; }
rand_hex() { head -c 16 /dev/urandom | od -An -tx1 | tr -d ' \n' | cut -c1-"${1:-16}"; }
ask() { # $1=提示 $2=默认值 $3=是否必填(1/0) → 结果打到 stdout
  local prompt="$1" def="${2:-}" req="${3:-0}" ans=""
  if [ "$YES" != "1" ] && have_tty; then
    printf '%s%s [%s]: ' "$prompt" "$([ "$req" = 1 ] && echo ' *')" "$def" > /dev/tty
    IFS= read -r ans < /dev/tty || true
  fi
  [ -z "$ans" ] && ans="$def"
  echo "$ans"
}
ask_secret() {
  local prompt="$1" def="${2:-}" ans=""
  if [ "$YES" != "1" ] && have_tty; then
    printf '%s [%s]: ' "$prompt" "$([ -n "$def" ] && echo '留空=沿用/随机' || echo '留空=随机生成')" > /dev/tty
    IFS= read -rs ans < /dev/tty || true
    printf '\n' > /dev/tty
  fi
  [ -z "$ans" ] && ans="$def"
  echo "$ans"
}
detect_ip() {
  local ip="" u
  for u in "http://100.100.100.200/latest/meta-data/eipv4" "https://api.ipify.org" "https://ifconfig.me/ip" "https://ipinfo.io/ip"; do
    ip=$(curl -4 -fsS --max-time 5 "$u" 2>/dev/null | tr -d '[:space:]' || true)
    if [[ "$ip" =~ ^([0-9]{1,3}\.){3}[0-9]{1,3}$ ]]; then echo "$ip"; return; fi
  done
  ip=$(hostname -I 2>/dev/null | awk '{print $1}')
  echo "${ip:-}"
}
fetch_asset() { # $1=release asset 名 $2=输出路径 $3=magic 前2字节hex(ELF:7f45 MZ:4d5a)
  local rel="$1" out="$2" magic="$3" url prefix
  url="https://github.com/$GH_REPO/releases/latest/download/$rel"
  for prefix in "" "https://ghproxy.net/" "https://gh.ddlc.top/"; do
    if curl -fsSL --max-time 120 -o "$out" "${prefix}${url}" 2>/dev/null && [ -s "$out" ]; then
      if [ "$(head -c 2 "$out" | od -An -tx1 | tr -d ' \n')" = "$magic" ]; then return 0; fi
    fi
  done
  rm -f "$out"
  return 1
}
set_env_key() { # 文件 键 值
  python3 - "$1" "$2" "$3" <<'PY'
import os, sys
p, k, v = sys.argv[1:4]
lines = open(p, encoding='utf-8').read().splitlines() if os.path.exists(p) else []
out, done = [], False
for ln in lines:
    if ln.startswith(k + '='):
        if not done:
            out.append(k + '=' + v); done = True
    else:
        out.append(ln)
if not done:
    out.append(k + '=' + v)
open(p, 'w', encoding='utf-8').write('\n'.join(out) + '\n')
PY
}

# ---------- 1. 收集配置 ----------
say "岚桥联机 LANQIAO PLAY 一键安装"

if [ -z "$DOMAIN" ]; then DOMAIN=$(ask "联机域名（如 play.example.com）" "" 1); fi
[ -n "$DOMAIN" ] || die "缺少 --domain（联机域名）"
DOMAIN=$(echo "$DOMAIN" | tr 'A-Z' 'a-z' | sed -E 's#^https?://##; s#/.*$##')
[[ "$DOMAIN" =~ ^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$ ]] || die "域名格式不正确：$DOMAIN"

[ -z "$EMAIL" ] && EMAIL=$(ask "ACME 通知邮箱（Caddy 签证书用）" "admin@$DOMAIN" 0)
[ -z "$IP" ] && IP=$(detect_ip)
if [ -n "$IP" ] && [ "$YES" != "1" ] && have_tty; then
  IP=$(ask "本机公网 IP（用于核对 DNS）" "$IP" 0)
fi

OLD_PW=$(old_env PLAY_ADMIN_PASSWORD || true)
if [ -z "$ADMIN_PASSWORD" ]; then
  if [ -n "$OLD_PW" ]; then ADMIN_PASSWORD="$OLD_PW"; else ADMIN_PASSWORD=$(rand_hex 16); fi
fi
if [ "$YES" != "1" ] && have_tty; then
  ADMIN_PASSWORD=$(ask_secret "联机管理密码（回车沿用/随机）" "$ADMIN_PASSWORD")
fi
[ -n "$ADMIN_PASSWORD" ] || die "管理密码不能为空"

# 独立管理页路径：已有则沿用；没装主面板则默认随机；装了就留空（管理统一在主面板）
if [ "$ADMIN_PATH_SET" = "0" ]; then
  ADMIN_PATH=$(old_env PLAY_ADMIN_PATH || true)
  if [ -z "$ADMIN_PATH" ] && [ ! -f /etc/lanqiao/lanqiao.env ]; then
    ADMIN_PATH="/lq-console-$(rand_hex 6)"
  fi
fi

# 主面板地址
PANEL_URL=$(old_env PLAY_PANEL_URL || true)
if [ -z "$PANEL_URL" ] && [ -f /etc/lanqiao/lanqiao.env ]; then
  PANEL_URL=$(sed -n 's/^LQ_PANEL_URL=//p' /etc/lanqiao/lanqiao.env | tail -1 || true)
fi
PANEL_URL="${PANEL_URL%/}"

# SMTP（可选）：已有配置沿用；没有则在交互模式下询问
SMTP_HOST="${SMTP_HOST:-$(old_env PLAY_SMTP_HOST || true)}"
SMTP_PORT="${SMTP_PORT:-$(old_env PLAY_SMTP_PORT || true)}"
SMTP_USER="${SMTP_USER:-$(old_env PLAY_SMTP_USER || true)}"
SMTP_PASS="${SMTP_PASS:-$(old_env PLAY_SMTP_PASS || true)}"
SMTP_FROM="${SMTP_FROM:-$(old_env PLAY_SMTP_FROM || true)}"
SMTP_MODE="${SMTP_MODE:-$(old_env PLAY_SMTP_MODE || true)}"
if [ -z "$SMTP_HOST" ] && [ "$YES" != "1" ] && have_tty; then
  ans=$(ask "是否配置邮箱验证码 SMTP（QQ/163 授权码）？(y/N)" "N" 0)
  if [ "$ans" = "y" ] || [ "$ans" = "Y" ]; then
    SMTP_HOST=$(ask "SMTP 服务器" "smtp.qq.com" 0)
    SMTP_PORT=$(ask "SMTP 端口" "465" 0)
    SMTP_USER=$(ask "SMTP 账号（发件邮箱）" "" 0)
    SMTP_PASS=$(ask_secret "SMTP 授权码" "")
    SMTP_FROM="${SMTP_FROM:-$SMTP_USER}"
  fi
fi
[ -z "$SMTP_PORT" ] && SMTP_PORT=465
[ -z "$SMTP_MODE" ] && { if [ "$SMTP_PORT" = "587" ]; then SMTP_MODE=starttls; else SMTP_MODE=ssl; fi; }
[ -z "$SMTP_FROM" ] && SMTP_FROM="$SMTP_USER"

GITHUB_URL=$(old_env PLAY_GITHUB_URL || true)
[ -z "$GITHUB_URL" ] && GITHUB_URL="https://github.com/$GH_REPO/releases"
MIRROR_URL=$(old_env PLAY_GITHUB_MIRROR_URL || true)
if [ -z "$MIRROR_URL" ]; then
  MIRROR_URL="https://ghproxy.net/https://github.com/$GH_REPO/releases/latest/download/LanqiaoPlay.exe"
fi

echo
echo "  ┌─ 安装配置 ─────────────────────────────────────────────"
echo "  │ 联机域名        : https://$DOMAIN"
echo "  │ 服务器 IP       : ${IP:-（未探测到，请手动确认 DNS）}"
echo "  │ ACME 邮箱       : $EMAIL"
echo "  │ 监听            : 127.0.0.1:$PORT（Caddy 反代）"
echo "  │ 管理密码        : ${ADMIN_PASSWORD:0:2}******（共 ${#ADMIN_PASSWORD} 位）"
echo "  │ 独立管理页      : ${ADMIN_PATH:-（不提供：管理统一在主面板）}"
echo "  │ 主面板          : ${PANEL_URL:-（未检测到主面板；可选安装）}"
echo "  │ SMTP 邮箱验证码 : ${SMTP_HOST:-（未配置：注册只需邮箱+密码）}"
echo "  └────────────────────────────────────────────────────────"
if [ "${#ADMIN_PASSWORD}" -lt 8 ]; then warn "管理密码比较短（${#ADMIN_PASSWORD} 位），建议 ≥12 位"; fi

# DNS 检查（仅提示）
if [ -n "$IP" ] && command -v getent >/dev/null 2>&1; then
  resolved=$(getent ahostsv4 "$DOMAIN" 2>/dev/null | awk 'NR==1{print $1}' || true)
  if [ "$resolved" != "$IP" ]; then
    warn "DNS 检查：$DOMAIN → ${resolved:-未解析}，期望 $IP。"
    warn "请到域名 DNS 把 $DOMAIN 的 A 记录 指向 $IP（Cloudflare 请用「仅 DNS/灰云」），生效后再继续。"
    if [ "$YES" != "1" ] && have_tty; then
      printf '按回车继续（DNS 没生效时 Caddy 签证书会稍后重试）...' > /dev/tty; IFS= read -r _ < /dev/tty || true
    fi
  else
    echo "  DNS 检查通过：$DOMAIN → $resolved"
  fi
fi

# ---------- 2. 安装基础依赖 ----------
say "安装基础依赖（curl / openssl / python3 / ca-certificates …）"
export DEBIAN_FRONTEND=noninteractive
need=""
for c in curl openssl python3; do command -v "$c" >/dev/null 2>&1 || need="$need $c"; done
if [ -n "$need" ]; then
  apt-get update -y -qq >/dev/null
  apt-get install -y -qq ca-certificates gnupg $need >/dev/null
fi

# ---------- 3. 反向代理 + HTTPS（Caddy；80 被 nginx/宝塔占用时自动改用 nginx + certbot） ----------
NGINX_MODE=0
if [ "$SKIP_CADDY" != "1" ]; then
  owner80=$(ss -ltnp 2>/dev/null | awk '$4 ~ /:80$/ {print $NF}' | head -1 || true)
  if command -v nginx >/dev/null 2>&1 && echo "$owner80" | grep -qi nginx; then NGINX_MODE=1; fi
fi

if [ "$NGINX_MODE" = "1" ]; then
  say "检测到 80 端口被 nginx 占用（常见于宝塔面板）→ 使用 nginx 反代 + certbot 证书"
  systemctl disable --now caddy >/dev/null 2>&1 || true
  if [ -d /www/server/panel/vhost/nginx ]; then
    VHOST=/www/server/panel/vhost/nginx/$DOMAIN.conf
    NGINX_BIN=/www/server/nginx/sbin/nginx
  else
    mkdir -p /etc/nginx/conf.d
    VHOST=/etc/nginx/conf.d/$DOMAIN.conf
    NGINX_BIN=$(command -v nginx)
  fi
  WEBROOT=/var/www/lanqiao-acme
  install -d -m 0755 "$WEBROOT/.well-known/acme-challenge"
  write_nginx_vhost() {
    local ssl="$1" ssl_lines=""
    if [ "$ssl" = "1" ]; then
      ssl_lines="    listen 443 ssl http2;
    ssl_certificate /etc/letsencrypt/live/$DOMAIN/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/$DOMAIN/privkey.pem;"
    fi
    cat > "$VHOST" <<EOF
# 岚桥联机（lanqiao-play）— 由 install-play.sh 生成
server {
    listen 80;
$ssl_lines
    server_name $DOMAIN;
    client_max_body_size 420m;
    location /.well-known/acme-challenge/ { root $WEBROOT; }
    location / {
        proxy_pass http://127.0.0.1:$PORT;
        proxy_http_version 1.1;
        proxy_set_header Upgrade \$http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_set_header Host \$host;
        proxy_set_header X-Real-IP \$remote_addr;
        proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto \$scheme;
        proxy_read_timeout 3600s;
        proxy_send_timeout 3600s;
        proxy_buffering off;
    }
}
EOF
  }
  write_nginx_vhost 0
  if ! "$NGINX_BIN" -t >/dev/null 2>&1; then "$NGINX_BIN" -t; die "nginx 配置校验失败（$VHOST）"; fi
  (systemctl reload nginx 2>/dev/null || systemctl restart nginx 2>/dev/null || "$NGINX_BIN" -s reload) || true
  echo "  已写入 nginx 站点：$VHOST（→ 127.0.0.1:$PORT）"
  if ! command -v certbot >/dev/null 2>&1; then
    apt-get update -y -qq >/dev/null 2>&1 || true
    apt-get install -y -qq certbot >/dev/null 2>&1 || true
  fi
  if command -v certbot >/dev/null 2>&1; then
    if certbot certonly --webroot -w "$WEBROOT" -d "$DOMAIN" --non-interactive --agree-tos -m "$EMAIL" --keep-until-expiring >/tmp/lanqiao-certbot.log 2>&1; then
      write_nginx_vhost 1
      "$NGINX_BIN" -t >/dev/null 2>&1 && (systemctl reload nginx 2>/dev/null || systemctl restart nginx 2>/dev/null || "$NGINX_BIN" -s reload) || true
      echo "  TLS 证书已签发（/etc/letsencrypt/live/$DOMAIN；续期由 certbot 自带 timer 处理）"
    else
      warn "certbot 签发失败，详见 /tmp/lanqiao-certbot.log（HTTP 反代已可用）"
    fi
  else
    warn "certbot 不可用，当前只有 HTTP 反代（无 HTTPS）"
  fi
else
  if [ "$SKIP_CADDY" != "1" ]; then

    if ! command -v caddy >/dev/null 2>&1; then
      say "安装 Caddy（官方 apt 源）…"
      apt-get install -y -qq debian-keyring debian-archive-keyring apt-transport-https gnupg curl >/dev/null 2>&1 || true
      curl -1sLf 'https://dl.cloudsmith.io/public/caddy/stable/gpg.key' | gpg --dearmor --yes -o /usr/share/keyrings/caddy-stable-archive-keyring.gpg
      curl -1sLf 'https://dl.cloudsmith.io/public/caddy/stable/debian.deb.txt' > /etc/apt/sources.list.d/caddy-stable.list
      apt-get update -y -qq >/dev/null
      apt-get install -y -qq caddy >/dev/null
    fi
    CADDYFILE="${CADDYFILE:-/etc/caddy/Caddyfile}"
    if [ -f "$CADDYFILE" ] && grep -qE "^[[:space:]]*$DOMAIN([[:space:]]|,|\{)" "$CADDYFILE"; then
      echo "  Caddyfile 已有 $DOMAIN 站点块，跳过"
    else
      [ -f "$CADDYFILE" ] && cp -a "$CADDYFILE" "$CADDYFILE.bak.$(date +%s)"
      mkdir -p "$(dirname "$CADDYFILE")"
      cat >> "$CADDYFILE" <<EOF

# 岚桥联机（lanqiao-play）: $DOMAIN → 127.0.0.1:$PORT
$DOMAIN {
	encode zstd gzip
	reverse_proxy 127.0.0.1:$PORT
}
EOF
      echo "  已把 $DOMAIN 站点块追加到 $CADDYFILE"
    fi
    caddy validate --config "$CADDYFILE" --adapter caddyfile >/dev/null
    systemctl enable caddy >/dev/null 2>&1 || true
    systemctl reload caddy 2>/dev/null || systemctl restart caddy
  fi
fi

# ---------- 4. 下载 playd / 客户端 ----------
say "下载联机服务端 playd（GitHub Release: 最新）"
TMPD=$(mktemp -d)
trap 'rm -rf "$TMPD"' EXIT
if ! fetch_asset "playd-linux-amd64" "$TMPD/playd" "7f45"; then
  # 兜底：latest 里没有 playd 资产时（某次发版漏传），改从已知含 playd 的固定 release 下载
  say "latest 里没拿到 playd，尝试固定版本 v2.9.4 …"
  for prefix in "" "https://ghproxy.net/" "https://gh.ddlc.top/"; do
    if curl -fsSL --max-time 120 -o "$TMPD/playd" "${prefix}https://github.com/$GH_REPO/releases/download/v2.9.4/playd-linux-amd64" 2>/dev/null && [ -s "$TMPD/playd" ] && [ "$(head -c 2 "$TMPD/playd" | od -An -tx1 | tr -d ' \n')" = "7f45" ]; then break; fi
    rm -f "$TMPD/playd"
  done
  if [ ! -s "$TMPD/playd" ] || [ "$(head -c 2 "$TMPD/playd" | od -An -tx1 | tr -d ' \n')" != "7f45" ]; then
    if command -v go >/dev/null 2>&1 && command -v git >/dev/null 2>&1; then
      say "Release 资产下载失败，尝试从源码构建（go build）…"
      git clone --depth 1 "https://github.com/$GH_REPO" "$TMPD/src" >/dev/null 2>&1 || die "git clone 失败"
      ( cd "$TMPD/src/backend" && CGO_ENABLED=0 GOOS=linux GOARCH=amd64 go build -trimpath -ldflags '-s -w' -o "$TMPD/playd" ./cmd/playd ) || die "go build 失败"
    else
      die "无法下载 playd（GitHub Release 无资产或网络不通），也没装 go/git 可自行构建。"
    fi
  fi
fi

have_client=0
if fetch_asset "LanqiaoPlay.exe" "$TMPD/LanqiaoPlay.exe" "4d5a"; then have_client=1; else warn "下载客户端 exe 失败（不影响服务端）；可稍后手动上传"; fi

# ---------- 5. 用户 / 目录 / 二进制 ----------
say "创建用户与目录"
id lanqiao >/dev/null 2>&1 || useradd --system --home-dir "$INSTALL_DIR" --shell /usr/sbin/nologin lanqiao
install -d -m 0755 "$INSTALL_DIR" "$INSTALL_DIR/bin" "$INSTALL_DIR/client"
install -d -m 0700 -o lanqiao -g lanqiao "$INSTALL_DIR/data" "$INSTALL_DIR/data/updates"
install -m 0755 -o root -g root "$TMPD/playd" "$INSTALL_DIR/bin/playd"

# ---------- 6. 写 env ----------
say "写入 $ENV_FILE"
install -d -m 0755 "$ENV_DIR"
umask 077
cat > "$ENV_FILE.new" <<EOF
# 岚桥联机 LANQIAO PLAY（由 install-play.sh 生成/更新）
PLAY_ADDR=127.0.0.1:$PORT
PLAY_DATA_DIR=$INSTALL_DIR/data
PLAY_PUBLIC_URL=https://$DOMAIN
PLAY_ADMIN_PASSWORD=$ADMIN_PASSWORD
PLAY_ADMIN_PATH=$ADMIN_PATH
PLAY_PANEL_URL=$PANEL_URL
PLAY_GITHUB_URL=$GITHUB_URL
PLAY_GITHUB_MIRROR_URL=$MIRROR_URL
PLAY_SMTP_HOST=$SMTP_HOST
PLAY_SMTP_PORT=$SMTP_PORT
PLAY_SMTP_USER=$SMTP_USER
PLAY_SMTP_PASS=$SMTP_PASS
PLAY_SMTP_FROM=$SMTP_FROM
PLAY_SMTP_MODE=$SMTP_MODE
EOF
chown root:root "$ENV_FILE.new"; chmod 0600 "$ENV_FILE.new"; mv -f "$ENV_FILE.new" "$ENV_FILE"
umask 022

# ---------- 7. systemd ----------
say "写入 systemd 服务并启动 $SERVICE"
cat > "/etc/systemd/system/$SERVICE.service" <<EOF
[Unit]
Description=Lanqiao Play (岚桥联机服务端)
After=network-online.target
Wants=network-online.target

[Service]
Type=simple
User=lanqiao
Group=lanqiao
EnvironmentFile=$ENV_FILE
ExecStart=$INSTALL_DIR/bin/playd
Restart=always
RestartSec=3
NoNewPrivileges=true
ProtectSystem=strict
ReadWritePaths=$INSTALL_DIR/data
ProtectHome=true
PrivateTmp=true
LimitNOFILE=65536
MemoryMax=160M

[Install]
WantedBy=multi-user.target
EOF
systemctl daemon-reload
systemctl enable "$SERVICE" >/dev/null 2>&1 || true
systemctl restart "$SERVICE"
sleep 2
systemctl is-active --quiet "$SERVICE" || { journalctl -u "$SERVICE" -n 40 --no-pager || true; die "服务没起来，请查看上面日志"; }
curl -fsS --max-time 5 "http://127.0.0.1:$PORT/api/health" >/dev/null || die "健康检查失败（127.0.0.1:$PORT/api/health）"
echo "  playd 已启动（127.0.0.1:$PORT）"

# 若没显式指定客户端版本：取服务端更新库里已有的最新版本（避免重跑脚本时用旧版本号覆盖更新库），否则兜底 v0.1.6
if [ -z "$CLIENT_VERSION" ]; then
  CLIENT_VERSION=$(python3 -c 'import sqlite3,sys
try:
    c=sqlite3.connect(sys.argv[1]); vs=[r[0] for r in c.execute("select version from updates") if r[0]]
    key=lambda v: tuple(int(x) for x in v.lstrip("v").split("."))
    print(max(vs,key=key) if vs else "")
except Exception: print("")' "$INSTALL_DIR/data/play.db" 2>/dev/null || true)
fi
[ -z "$CLIENT_VERSION" ] && CLIENT_VERSION="v0.1.6"

# ---------- 8. 客户端：exe + server.txt + zip ----------
CLIENT_ZIP=""
if [ "$have_client" = "1" ]; then
  say "准备客户端（server.txt 自动指向本服务器）"
  # CLIENT_DEFAULT_BASE：可选的「exe 内置默认服务器」域名（如 play.example.com）。
  # 当本机域名与它一致时，exe 可直接连默认服务器（可单文件直下）；否则走带 server.txt 的 zip。
  CLIENT_DEFAULT_BASE="${CLIENT_DEFAULT_BASE:-play.example.com}"
  if [ "$DOMAIN" = "$CLIENT_DEFAULT_BASE" ]; then
    install -m 0644 -o lanqiao -g lanqiao "$TMPD/LanqiaoPlay.exe" "$INSTALL_DIR/data/updates/LanqiaoPlay.exe"
  fi
  # 非默认域名且 client 里已有定制 exe（例如默认连本域名的专属版）时不覆盖它
  if [ "$DOMAIN" = "$CLIENT_DEFAULT_BASE" ] || [ ! -f "$INSTALL_DIR/client/LanqiaoPlay.exe" ]; then
    install -m 0644 -o root -g root "$TMPD/LanqiaoPlay.exe" "$INSTALL_DIR/client/LanqiaoPlay.exe"
  fi
  printf '%s\n' "https://$DOMAIN" > "$INSTALL_DIR/client/server.txt"
  chmod 0644 "$INSTALL_DIR/client/server.txt"
  CLIENT_ZIP="$TMPD/LanqiaoPlay-Windows-x64-$CLIENT_VERSION.zip"
  python3 - "$CLIENT_ZIP" "$TMPD/LanqiaoPlay.exe" "$INSTALL_DIR/client/server.txt" <<'PY'
import sys, zipfile
z = zipfile.ZipFile(sys.argv[1], 'w', zipfile.ZIP_DEFLATED)
z.write(sys.argv[2], 'LanqiaoPlay.exe')
z.write(sys.argv[3], 'server.txt')
z.close()
PY
  cp -f "$CLIENT_ZIP" "$INSTALL_DIR/client/LanqiaoPlay-Windows-x64-$CLIENT_VERSION.zip"
  echo "  $INSTALL_DIR/client/  →  LanqiaoPlay.exe + server.txt（+ zip）"
fi

# ---------- 9. 上传更新包（管理端） ----------
if [ -n "$CLIENT_ZIP" ] && [ -f "$CLIENT_ZIP" ]; then
  login_json=$(python3 -c 'import json,sys;print(json.dumps({"password":sys.argv[1]}))' "$ADMIN_PASSWORD")
  token=$(curl -fsS --max-time 10 -X POST "http://127.0.0.1:$PORT/api/admin/login" -H 'Content-Type: application/json' -d "$login_json" 2>/dev/null | python3 -c 'import sys,json;print(json.load(sys.stdin).get("token",""))' 2>/dev/null || true)
  if [ -n "$token" ]; then
    exists=$(curl -fsS --max-time 10 -H "Authorization: Bearer $token" "http://127.0.0.1:$PORT/api/admin/updates" 2>/dev/null | python3 -c 'import sys,json;print(any(u.get("version")==sys.argv[1] for u in json.load(sys.stdin).get("updates",[])))' "$CLIENT_VERSION" 2>/dev/null || echo False)
    if [ "$exists" != "True" ]; then
      curl -fsS --max-time 60 -H "Authorization: Bearer $token" -F "version=$CLIENT_VERSION" -F "notes=由 install-play.sh 自动上传：客户端 + server.txt（自动指向 https://$DOMAIN）" -F "file=@$CLIENT_ZIP;type=application/zip" "http://127.0.0.1:$PORT/api/admin/updates" >/dev/null && echo "  已上传客户端更新包 $CLIENT_VERSION"
    else
      echo "  更新库里已有 $CLIENT_VERSION，跳过上传"
    fi
  fi
fi

# ---------- 10. 接入岚桥主面板（如果装了） ----------
PANEL_OK=0
if [ "$SKIP_PANEL" != "1" ] && [ -f /etc/lanqiao/lanqiao.env ]; then
  say "检测到岚桥主面板：自动接入「联机管理」"
  before=$(md5sum /etc/lanqiao/lanqiao.env | awk '{print $1}')
  set_env_key /etc/lanqiao/lanqiao.env LQ_PLAY_ADMIN_URL "http://127.0.0.1:$PORT"
  set_env_key /etc/lanqiao/lanqiao.env LQ_PLAY_ADMIN_PASSWORD "$ADMIN_PASSWORD"
  chmod 0600 /etc/lanqiao/lanqiao.env
  after=$(md5sum /etc/lanqiao/lanqiao.env | awk '{print $1}')
  if [ "$before" != "$after" ]; then systemctl restart lanqiao 2>/dev/null || true; sleep 2; fi
  PANEL_OK=1
  echo "  主面板：${PANEL_URL:-http://<本机>:8088} → 左侧「联机管理」"
fi

# ---------- 11. HTTPS 检查 ----------
say "检查 https://$DOMAIN （Caddy 首次签证书可能要几秒）"
https_ok=0
for _ in $(seq 1 25); do
  if curl -fsS --max-time 4 "https://$DOMAIN/api/health" >/dev/null 2>&1; then https_ok=1; break; fi
  sleep 2
done

# ---------- 12. 完成 ----------
echo
echo "======================================================================"
echo "  ✅ 岚桥联机服务端部署完成"
echo "======================================================================"
echo "  门户 / 下载客户端 : https://$DOMAIN"
echo "  一键下载 exe      : https://$DOMAIN/download"
echo "  健康检查          : https://$DOMAIN/api/health"
if [ "$PANEL_OK" = "1" ]; then
  echo "  后台管理          : ${PANEL_URL:-主面板} → 左侧「联机管理」"
elif [ -n "$ADMIN_PATH" ]; then
  echo "  后台管理（独立）  : https://$DOMAIN$ADMIN_PATH"
fi
echo "  管理密码          : $ADMIN_PASSWORD"
echo "  服务端            : $INSTALL_DIR/bin/playd（systemd: $SERVICE）"
echo "  数据              : $INSTALL_DIR/data（play.db + updates/）"
if [ "$have_client" = "1" ]; then
  echo "  可分享的客户端    : $INSTALL_DIR/client/  (LanqiaoPlay.exe + server.txt)"
  echo "                      把整个文件夹压缩发给朋友即可（server.txt 已写好连到本服务器）"
  if [ "$DOMAIN" != "$CLIENT_DEFAULT_BASE" ] && [ ! -f "$INSTALL_DIR/data/updates/LanqiaoPlay.exe" ]; then
    echo "  注：非默认域名时，网站 /download 下载的是 zip（含 server.txt）——解压后运行，才会连到 $DOMAIN"
  fi
fi
echo
if [ "$https_ok" = "1" ]; then
  echo "  ✔ HTTPS 正常（证书已签发）"
else
  warn "https://$DOMAIN 暂时访问失败：常见原因 ① DNS 的 A 记录还没指到 $IP ② 防火墙/安全组未放行 80、443 ③ 证书还在签发"
  echo "     DNS: $DOMAIN → $IP；安全组放行 TCP 80/443、以及 SSH 端口。等 DNS 生效后 Caddy 会自动重试签证书。"
fi
echo "======================================================================"
