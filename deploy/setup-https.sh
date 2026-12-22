#!/usr/bin/env bash
# 岚桥 LANQIAO · 阶段二：域名 + Caddy 自动 HTTPS
#
# 用法（在服务器以 root 运行，可先 --dry-run）：
#   bash /opt/lanqiao/deploy/setup-https.sh --email you@example.com [--panel-domain frp.example.com] [--tunnel-domain frp.example.com]
#        [--bind-loopback] [--force] [--dry-run]
#
# 前提：
#   1. DNS 已指向本机公网 IP，且 Cloudflare 为「灰云 / 仅 DNS」（橙云代理会导致 HTTP-01 失败、
#      通配子域 on-demand 证书永远拿不到；坚持橙云需改用 DNS-01 插件，本脚本不支持）。
#   2. 阿里云安全组已放行 TCP 80 / 443。
#   3. lanqiao.service 已安装并健康。
#
# 动作：
#   - 安装 Caddy（apt 官方源，失败回退 Ubuntu universe 版；再失败则退出，不下载二进制）
#   - 渲染 /etc/caddy/Caddyfile，caddy validate
#   - --bind-loopback：把控制面改为只监听 127.0.0.1:8088（推荐，之后只能经 https://域名 访问）
#   - 写入 LQ_PANEL_URL=https://<panel-domain> 与 LQ_DOMAIN_READY=true，重启 lanqiao
#   - 验证 https://<panel-domain>/api/health
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=common.sh
. "$SCRIPT_DIR/common.sh"

EMAIL=""
PANEL_DOMAIN="$LQ_DEFAULT_DOMAIN"
TUNNEL_DOMAIN="$LQ_DEFAULT_DOMAIN"
BIND_LOOPBACK=0
FORCE=0
NO80=0

usage() { sed -n '2,20p' "$0" | sed 's/^# \{0,1\}//'; exit "${1:-0}"; }
while [ $# -gt 0 ]; do
  case "$1" in
    --email)          EMAIL="$2"; shift 2 ;;
    --panel-domain)   PANEL_DOMAIN="$2"; shift 2 ;;
    --tunnel-domain)  TUNNEL_DOMAIN="$2"; shift 2 ;;
    --bind-loopback)  BIND_LOOPBACK=1; shift ;;
    --no-80)          NO80=1; shift ;;
    --force)          FORCE=1; shift ;;
    --dry-run)        DRY_RUN=1; shift ;;
    -h|--help)        usage 0 ;;
    *) die "未知参数：$1（--help 查看用法）" ;;
  esac
done

require_root
[ -n "$EMAIL" ] || die "必须提供 ACME 邮箱：--email you@example.com"
require_cmd systemctl
http_ok "http://127.0.0.1:8088/api/health" || die "控制面 8088 健康检查失败，先完成阶段一安装再执行本脚本"

ENV_FILE="$LQ_ETC/lanqiao.env"
CADDYFILE="/etc/caddy/Caddyfile"

# ---- 1. 检查 DNS 与 Cloudflare 灰云 ----
step "检查 DNS 解析"
PUBLIC_IPS="$(hostname -I 2>/dev/null || ip -4 -o addr show | awk '{print $4}' | cut -d/ -f1 | tr '\n' ' ')"
info "本机地址：$PUBLIC_IPS"
CF_RANGES='^(104\.(1[6-9]|2[0-9]|3[0-9]|4[0-9]|5[0-9]|6[0-9]|7[0-9]|8[0-9]|9[0-9])\.|104\.2[0-7]\.|172\.6[4-9]\.|172\.7[01]\.|162\.15[89]\.|188\.114\.|198\.41\.|173\.245\.|141\.101\.|190\.93\.|108\.162\.|131\.0\.|103\.(21|22|31)\.|188\.114\.|141\.101\.)'
for d in "$PANEL_DOMAIN" "test.$TUNNEL_DOMAIN"; do
  if command -v dig >/dev/null 2>&1; then
    resolved="$(dig +short A "$d" 2>/dev/null | grep -E '^[0-9]+\.' | tr '\n' ' ')"
  else
    resolved="$(getent ahostsv4 "$d" 2>/dev/null | awk '{print $1}' | sort -u | tr '\n' ' ')"
  fi
  if [ -z "$resolved" ]; then
    warn "$d 未解析到任何 A 记录"
    [ "$FORCE" = 1 ] || die "DNS 未就绪；修正后重试，或 --force 跳过检查"
  else
    info "$d → $resolved"
    if echo "$resolved" | grep -Eq "$CF_RANGES"; then
      warn "$d 解析到 Cloudflare 代理地址（橙云）。HTTP-01 会失败、on-demand 子域证书拿不到。"
      warn "请在 Cloudflare 改为「仅 DNS / 灰云」并等待生效后重试。"
      [ "$FORCE" = 1 ] || die "Cloudflare 橙云未关闭；改完重试，或 --force 强行继续（通常仍会失败）"
    fi
    matched=0
    for ip in $PUBLIC_IPS; do echo "$resolved" | grep -qw "$ip" && matched=1; done
    [ "$matched" = 1 ] || warn "$d 未解析到本机地址（若服务器在 NAT 后或使用弹性 IP 可忽略）"
  fi
