#!/usr/bin/env bash
# 岚桥 LANQIAO · 迁移导入（在新服务器上恢复旧服务器导出的迁移包）
#
# 一般不用直接调用：用根目录 install.sh 的 `--bundle <包>` 即可（它会先装好同版本，再调用本脚本）。
#
# 单独用法（新机已装好岚桥、还没配置域名时）：
#   sudo bash deploy/migrate-import.sh --bundle lanqiao-migrate-xxx.tar.gz \
#        [--release-dir <同版本发布包目录>] [--public-host <新公网IP或域名>] \
#        [--cf-token <Cloudflare API Token>] [--dry-run]
#
# 迁移包内容：manifest.json（域名/入口信息）、lanqiao.db（全部数据）、secrets.env（frps 密钥）。
# 恢复后会：重写 lanqiao.env / frps.toml → 按旧域名启用 Caddy HTTPS（证书在新机自动重签）→
# 如提供 Cloudflare Token 则把指向旧 IP 的 A 记录切到新机 IP。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=common.sh
. "$SCRIPT_DIR/common.sh"

RELEASE_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
BUNDLE=""
PUBLIC_HOST_OVERRIDE=""
CF_TOKEN="${CF_API_TOKEN:-}"
while [ $# -gt 0 ]; do
  case "$1" in
    --bundle)       BUNDLE="${2:-}"; shift 2 ;;
    --release-dir)  RELEASE_DIR="$(cd "$2" && pwd)"; shift 2 ;;
    --public-host)  PUBLIC_HOST_OVERRIDE="${2:-}"; shift 2 ;;
    --cf-token)     CF_TOKEN="${2:-}"; shift 2 ;;
    --dry-run)      DRY_RUN=1; shift ;;
    -h|--help)      sed -n '2,15p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) die "未知参数：$1（--help 查看用法）" ;;
  esac
done

require_root
require_systemd
[ -n "$BUNDLE" ] || die "缺少 --bundle <迁移包路径>"
[ -f "$BUNDLE" ] || die "迁移包不存在：$BUNDLE"
[ -f "$RELEASE_DIR/deploy/install.sh" ] || die "发布包目录不完整：$RELEASE_DIR（缺少 deploy/install.sh）"

ENV_FILE="$LQ_ETC/lanqiao.env"
SECRETS="$LQ_ETC/secrets.env"
DB_DIR="$LQ_ROOT/data"
DB="$DB_DIR/lanqiao.db"
command -v python3 >/dev/null 2>&1 || die "缺少 python3（apt-get install -y python3）"
[ -f "$ENV_FILE" ] || die "未找到 $ENV_FILE —— 请先在新机执行 install.sh 完成基础安装"

TMP="$(mktemp -d /tmp/lanqiao-migrate.XXXXXX)"
trap 'rm -rf "$TMP"' EXIT

step "解包迁移包"
tar -xzf "$BUNDLE" -C "$TMP"
for f in manifest.json lanqiao.db secrets.env; do [ -f "$TMP/$f" ] || die "迁移包缺少 $f"; done
# 迁移包可携带 Cloudflare 凭据（旧机 /opt/lanqiao/data/cloudflare.env，导出时自动打包）；--cf-token 优先
CF_ZONE_PACK=""
if [ -z "$CF_TOKEN" ] && [ -f "$TMP/cloudflare.env" ]; then
  CF_TOKEN="$(env_get "$TMP/cloudflare.env" CF_API_TOKEN || true)"
  CF_ZONE_PACK="$(env_get "$TMP/cloudflare.env" CF_ZONE || true)"
  [ -n "$CF_TOKEN" ] && info "已从迁移包读取 Cloudflare 凭据（自动切 DNS）"
fi
jget() { python3 - "$TMP/manifest.json" "$1" <<'PY'
import json, sys
try:
    d = json.load(open(sys.argv[1], encoding="utf-8"))
except Exception:
    print(""); sys.exit(0)
v = d.get(sys.argv[2], "")
if isinstance(v, bool):
    print("true" if v else "false")
elif v is None:
    print("")
else:
    print(v)
PY
}
PANEL_URL="$(jget panel_url)"
DOMAIN="$(jget domain)"
MANIFEST_PUBLIC="$(jget public_host)"
DOMAIN_READY="$(jget domain_ready)"
EMAIL="$(jget acme_email)"
[ -n "$PANEL_URL" ] || die "manifest.json 缺少 panel_url"
[ -n "$DOMAIN" ] || die "manifest.json 缺少 domain"
[ "$DOMAIN_READY" = "true" ] || DOMAIN_READY=true
PANEL_HOST="$(printf '%s' "$PANEL_URL" | sed -E 's#^https?://##; s#/.*$##')"
[ -n "$PANEL_HOST" ] || die "无法从 panel_url 解析面板域名"

