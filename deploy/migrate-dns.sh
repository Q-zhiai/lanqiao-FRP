#!/usr/bin/env bash
# 岚桥 LANQIAO · Cloudflare DNS 一键切换（迁移用）
# 把 Cloudflare 某个 zone 里所有指向「旧 IP」的 A 记录改成「新 IP」。
#
# 用法：
#   sudo bash deploy/migrate-dns.sh --token <CF_API_TOKEN> --zone example.com --old-ip 203.0.113.10 \
#        [--new-ip <新公网IP>] [--dry-run]
#
# Cloudflare API Token 权限：Zone → Zone → Read，Zone → DNS → Edit（范围限该 zone 即可）。
# 不带 --new-ip 时自动探测本机公网 IP（阿里云元数据 eipv4 → 外网回显）。
# 只改 content == --old-ip 的 A 记录；其它记录一律不动。
set -euo pipefail

TOKEN="${CF_API_TOKEN:-}"
ZONE="${CF_ZONE:-}"
OLD_IP=""
NEW_IP=""
DRY_RUN=0
while [ $# -gt 0 ]; do
  case "$1" in
    --token)   TOKEN="${2:-}"; shift 2 ;;
    --zone)    ZONE="${2:-}"; shift 2 ;;
    --old-ip)  OLD_IP="${2:-}"; shift 2 ;;
    --new-ip)  NEW_IP="${2:-}"; shift 2 ;;
    --dry-run) DRY_RUN=1; shift ;;
    -h|--help) sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "未知参数：$1（--help 查看用法）" >&2; exit 2 ;;
  esac
done

[ -n "$TOKEN" ] || { echo "缺少 --token <Cloudflare API Token>（权限：Zone:Read + DNS:Edit）" >&2; exit 2; }
[ -n "$ZONE" ] || { echo "缺少 --zone <域名，例如 example.com>" >&2; exit 2; }
[ -n "$OLD_IP" ] || { echo "缺少 --old-ip <旧服务器公网 IP>" >&2; exit 2; }
command -v python3 >/dev/null 2>&1 || { echo "缺少 python3（apt-get install -y python3）" >&2; exit 2; }
command -v curl >/dev/null 2>&1 || { echo "缺少 curl" >&2; exit 2; }

valid_ipv4() { printf '%s' "$1" | grep -Eq '^([0-9]{1,3}\.){3}[0-9]{1,3}$'; }

if [ -z "$NEW_IP" ]; then
  _cand="$(curl -fsS --max-time 3 -H 'Metadata: true' http://100.100.100.200/latest/meta-data/eipv4 2>/dev/null | tr -d '[:space:]' || true)"
  if valid_ipv4 "$_cand"; then NEW_IP="$_cand"; fi
fi
if [ -z "$NEW_IP" ]; then
  for _svc in "https://api.ipify.org" "https://ifconfig.me/ip" "https://ipinfo.io/ip" "https://icanhazip.com"; do
    _cand="$(curl -fsS --max-time 6 "$_svc" 2>/dev/null | tr -d '[:space:]' || true)"
    if valid_ipv4 "$_cand"; then NEW_IP="$_cand"; break; fi
  done
fi
if ! valid_ipv4 "$NEW_IP"; then
  echo "无法自动探测新公网 IP，请用 --new-ip <新IP> 指定" >&2; exit 2
fi
if [ "$NEW_IP" = "$OLD_IP" ]; then
  echo "新 IP 与旧 IP 相同（$NEW_IP），无需切换 DNS"; exit 0
fi
echo "Cloudflare DNS 切换：$ZONE 中指向 $OLD_IP 的 A 记录 → $NEW_IP$([ "$DRY_RUN" = 1 ] && echo '（dry-run，不修改）')"

exec python3 - "$TOKEN" "$ZONE" "$OLD_IP" "$NEW_IP" "$DRY_RUN" <<'PY'
import sys, json, urllib.request, urllib.error

token, zone, old, new, dry = sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4], sys.argv[5] == "1"
API = "https://api.cloudflare.com/client/v4"

def call(method, path, body=None):
    req = urllib.request.Request(API + path, method=method,
        data=(json.dumps(body).encode() if body is not None else None),
        headers={"Authorization": "Bearer " + token, "Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            return json.loads(r.read())
    except urllib.error.HTTPError as e:
        print("Cloudflare API 错误", e.code, e.read().decode()[:300]); sys.exit(1)
    except Exception as e:
        print("Cloudflare API 请求失败:", e); sys.exit(1)

z = call("GET", "/zones?name=" + zone)
if not z.get("success") or not z.get("result"):
    print("找不到 zone:", zone, "(检查 token 权限 Zone:Read / zone 名字)"); sys.exit(1)
zid = z["result"][0]["id"]
print("zone:", zone, zid)

records, page = [], 1
while True:
    res = call("GET", f"/zones/{zid}/dns_records?type=A&per_page=100&page={page}")
    if not res.get("success"):
        print("读取 DNS 记录失败"); sys.exit(1)
    records += res["result"]
    if len(res["result"]) < 100:
        break
    page += 1

hits = [r for r in records if r["content"] == old]
print(f"A 记录共 {len(records)} 条，指向旧 IP {old} 的 {len(hits)} 条：")
for r in hits:
    print("   ", r["name"], "->", new, "(proxied=%s)" % r.get("proxied"))
if not hits:
    print("没有需要修改的记录"); sys.exit(0)
if dry:
    print("dry-run：未做任何修改"); sys.exit(0)

fail = 0
for r in hits:
    res = call("PATCH", f"/zones/{zid}/dns_records/{r['id']}", {
        "type": "A", "name": r["name"], "content": new, "ttl": r.get("ttl", 1),
        "proxied": r.get("proxied", False)})
    ok = bool(res.get("success")) and res.get("result", {}).get("content") == new
    print(("OK   " if ok else "FAIL ") + r["name"] + " -> " + new)
    fail += 0 if ok else 1

again = call("GET", f"/zones/{zid}/dns_records?type=A&per_page=100")
left = [r["name"] for r in again.get("result", []) if r["content"] == old]
print("剩余指向旧 IP 的记录:", ", ".join(left) if left else "无")
sys.exit(1 if (fail or left) else 0)
PY