done

# ---- 2. 检查 80/443 空闲 ----
step "检查 80/443 端口"
for p in 80 443; do
  line="$(listen_info "$p" tcp)"
  line="${line%%$'\n'*}"
  if [ -n "$line" ]; then
    unit="$(echo "$line" | cut -d'|' -f5)"
    if [ "$unit" = "caddy.service" ]; then
      info "端口 $p 已由 caddy.service 占用（将复用）"
    elif [ "$p" = 80 ] && [ "$NO80" = 0 ]; then
      # 80 被 nginx/宝塔占用很常见：自动退化为 443-only（TLS-ALPN-01 签发，HTTP 跳转留给 nginx）
      warn "端口 80 已被占用：$line"
      warn "自动切换为 443-only 模式（不再由 Caddy 监听 80；证书用 TLS-ALPN-01 签发）"
      NO80=1
    elif [ "$p" = 80 ]; then
      info "端口 80 被占用（--no-80：由现有服务处理 HTTP，Caddy 只监听 443）"
    else
      die "端口 $p 已被占用：$line 。请先释放 443（旧 FRP-Panel 若占用请先迁移）"
    fi
  fi
done
[ "$NO80" = 1 ] && info "Caddy 将只监听 443；如需 HTTP→HTTPS 跳转，可在 nginx 里加一条 server 块" 

# ---- 3. 安装 Caddy ----
step "安装 Caddy"
if command -v caddy >/dev/null 2>&1; then
  info "已安装：$(caddy version 2>/dev/null || echo caddy)"
else
  run apt-get update -y
  # 官方源（需要 cloudsmith 的 gpg key）；失败回退到发行版仓库
  if [ "$DRY_RUN" != 1 ]; then
    apt-get install -y debian-keyring debian-archive-keyring apt-transport-https curl >/dev/null
    if curl -1sLf 'https://dl.cloudsmith.io/public/caddy/stable/gpg.key' | gpg --dearmor -o /usr/share/keyrings/caddy-stable-archive-keyring.gpg 2>/dev/null \
       && curl -1sLf 'https://dl.cloudsmith.io/public/caddy/stable/debian.deb.txt' -o /etc/apt/sources.list.d/caddy-stable.list \
       && apt-get update -y >/dev/null 2>&1 \
       && apt-get install -y caddy; then
      info "已从官方 apt 源安装 Caddy"
    else
      warn "官方源不可达，回退到发行版仓库（版本可能较旧）"
      apt-get install -y caddy || die "Caddy 安装失败：请手动安装后重跑"
    fi
  else
    info "[dry-run] 将安装 caddy（官方源，失败回退 universe）"
  fi
fi

# ---- 4. 渲染 Caddyfile ----
step "渲染 $CADDYFILE"
TPL="$SCRIPT_DIR/Caddyfile.tmpl"
[ -f "$TPL" ] || die "缺少模板 $TPL"
if [ "$DRY_RUN" != 1 ]; then
  [ -f "$CADDYFILE" ] && cp -a "$CADDYFILE" "$CADDYFILE.bak.$(date +%Y%m%d%H%M%S)"
  install -d -m 0755 /etc/caddy
  sed -e "s|__ACME_EMAIL__|$EMAIL|g" -e "s|__PANEL_DOMAIN__|$PANEL_DOMAIN|g" -e "s|__TUNNEL_DOMAIN__|$TUNNEL_DOMAIN|g" "$TPL" > "$CADDYFILE"
  chmod 0644 "$CADDYFILE"
  caddy validate --config "$CADDYFILE" || die "Caddyfile 校验失败，已保留旧文件备份"
  systemctl enable caddy >/dev/null 2>&1 || true
  systemctl restart caddy
  sleep 3
  systemctl is-active caddy >/dev/null || { journalctl -u caddy -n 40 --no-pager; die "caddy 启动失败"; }
else
  info "[dry-run] 将写入 $CADDYFILE 并重启 caddy（统一 443 on-demand）"
  sed -e "s|__ACME_EMAIL__|$EMAIL|g" -e "s|__PANEL_DOMAIN__|$PANEL_DOMAIN|g" -e "s|__TUNNEL_DOMAIN__|$TUNNEL_DOMAIN|g" "$TPL"
fi

# ---- 5. 切换控制面配置 ----
step "更新控制面环境变量"
set_env() { # key value
  local f="$ENV_FILE"
  if grep -qE "^$1=" "$f"; then
    sed -i "s|^$1=.*$|$1=$2|" "$f"
  else
    printf '%s=%s\n' "$1" "$2" >> "$f"
  fi
}
if [ "$DRY_RUN" != 1 ]; then
  [ -f "$ENV_FILE" ] || die "缺少 $ENV_FILE"
  cp -a "$ENV_FILE" "$ENV_FILE.bak.$(date +%Y%m%d%H%M%S)"; chmod 0600 "$ENV_FILE".bak.*
  set_env LQ_PANEL_URL "https://$PANEL_DOMAIN"
  set_env LQ_DOMAIN "$TUNNEL_DOMAIN"
  set_env LQ_DOMAIN_READY true
  [ "$BIND_LOOPBACK" = 1 ] && set_env LQ_ADDR "127.0.0.1:8088"
  chmod 0600 "$ENV_FILE"

  # 数据库里的 settings 优先级高于环境变量，必须同步，否则 domain_ready 仍是 false
  DB="$LQ_ROOT/data/lanqiao.db"
  if [ -f "$DB" ] && command -v python3 >/dev/null 2>&1; then
    python3 - "$DB" "$PANEL_DOMAIN" "$TUNNEL_DOMAIN" <<'PYEOF'