# 目标公网入口：旧包是域名（推荐）→ 保持域名（迁移只切 DNS）；旧包是 IP → 用新机 IP。
CUR_ENV_PUBLIC="$(env_get "$ENV_FILE" LQ_PUBLIC_HOST || true)"
case "$MANIFEST_PUBLIC" in
  ""|[0-9]*.[0-9]*.[0-9]*.[0-9]*) TARGET_PUBLIC="${PUBLIC_HOST_OVERRIDE:-$CUR_ENV_PUBLIC}" ;;
  *) TARGET_PUBLIC="$MANIFEST_PUBLIC" ;;
esac
[ -n "$TARGET_PUBLIC" ] || die "无法确定新公网地址，请加 --public-host <新公网IP或域名>"
[ -n "$EMAIL" ] || EMAIL="admin@$PANEL_HOST"

info "面板地址：$PANEL_URL"
info "平台域名：$DOMAIN    公网入口：$TARGET_PUBLIC    ACME 邮箱：$EMAIL"
info "迁移包导出时间：$(jget exported_at)"

if [ "$DRY_RUN" = 1 ]; then
  step "dry-run：将执行以下步骤（不改动系统）"
  info "1) 备份现有数据到 $LQ_BACKUPS/pre-migrate-<时间>/"
  info "2) 用迁移包的 lanqiao.db + secrets.env 覆盖（保留当前管理员的密码哈希，即旧面板密码）"
  info "3) 更新 $ENV_FILE：LQ_PUBLIC_HOST=$TARGET_PUBLIC LQ_PANEL_URL=$PANEL_URL LQ_DOMAIN=$DOMAIN LQ_DOMAIN_READY=true"
  info "4) 重新渲染 /etc/lanqiao/frps.toml 并重启 lanqiao / lanqiao-frps"
  info "5) setup-https：--email $EMAIL --panel-domain $PANEL_HOST --tunnel-domain $DOMAIN --force"
  if [ -n "$CF_TOKEN" ]; then
    info "6) Cloudflare DNS：把 $DOMAIN 中指向旧 IP 的 A 记录改成新 IP（自动探测）"
  elif [ -f "$TMP/cloudflare.env" ]; then
    info "6) 检测到迁移包里的 cloudflare.env：将自动切 Cloudflare DNS"
  else
    info "6) 未提供 Cloudflare Token：DNS 需手动把 $DOMAIN 的 A 记录指到新机"
  fi
  info "dry-run 完成，未改动系统。"
  exit 0
fi

step "备份当前数据（迁移前）"
BK="$LQ_BACKUPS/pre-migrate-$(date +%Y%m%d-%H%M%S)"
mkdir -p "$BK"
cp -a "$LQ_ETC" "$BK/etc" 2>/dev/null || true
cp -a "$DB_DIR" "$BK/data" 2>/dev/null || true
info "已备份到 $BK"

step "恢复数据库与密钥"
systemctl stop lanqiao 2>/dev/null || true
rm -f "$DB-wal" "$DB-shm"
install -m 0600 -o "$LQ_USER" -g "$LQ_USER" "$TMP/lanqiao.db" "$DB"
install -m 0600 -o root -g root "$TMP/secrets.env" "$SECRETS"

step "更新环境变量与公网入口"
python3 - "$ENV_FILE" "$TARGET_PUBLIC" "$PANEL_URL" "$DOMAIN" "$DOMAIN_READY" <<'PY'
import sys
path, pub, panel, dom, ready = sys.argv[1:6]
vals = {"LQ_PUBLIC_HOST": pub, "LQ_PANEL_URL": panel, "LQ_DOMAIN": dom, "LQ_DOMAIN_READY": ready}
lines = open(path, encoding="utf-8").read().splitlines()
seen, out = set(), []
for ln in lines:
    k = ln.split("=", 1)[0].strip()
    if k in vals and not ln.lstrip().startswith("#"):
        out.append(f"{k}={vals[k]}"); seen.add(k)
    else:
        out.append(ln)