import sqlite3, sys
db, panel, tunnel = sys.argv[1], sys.argv[2], sys.argv[3]
c = sqlite3.connect(db)
for k, v in (("panel_url", "https://" + panel), ("domain", tunnel), ("domain_ready", "true")):
    c.execute("INSERT INTO settings(key,value) VALUES(?,?) "
              "ON CONFLICT(key) DO UPDATE SET value=excluded.value", (k, v))
c.commit(); c.close()
print("settings updated:", panel, tunnel)
PYEOF
    chown lanqiao:lanqiao "$DB" "$DB"-wal "$DB"-shm 2>/dev/null || true
  fi

  # frps 的 subDomainHost 决定平台子域后缀，改了平台域名必须同步并重启数据面
  FRPS_TOML="$LQ_ETC/frps.toml"
  if [ -f "$FRPS_TOML" ] && ! grep -q "subDomainHost = \"$TUNNEL_DOMAIN\"" "$FRPS_TOML"; then
    sed -i "s|^subDomainHost = .*|subDomainHost = \"$TUNNEL_DOMAIN\"|" "$FRPS_TOML"
    if "$LQ_ROOT/bin/frps" verify -c "$FRPS_TOML" >/dev/null 2>&1; then
      info "frps subDomainHost → $TUNNEL_DOMAIN，重启数据面"
      systemctl restart "$LQ_FRPS_SERVICE"
    else
      warn "frps 配置校验失败，subDomainHost 未生效"
    fi
  fi

  # 平台域名变了：把旧的 <sub>.<旧平台域名> 规则域名迁移到新后缀，避免映射指向不存在的解析
  if [ -f "$DB" ] && command -v python3 >/dev/null 2>&1; then
    python3 - "$DB" "$TUNNEL_DOMAIN" <<'PYEOF'
import sqlite3, sys
db, tunnel = sys.argv[1], sys.argv[2]
c = sqlite3.connect(db)
rows = c.execute("SELECT id, domain FROM rules WHERE type='http' AND domain<>'' AND domain NOT LIKE ?",
                 ("%." + tunnel,)).fetchall()
changed = 0
for rid, domain in rows:
    parts = domain.rsplit(".", 1)
    # 只迁移“看起来是平台子域”的两段式域名（xxx.<旧后缀>），自定义域名不动
    if parts[-1] in ("top", "com", "cn", "net", "org", "xyz", "io") and domain.count(".") >= 2:
        prefix = domain.split(".")[0]
        if prefix and prefix not in ("www", "api", "admin"):
            new = prefix + "." + tunnel
            if not c.execute("SELECT 1 FROM rules WHERE domain=? AND id<>?", (new, rid)).fetchone():
                c.execute("UPDATE rules SET domain=?, updated_at=? WHERE id=?", (new, __import__("datetime").datetime.utcnow().isoformat() + "Z", rid))
                changed += 1
c.commit(); c.close()
print("migrated rule domains:", changed)
PYEOF
  fi

  systemctl restart lanqiao
  wait_health "http://127.0.0.1:8088/api/health" 30 || { print_troubleshoot; die "重启后控制面不健康，已保留 env 备份"; }
else
  info "[dry-run] LQ_PANEL_URL=https://$PANEL_DOMAIN LQ_DOMAIN_READY=true $( [ "$BIND_LOOPBACK" = 1 ] && echo 'LQ_ADDR=127.0.0.1:8088' )"
fi

# ---- 6. 验证 ----
step "验证 HTTPS"
if [ "$DRY_RUN" != 1 ]; then
  sleep 3
  if command -v curl >/dev/null 2>&1; then
    if curl -fsS -m 20 "https://$PANEL_DOMAIN/api/health" >/dev/null 2>&1; then
      info "面板 HTTPS 正常：https://$PANEL_DOMAIN"
    else
      warn "HTTPS 首次验证失败（证书签发可能需要几十秒）。排查：
    journalctl -u caddy -n 50 --no-pager
    curl -I http://$PANEL_DOMAIN/api/health"
    fi
  fi
  [ "$BIND_LOOPBACK" = 1 ] && warn "控制面已改为仅监听 127.0.0.1:8088；如需回到 IP 直连：
    sed -i 's|^LQ_ADDR=.*|LQ_ADDR=0.0.0.0:8088|' $ENV_FILE && systemctl restart lanqiao"
fi
info "完成。之后可关闭安全组对 8088 的放行（仅保留 80/443/7000/20000-29999）。"