for k, v in vals.items():
    if k not in seen:
        out.append(f"{k}={v}")
open(path, "w", encoding="utf-8").write("\n".join(out) + "\n")
print("env patched:", ", ".join(f"{k}={vals[k]}" for k in vals))
PY
chmod 0600 "$ENV_FILE"
python3 - "$DB" "$TARGET_PUBLIC" <<'PY'
import sqlite3, sys
db, target = sys.argv[1], sys.argv[2]
c = sqlite3.connect(db)
c.execute("INSERT INTO settings(key,value) VALUES('public_host',?) ON CONFLICT(key) DO UPDATE SET value=excluded.value", (target,))
c.commit(); c.close()
print("settings.public_host →", target)
PY
chown "$LQ_USER:$LQ_USER" "$DB" 2>/dev/null || true

step "重新渲染 frps 配置并重启（沿用旧 FRPS 密钥，旧客户端的 token 继续有效）"
bash "$RELEASE_DIR/deploy/install.sh" --dir "$RELEASE_DIR" --yes \
  --public-host "$TARGET_PUBLIC" --panel-url "$PANEL_URL" --subdomain-host "$DOMAIN"

step "按旧域名启用 HTTPS（Caddy 在新机按需重新签发证书）"
if ! bash "$RELEASE_DIR/deploy/setup-https.sh" --email "$EMAIL" --panel-domain "$PANEL_HOST" --tunnel-domain "$DOMAIN" --force; then
  warn "HTTPS 配置没有完全成功。可稍后重跑："
  warn "  sudo bash /opt/lanqiao/deploy/setup-https.sh --email $EMAIL --panel-domain $PANEL_HOST --tunnel-domain $DOMAIN --force"
fi

if [ -n "$CF_TOKEN" ]; then
  step "切换 Cloudflare DNS → 新服务器 IP"
  OLD_IP="$(getent ahostsv4 "$PANEL_HOST" 2>/dev/null | awk 'NR==1{print $1}' || true)"
  if printf '%s' "$OLD_IP" | grep -Eq '^([0-9]{1,3}\.){3}[0-9]{1,3}$'; then
    info "旧 IP（当前 $PANEL_HOST 解析）：$OLD_IP"
    if bash "$SCRIPT_DIR/migrate-dns.sh" --token "$CF_TOKEN" --zone "${CF_ZONE_PACK:-$DOMAIN}" --old-ip "$OLD_IP"; then
      info "DNS 已切换。等待解析生效并触发首次证书签发…"
      for i in 1 2 3 4 5 6 7 8; do
        sleep 5
        if curl -fsS -m 15 "https://$PANEL_HOST/api/health" >/dev/null 2>&1; then info "HTTPS 正常：https://$PANEL_HOST"; break; fi
        [ "$i" = 8 ] && warn "HTTPS 尚未验证通过（DNS 生效/证书签发可能还要几十秒）；稍后重试：curl https://$PANEL_HOST/api/health"
      done
    else
      warn "Cloudflare DNS 自动切换失败（见上面的报错）。请手动把 $DOMAIN 的 A 记录改成新机 IP。"
    fi
  else
    warn "无法从 $PANEL_HOST 解析出旧 IP，跳过自动 DNS 切换；请手动在 Cloudflare 修改 A 记录。"
  fi
else
  info "未提供 Cloudflare Token：请手动把 $DOMAIN 指向旧 IP 的 A 记录（含通配符）改成新机 IP。"
fi

step "迁移完成"
cat <<EOF

  面板地址：$PANEL_URL  （DNS 切到新机 IP 后生效）
  管理员账号：admin（沿用旧面板密码）
  数据：已恢复（隧道 / 映射 / 设置 / 流量与审计）
  旧机回退：旧服务器保持原样，先别急着释放；确认新机正常后再停。
  客户端：已用域名接入 + 自动同步的 frpc 会在 DNS 生效后 20 秒内自动连上新机；
          仍写死旧 IP 的客户端需要改 serverAddr（或重新执行接入命令）。

EOF
