#!/usr/bin/env bash
# 岚桥 LANQIAO · 服务器端安装脚本（Ubuntu/Debian，root 运行）
#
# 用法：
#   sudo bash deploy/install.sh [--dir <发布包目录>] [--public-host <公网IP>] [--panel-url <URL>]
#        [--subdomain-host <域名>] [--frps-url <frp下载地址>] [--take-over-7000] [--skip-port-check]
#        [--yes] [--no-start] [--no-ufw] [--dry-run]
#
# 发布包目录（默认 = 本脚本所在 deploy/ 的上一级）需包含：
#   bin/lanqiao          控制面（必须）
#   web/                 前端静态文件（必须）
#   bin/frps             frps v0.72.1（可选；缺失时复用已安装版本或从 --frps-url 下载）
#   bin/frpc-lanqiao     可选，仅用于服务器本机接入示例
#   deploy/              本目录（脚本、systemd 单元、模板）
#
# 行为：
#   1. preflight：systemd / amd64 / 端口占用（7000、17500、18080、8088）/ 旧 frp 服务快照
#   2. 备份已有 /opt/lanqiao、/etc/lanqiao 到 /opt/lanqiao-backups/<时间戳>/（0700）
#   3. 安装二进制与前端、创建系统用户、生成密钥（已存在则保留，幂等）
#   4. 写 /etc/lanqiao/frps.toml、/etc/lanqiao/lanqiao.env（0600），安装 systemd 单元并启动
#   5. 健康检查 http://127.0.0.1:8088/api/health 与 frps Admin API
#   --dry-run 只做 1 并打印将执行的步骤，不改动系统。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=common.sh
. "$SCRIPT_DIR/common.sh"

RELEASE_DIR="$(cd "$SCRIPT_DIR/.." 2>/dev/null && pwd)"
PUBLIC_HOST="$LQ_DEFAULT_PUBLIC_HOST"
PANEL_URL=""
SUBDOMAIN_HOST="$LQ_DEFAULT_DOMAIN"
SUBDOMAIN_HOST_EXPLICIT=0
FRPS_URL="${FRPS_URL:-https://github.com/fatedier/frp/releases/download/v0.72.1/frp_0.72.1_linux_amd64.tar.gz}"
FRPS_MIRROR="${FRPS_MIRROR:-https://ghfast.top/https://github.com/fatedier/frp/releases/download/v0.72.1/frp_0.72.1_linux_amd64.tar.gz}"
TAKE_OVER_7000=0
SKIP_PORT_CHECK=0
NO_START=0
NO_UFW=0
ASSUME_YES="${ASSUME_YES:-0}"

usage() { sed -n '2,24p' "$0" | sed 's/^# \{0,1\}//'; exit "${1:-0}"; }
while [ $# -gt 0 ]; do
  case "$1" in
    --dir)            RELEASE_DIR="$(cd "$2" && pwd)"; shift 2 ;;
    --public-host)    PUBLIC_HOST="$2"; shift 2 ;;
    --panel-url)      PANEL_URL="$2"; shift 2 ;;
    --subdomain-host) SUBDOMAIN_HOST="$2"; SUBDOMAIN_HOST_EXPLICIT=1; shift 2 ;;
    --frps-url)       FRPS_URL="$2"; shift 2 ;;
    --take-over-7000) TAKE_OVER_7000=1; shift ;;
    --skip-port-check) SKIP_PORT_CHECK=1; shift ;;
    --yes|-y)         ASSUME_YES=1; shift ;;
    --no-start)       NO_START=1; shift ;;
    --no-ufw)         NO_UFW=1; shift ;;
    --dry-run)        DRY_RUN=1; shift ;;
    -h|--help)        usage 0 ;;
    *) die "未知参数：$1（--help 查看用法）" ;;
  esac
done

require_root
require_systemd
require_amd64
require_cmd systemctl ss tar sed install

BK="$LQ_BACKUPS/$(date +%Y%m%d-%H%M%S)"
ENV_FILE="$LQ_ETC/lanqiao.env"
SECRETS="$LQ_ETC/secrets.env"
FRPS_TOML="$LQ_ETC/frps.toml"

# ---- 公网地址：未传 --public-host 时，先沿用已有配置，再自动探测 ----
# 云服务器（尤其阿里云弹性公网 IP / 固定公网 IP）多为 NAT 映射：网卡上只有私网 IP，
# 只能从云元数据或外部回显拿到公网 IP。
valid_ipv4()   { printf '%s' "$1" | grep -Eq '^([0-9]{1,3}\.){3}[0-9]{1,3}$'; }
is_private_ip() { printf '%s' "$1" | grep -Eq '^(10\.|127\.|192\.168\.|169\.254\.|172\.(1[6-9]|2[0-9]|3[01])\.)'; }

if [ -z "$PUBLIC_HOST" ]; then
  PUBLIC_HOST="$(env_get "$ENV_FILE" LQ_PUBLIC_HOST 2>/dev/null || true)"
fi
if [ -z "$PUBLIC_HOST" ]; then
  # 1) 阿里云元数据 eipv4：弹性公网 IP（NAT 场景最可靠，不依赖外网连通）
  _cand="$(curl -fsS --max-time 3 -H 'Metadata: true' http://100.100.100.200/latest/meta-data/eipv4 2>/dev/null | tr -d '[:space:]' || true)"
  if valid_ipv4 "$_cand"; then PUBLIC_HOST="$_cand"; info "从阿里云元数据读取到弹性公网 IP：$PUBLIC_HOST"; fi
fi
if [ -z "$PUBLIC_HOST" ]; then
  # 2) 外部回显服务（其它云/机房）
  for _ip_svc in "https://api.ipify.org" "https://ifconfig.me/ip" "https://ipinfo.io/ip" "https://icanhazip.com"; do
    _cand="$(curl -fsS --max-time 6 "$_ip_svc" 2>/dev/null | tr -d '[:space:]' || true)"
    if valid_ipv4 "$_cand"; then PUBLIC_HOST="$_cand"; break; fi
  done
fi
if [ -z "$PUBLIC_HOST" ]; then
  # 3) 网卡地址兜底（仅公网 IP 直绑网卡的机房有效；NAT/EIP 场景会拿到私网 IP，下面会拦截）
  _cand="$(hostname -I 2>/dev/null | awk '{print $1}')"
  if valid_ipv4 "$_cand"; then PUBLIC_HOST="$_cand"; fi
fi
if [ -n "$PUBLIC_HOST" ] && is_private_ip "$PUBLIC_HOST"; then
  warn "探测到的是内网地址 $PUBLIC_HOST —— 该服务器可能使用弹性公网 IP（EIP）/ NAT 映射，网卡上只有私网 IP。"
  if [ -r /dev/tty ] && [ "${ASSUME_YES:-0}" != 1 ]; then
    read -r -p "请输入公网 IP / 弹性公网 IP（EIP）: " _pub < /dev/tty || true
    if valid_ipv4 "$_pub" && ! is_private_ip "$_pub"; then PUBLIC_HOST="$_pub"; fi
  fi
fi
if [ -n "$PUBLIC_HOST" ] && is_private_ip "$PUBLIC_HOST"; then
  die "无法自动确定公网地址。请加 --public-host <公网IP或域名> 重新运行（阿里云 EIP 可在控制台「弹性公网 IP」查看，或 curl http://100.100.100.200/latest/meta-data/eipv4 查询）"
fi
[ -n "$PUBLIC_HOST" ] || die "无法自动探测公网 IP，请加 --public-host <公网IP或域名> 重新运行"
info "公网地址：$PUBLIC_HOST"

STEP_PLAN=()
plan() { STEP_PLAN+=("$*"); }

# 发布包可能是在 Windows 上打的（tar 里没有执行位）：统一补上，否则 preflight 的 -x 检查会失败
chmod +x "$RELEASE_DIR/bin/"* "$RELEASE_DIR/deploy/"*.sh 2>/dev/null || true


# =====================================================================
step "Preflight · 发布包"
[ -d "$RELEASE_DIR" ] || die "发布包目录不存在：$RELEASE_DIR"
[ -x "$RELEASE_DIR/bin/lanqiao" ] || die "缺少控制面二进制：$RELEASE_DIR/bin/lanqiao（先用 scripts/build.sh 构建）"
[ -d "$RELEASE_DIR/web" ] || warn "缺少前端目录 $RELEASE_DIR/web，控制面将无法提供页面"
if [ -f "$RELEASE_DIR/bin/lanqiao" ]; then
  if ! file "$RELEASE_DIR/bin/lanqiao" 2>/dev/null | grep -qE 'ELF 64-bit.*x86-64'; then
    warn "bin/lanqiao 不是 linux/amd64 ELF（若 file 不可用可忽略）"
  fi
fi
FRPS_SRC=""
if [ -x "$RELEASE_DIR/bin/frps" ]; then
  FRPS_SRC="$RELEASE_DIR/bin/frps"
elif [ -x "$LQ_ROOT/bin/frps" ]; then
  FRPS_SRC="$LQ_ROOT/bin/frps"
  info "发布包未带 frps，复用已安装的 $FRPS_SRC"
else
  plan "下载 frps v$FRPS_VERSION：$FRPS_URL（失败回退镜像 $FRPS_MIRROR）"
  FRPS_SRC="download"
fi
if [ "$FRPS_SRC" != "download" ]; then
  fv="$("$FRPS_SRC" --version 2>/dev/null || echo unknown)"
  case "$fv" in
    *"$FRPS_VERSION") info "frps 版本：$fv" ;;
    *) warn "frps 版本 $fv 与锁定版本 v$FRPS_VERSION 不一致（以实际二进制为准）" ;;
  esac
fi
info "发布包目录：$RELEASE_DIR"

# =====================================================================
step "Preflight · 系统"
. /etc/os-release 2>/dev/null && info "系统：${PRETTY_NAME:-unknown}"
info "内核：$(uname -r)  内存：$(awk '/MemTotal/{printf "%dMB",$2/1024}' /proc/meminfo)  CPU：$(nproc) 核"
command -v curl >/dev/null 2>&1 || warn "缺少 curl（健康检查将回退到 /dev/tcp，建议 apt install curl）"
if [ -f /selinux/enforce ] || command -v getenforce >/dev/null 2>&1; then
  se="$(getenforce 2>/dev/null || echo n/a)"; [ "$se" = "Enforcing" ] && warn "SELinux 处于 Enforcing，端口/文件权限问题请见 docs/DEPLOY.md「SELinux」"
fi
if command -v ufw >/dev/null 2>&1; then
  ufw_state="$(ufw status 2>/dev/null | head -n1)"
  info "UFW：$ufw_state"
  case "$ufw_state" in
    *active*) [ "$NO_UFW" = 1 ] && warn "--no-ufw：不会自动放行 7000/8088/20000-29999，请手工放行" || plan "UFW 规则：allow 7000/tcp, 8088/tcp, 20000:29999/tcp+udp；deny 18080/tcp" ;;
  esac
else
  info "UFW：未安装"
fi

# ---- 端口占用 ----
step "Preflight · 端口占用"
PORTS_BEFORE="$(ss -ltnup 2>/dev/null | grep -E ':(7000|8088|17500|18080|9000|9001)\b' || true)"
CONFLICT=0
OLD_UNIT_ON_7000=""
if [ "$SKIP_PORT_CHECK" = 1 ]; then
  warn "已跳过端口检查（--skip-port-check）"
else
  for p in 7000 17500 18080 8088; do
    lines="$(listen_info "$p" tcp)"
    [ -z "$lines" ] && { info "端口 $p：空闲"; continue; }
    while IFS='|' read -r _port _proto pid comm unit; do
      [ -n "$pid" ] || continue
      if is_own_unit "$unit"; then
        info "端口 $p：由本平台 $unit 占用（重装/升级场景，正常）"
      elif [ "$p" = 7000 ] && { [ "$unit" = "frps.service" ] || [ "$unit" = "frps-web.service" ]; } && systemctl is-active --quiet frps.service 2>/dev/null; then
        # 旧 FRP-Panel 的自愈守护会拉起旧 frps；这是唯一可以自动接管的旧服务。
        CONFLICT=1; OLD_UNIT_ON_7000="$unit"
        warn "端口 7000：被旧 FRP-Panel 的 frps 占用，systemd 单元：${unit}（可用 --take-over-7000 接管）"
      elif [ "$p" = 7000 ]; then
        CONFLICT=1; OLD_UNIT_ON_7000="$unit"
        warn "端口 7000：被 pid=$pid ($comm) 占用，systemd 单元：${unit:-(非 systemd 进程)}"
      else
        CONFLICT=1
        warn "端口 $p：被 pid=$pid ($comm) 占用，systemd 单元：${unit:-(非 systemd 进程)}"
      fi
    done <<< "$lines"
  done
fi

if [ "$CONFLICT" = 1 ]; then
  cat <<EOF

${C_YLW}检测到端口冲突。处理选项：${C_OFF}
  7000（frpc 控制端口）
    A. 旧 FRP-Panel 的 frps 由 systemd 管理时，可加 --take-over-7000：安装脚本会 stop+disable 该旧单元，
       并记录到 rollback.env，执行 rollback.sh 时恢复。
    B. 不想停旧服务：中止本次安装，先在旧面板把客户端迁到新平台或等旧服务退役。
    C. 旧服务不是 systemd 管理（docker/手工进程）：本脚本不会处理，请手工停止后重跑。
  8088 / 17500 / 18080
    请释放端口后重跑；8088 冲突可在安装后修改 /etc/lanqiao/lanqiao.env 的 LQ_ADDR 换端口。
  旧面板 9000/9001（FRP-Panel master）默认保留不动；本平台与其并行运行。
EOF
  if [ -n "$OLD_UNIT_ON_7000" ] && [ "$TAKE_OVER_7000" = 1 ]; then
    case "$OLD_UNIT_ON_7000" in
      -|docker.service|containerd.service)
        die "7000 由非 systemd 托管的进程占用，拒绝自动处理；请手工停止后重跑" ;;
      *)
        info "将接管 7000：stop + disable 旧单元 $OLD_UNIT_ON_7000（rollback.sh 可恢复）"
        plan "接管 7000：systemctl stop+disable $OLD_UNIT_ON_7000（记录到 rollback.env）" ;;
    esac
  else
    die "端口冲突未解决（见上方选项）。确认后加 --take-over-7000 重跑。"
  fi
fi

# ---- 旧 frp 服务快照（只读，不改动）----
step "Preflight · 旧 FRP 服务快照（不改动）"
OLD_SERVICES=""
while read -r name active enabled; do
  [ -n "$name" ] || continue
  OLD_SERVICES+="$name:$active:$enabled "
  info "  $name  active=$active enabled=$enabled"
done < <(systemctl list-unit-files --type=service --no-legend 2>/dev/null \
          | awk '{print $1}' | grep -iE '^(frp|frpp|frps|frpc|frp-panel)' \
          | while read -r u; do
              printf '%s %s %s\n' "$u" "$(systemctl is-active "$u" 2>/dev/null || true)" "$(systemctl is-enabled "$u" 2>/dev/null || true)"
            done)
# 运行中但未 enable 的同名服务（含 docker 形式）也记一笔
RUNNING_FRP="$(ps -eo pid,comm,args 2>/dev/null | grep -iE 'frp[s]?( |$)|frp-panel' | grep -v grep || true)"
[ -n "$RUNNING_FRP" ] && info "运行中的 frp 进程：$(echo "$RUNNING_FRP" | awk '{print $1":"$2}' | tr '\n' ' ')"
[ -z "$OLD_SERVICES" ] && info "  未发现 frp 相关 systemd 单元（旧 FRP-Panel 可能以其他方式运行）"

# =====================================================================
# 计划汇总（dry-run 在此结束）
plan "备份已有 $LQ_ROOT / $LQ_ETC → $BK/（0700，含 rollback.env）"
plan "创建系统用户 $LQ_USER（/usr/sbin/nologin）"
plan "安装 $RELEASE_DIR/bin/* → $LQ_ROOT/bin（0755 root），web/ → $LQ_ROOT/web，deploy/ → $LQ_ROOT/deploy"
plan "密钥：$SECRETS（0600 root；已存在则保留）"
plan "渲染 $FRPS_TOML（root:$LQ_USER 0640）→ frps verify"
plan "写入 $ENV_FILE（0600 root）：LQ_ADDR=0.0.0.0:8088（已存在则沿用）LQ_PUBLIC_HOST=$PUBLIC_HOST ..."
plan "安装 systemd 单元 $LQ_SERVICE / $LQ_FRPS_SERVICE，daemon-reload，enable + restart"
plan "健康检查 http://127.0.0.1:8088/api/health、frps Admin API 127.0.0.1:17500"
if [ "$DRY_RUN" = 1 ]; then
  step "Dry-run · 将执行的步骤"
  for i in "${!STEP_PLAN[@]}"; do printf '  %2d. %s\n' "$((i+1))" "${STEP_PLAN[$i]}"; done
  cat <<EOF

${C_DIM}dry-run 未改动系统。旧服务/端口信息已在上文。确认无误后去掉 --dry-run 正式执行。${C_OFF}
EOF
  exit 0
fi
[ "$NO_START" = 1 ] && warn "--no-start：只安装文件，不启动服务"

# =====================================================================
step "备份 → $BK"
install -d -m 0700 "$LQ_BACKUPS"
install -d -m 0700 "$BK"
PREV_INSTALL=0
if [ -d "$LQ_ROOT" ]; then
  PREV_INSTALL=1
  tar -czf "$BK/opt-lanqiao.tgz" -C / opt/lanqiao 2>/dev/null || warn "备份 /opt/lanqiao 部分失败（继续）"
  chmod 0600 "$BK/opt-lanqiao.tgz" 2>/dev/null || true
fi
if [ -d "$LQ_ETC" ]; then
  PREV_INSTALL=1
  tar -czf "$BK/etc-lanqiao.tgz" -C / etc/lanqiao 2>/dev/null || warn "备份 /etc/lanqiao 失败（继续）"
  chmod 0600 "$BK/etc-lanqiao.tgz" 2>/dev/null || true
fi
PREV_ADDR="$(env_get "$ENV_FILE" LQ_ADDR || true)"
PREV_PANEL_URL="$(env_get "$ENV_FILE" LQ_PANEL_URL || true)"
STOPPED_OLD=""
if [ -n "$OLD_UNIT_ON_7000" ] && [ "$TAKE_OVER_7000" = 1 ]; then
  was_active="$(systemctl is-active "$OLD_UNIT_ON_7000" 2>/dev/null || true)"
  was_enabled="$(systemctl is-enabled "$OLD_UNIT_ON_7000" 2>/dev/null || true)"
  systemctl stop "$OLD_UNIT_ON_7000"
  systemctl disable "$OLD_UNIT_ON_7000" >/dev/null 2>&1 || true
  STOPPED_OLD="$OLD_UNIT_ON_7000:$was_active:$was_enabled"
  info "已停止并禁用 $OLD_UNIT_ON_7000"
  sleep 1
  if [ -n "$(listen_info 7000 tcp)" ]; then
    systemctl start "$OLD_UNIT_ON_7000" 2>/dev/null || true
    die "停止旧单元后 7000 仍被占用（可能是子进程），已恢复旧服务；请手工检查"
  fi
fi
{
  echo "# rollback.env · 由 install.sh 生成，供 rollback.sh 使用（含时间戳，无密钥）"
  echo "TS=$(date -Is)"
  echo "PREV_INSTALL=$PREV_INSTALL"
  echo "PREV_ADDR=${PREV_ADDR:-}"
  echo "PREV_PANEL_URL=${PREV_PANEL_URL:-}"
  echo "OLD_SERVICES=\"$OLD_SERVICES\""
  echo "STOPPED_OLD=\"$STOPPED_OLD\""
  echo "RELEASE_DIR=$RELEASE_DIR"
  echo "PORTS_BEFORE_B64=$(printf '%s' "$PORTS_BEFORE" | base64 -w0)"
} > "$BK/rollback.env"
chmod 0600 "$BK/rollback.env"
info "备份与回退信息已写入 $BK"

# =====================================================================
step "创建用户与目录"
if ! id "$LQ_USER" >/dev/null 2>&1; then
  useradd --system --home-dir "$LQ_ROOT" --no-create-home --shell /usr/sbin/nologin "$LQ_USER" 2>/dev/null \
    || useradd --system --home-dir "$LQ_ROOT" --no-create-home --shell /sbin/nologin "$LQ_USER"
  info "已创建系统用户 $LQ_USER"
else
  info "用户 $LQ_USER 已存在"
fi
install -d -m 0755 -o root -g root "$LQ_ROOT" "$LQ_ROOT/bin"
install -d -m 0755 -o root -g root "$LQ_ROOT/deploy"
install -d -m 0700 -o "$LQ_USER" -g "$LQ_USER" "$LQ_ROOT/data"
[ -d "$LQ_ETC" ] || install -d -m 0750 -o root -g "$LQ_USER" "$LQ_ETC"
chown root:"$LQ_USER" "$LQ_ETC"; chmod 0750 "$LQ_ETC"

step "安装文件"
# 原子替换 web/（避免残留旧文件）
rm -rf "$LQ_ROOT/web.new" && cp -a "$RELEASE_DIR/web" "$LQ_ROOT/web.new"
rm -rf "$LQ_ROOT/web" && mv "$LQ_ROOT/web.new" "$LQ_ROOT/web"
chown -R root:root "$LQ_ROOT/web"
# frps：下载或拷贝
if [ "$FRPS_SRC" = "download" ]; then
  TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
  ok=0
  for url in "$FRPS_URL" "$FRPS_MIRROR"; do
    info "下载 $url"
    if curl -fL --retry 2 --connect-timeout 20 --max-time 600 -o "$TMP/frp.tgz" "$url"; then ok=1; break; fi
    warn "下载失败，尝试下一个地址"
  done
  [ "$ok" = 1 ] || die "frps 下载失败：请手工下载 frp_0.72.1_linux_amd64.tar.gz，解出 frps 放到 $RELEASE_DIR/bin/frps 后重跑"
  [ -n "${FRPS_SHA256:-}" ] && { echo "$FRPS_SHA256  $TMP/frp.tgz" | sha256sum -c - || die "frps 包 sha256 校验失败"; }
  tar -xzf "$TMP/frp.tgz" -C "$TMP"
  SRC="$(find "$TMP" -type f -name frps | head -n1)"; [ -n "$SRC" ] || die "压缩包内未找到 frps"
  install -m 0755 -o root -g root "$SRC" "$LQ_ROOT/bin/frps"
  SRC="$(find "$TMP" -type f -name frpc | head -n1)"
  [ -n "$SRC" ] && install -m 0755 -o root -g root "$SRC" "$LQ_ROOT/bin/frpc-lanqiao"
else
  [ "$FRPS_SRC" = "$LQ_ROOT/bin/frps" ] || install -m 0755 -o root -g root "$FRPS_SRC" "$LQ_ROOT/bin/frps"
  [ -x "$RELEASE_DIR/bin/frpc-lanqiao" ] && install -m 0755 -o root -g root "$RELEASE_DIR/bin/frpc-lanqiao" "$LQ_ROOT/bin/frpc-lanqiao"
fi
install -m 0755 -o root -g root "$RELEASE_DIR/bin/lanqiao" "$LQ_ROOT/bin/lanqiao"
for f in install.sh rollback.sh upgrade.sh uninstall.sh setup-https.sh migrate-import.sh migrate-dns.sh common.sh frps.toml.tmpl lanqiao.service lanqiao-frps.service Caddyfile.tmpl; do
  [ -f "$SCRIPT_DIR/$f" ] && install -m 0644 -o root -g root "$SCRIPT_DIR/$f" "$LQ_ROOT/deploy/$f"
done
chmod 0755 "$LQ_ROOT"/deploy/*.sh
"$LQ_ROOT/bin/lanqiao" -h >/dev/null 2>&1 || true
info "已安装：$(ls "$LQ_ROOT/bin" | tr '\n' ' ')"

step "生成密钥与配置"
# ---- secrets.env（幂等：已存在则保留）----
if [ ! -f "$SECRETS" ]; then
  umask 077
  cat > "$SECRETS" <<EOF
# 岚桥 LANQIAO · 密钥（root 0600）。frps.toml / lanqiao.env 由本文件渲染；轮换后需重跑 install.sh 并重启服务。
FRPS_TOKEN=$(rand_hex 24)
FRPS_ADMIN_USER=lqadmin
FRPS_ADMIN_PASSWORD=$(rand_hex 16)
EOF
  umask 022
  info "已生成新密钥：$SECRETS"
else
  info "复用已有密钥：$SECRETS"
fi
chown root:root "$SECRETS"; chmod 0600 "$SECRETS"
FRPS_TOKEN="$(env_get "$SECRETS" FRPS_TOKEN)"
FRPS_ADMIN_USER="$(env_get "$SECRETS" FRPS_ADMIN_USER || echo lqadmin)"
FRPS_ADMIN_PASSWORD="$(env_get "$SECRETS" FRPS_ADMIN_PASSWORD)"
[ -n "$FRPS_TOKEN" ] && [ -n "$FRPS_ADMIN_PASSWORD" ] || die "$SECRETS 缺少 FRPS_TOKEN / FRPS_ADMIN_PASSWORD"
# 仅 hex 字符，sed 无需转义
case "$FRPS_TOKEN$FRPS_ADMIN_PASSWORD$FRPS_ADMIN_USER" in *[!a-zA-Z0-9_-]*) die "密钥含特殊字符，模板渲染拒绝（请用 hex）";; esac

# ---- frps.toml ----
# 升级/重装时保留已经切换过的平台域名（例如启用 HTTPS 后改成 example.com），
# 否则会退回 LQ_DEFAULT_DOMAIN，导致已注册的子映射域名全部 404。
if [ "$SUBDOMAIN_HOST_EXPLICIT" = 0 ]; then
  existing_domain="$(env_get "$ENV_FILE" LQ_DOMAIN || true)"
  [ -n "$existing_domain" ] && SUBDOMAIN_HOST="$existing_domain"
fi
sed -e "s|__FRPS_TOKEN__|$FRPS_TOKEN|g" -e "s|__FRPS_ADMIN_USER__|$FRPS_ADMIN_USER|g" \
    -e "s|__FRPS_ADMIN_PASSWORD__|$FRPS_ADMIN_PASSWORD|g" -e "s|__SUBDOMAIN_HOST__|$SUBDOMAIN_HOST|g" \
    "$SCRIPT_DIR/frps.toml.tmpl" > "$FRPS_TOML.new"
chown root:"$LQ_USER" "$FRPS_TOML.new"; chmod 0640 "$FRPS_TOML.new"
"$LQ_ROOT/bin/frps" verify -c "$FRPS_TOML.new" || { rm -f "$FRPS_TOML.new"; die "frps 配置校验失败"; }
mv -f "$FRPS_TOML.new" "$FRPS_TOML"
info "已写入 $FRPS_TOML（frps verify 通过）"

# ---- lanqiao.env（保留既有 LQ_* 值；首次生成管理员密码）----
umask 077
ADMIN_PW="$(env_get "$ENV_FILE" LQ_ADMIN_PASSWORD || true)"
[ -n "$ADMIN_PW" ] || ADMIN_PW="$(rand_hex 16)"
CUR_ADDR="$(env_get "$ENV_FILE" LQ_ADDR || true)"
[ -n "$CUR_ADDR" ] || CUR_ADDR="${LQ_ADDR:-0.0.0.0:8088}"
CUR_PANEL_URL="${PANEL_URL:-$(env_get "$ENV_FILE" LQ_PANEL_URL || true)}"
[ -n "$CUR_PANEL_URL" ] || CUR_PANEL_URL="http://$PUBLIC_HOST:${CUR_ADDR##*:}"
CUR_DOMAIN="$(env_get "$ENV_FILE" LQ_DOMAIN || true)"; [ -n "$CUR_DOMAIN" ] || CUR_DOMAIN="$SUBDOMAIN_HOST"
CUR_READY="$(env_get "$ENV_FILE" LQ_DOMAIN_READY || true)"; [ -n "$CUR_READY" ] || CUR_READY=false
CUR_DL="$(env_get "$ENV_FILE" LQ_CLIENT_DOWNLOAD_URL || true)"
CUR_PLAY_URL="$(env_get "$ENV_FILE" LQ_PLAY_ADMIN_URL || true)"
CUR_PLAY_PW="$(env_get "$ENV_FILE" LQ_PLAY_ADMIN_PASSWORD || true)"
if [ -f "$ENV_FILE" ]; then cp -a "$ENV_FILE" "$BK/lanqiao.env.prev"; chmod 0600 "$BK/lanqiao.env.prev"; fi
{
  echo "# 岚桥 LANQIAO · 控制面环境变量（systemd EnvironmentFile，root 0600）"
  echo "# 修改后：systemctl restart lanqiao"
  echo "LQ_ADDR=$CUR_ADDR"
  echo "LQ_DATA_DIR=$LQ_ROOT/data"
  echo "LQ_WEB_DIR=$LQ_ROOT/web"
  echo "LQ_PUBLIC_HOST=$PUBLIC_HOST"
  echo "LQ_PANEL_URL=$CUR_PANEL_URL"
  echo "LQ_DOMAIN=$CUR_DOMAIN"
  echo "LQ_DOMAIN_READY=$CUR_READY"
  echo "LQ_FRPS_API_URL=http://127.0.0.1:$PORT_FRPS_ADMIN"
  echo "LQ_FRPS_API_USER=$FRPS_ADMIN_USER"
  echo "LQ_FRPS_API_PASSWORD=$FRPS_ADMIN_PASSWORD"
  echo "LQ_FRPS_TOKEN=$FRPS_TOKEN"
  # 仅首次建库时生效（后端已有 admin 时忽略），之后可用于找回初始密码
  echo "LQ_ADMIN_PASSWORD=$ADMIN_PW"
  echo "LQ_CLIENT_DOWNLOAD_URL=$CUR_DL"
  echo "LQ_PLAY_ADMIN_URL=${CUR_PLAY_URL:-http://127.0.0.1:18090}"
  echo "LQ_PLAY_ADMIN_PASSWORD=$CUR_PLAY_PW"
} > "$ENV_FILE.new"
chown root:root "$ENV_FILE.new"; chmod 0600 "$ENV_FILE.new"
mv -f "$ENV_FILE.new" "$ENV_FILE"
umask 022
info "已写入 $ENV_FILE（0600）"

# =====================================================================
step "安装 systemd 单元并启动"
install -m 0644 -o root -g root "$SCRIPT_DIR/lanqiao.service"      /etc/systemd/system/"$LQ_SERVICE".service
install -m 0644 -o root -g root "$SCRIPT_DIR/lanqiao-frps.service" /etc/systemd/system/"$LQ_FRPS_SERVICE".service
systemctl daemon-reload
systemctl enable "$LQ_FRPS_SERVICE" "$LQ_SERVICE" >/dev/null 2>&1 || true
if [ "$NO_START" = 1 ]; then
  warn "按 --no-start 未启动服务。稍后：systemctl restart lanqiao-frps && systemctl restart lanqiao"
  exit 0
fi
systemctl restart "$LQ_FRPS_SERVICE"
sleep 1
systemctl restart "$LQ_SERVICE"

# ---- UFW（仅当已启用）----
if command -v ufw >/dev/null 2>&1 && ufw status 2>/dev/null | head -n1 | grep -qi active && [ "$NO_UFW" = 0 ]; then
  info "UFW 已启用，补充规则（幂等）"
  for r in "allow 7000/tcp" "allow 8088/tcp" "allow 20000:29999/tcp" "allow 20000:29999/udp" "deny 18080/tcp"; do
    ufw $r >/dev/null 2>&1 || warn "ufw $r 失败，请手工执行"
  done
fi

# =====================================================================
step "健康检查"
if ! wait_health "http://127.0.0.1:8088/api/health" 30; then
  warn "控制面健康检查失败（127.0.0.1:8088）"
  print_troubleshoot
  [ "$PREV_INSTALL" = 1 ] && warn "上一版本已备份于 $BK；回退：bash $LQ_ROOT/deploy/rollback.sh --backup $BK --restore-previous"
  exit 1
fi
info "控制面：GET /api/health OK"
if [ -z "$(listen_info 7000 tcp)" ]; then
  warn "frps 未监听 7000"; journalctl -u "$LQ_FRPS_SERVICE" -n 30 --no-pager; print_troubleshoot; exit 1
fi
FRPS_OK=0
if command -v curl >/dev/null 2>&1; then
  curl -fsS -m 5 -u "$FRPS_ADMIN_USER:$FRPS_ADMIN_PASSWORD" "http://127.0.0.1:$PORT_FRPS_ADMIN/api/serverinfo" >/dev/null 2>&1 && FRPS_OK=1
fi
[ "$FRPS_OK" = 1 ] && info "frps：7000 监听，Admin API 鉴权 OK（$(ss -ltn | grep -c ':17500 ' )）" \
[ "$FRPS_OK" = 1 ] && info "frps：7000 监听，Admin API 127.0.0.1:$PORT_FRPS_ADMIN 鉴权 OK" \
  || warn "frps Admin API 验证未通过（无 curl 或鉴权失败），请检查 journalctl -u $LQ_FRPS_SERVICE"

# =====================================================================
step "安装完成"
cat <<EOF

${C_GRN}面板地址${C_OFF}  $CUR_PANEL_URL
${C_GRN}初始管理员密码${C_OFF}（只显示位置，不打印明文）：
      grep '^LQ_ADMIN_PASSWORD=' $ENV_FILE | cut -d= -f2-
      若未设置该变量，后端生成并写入 $LQ_ROOT/data/initial-admin.txt
${C_GRN}密钥位置${C_OFF}
      frps token / Admin API：$SECRETS（root 0600）
      frps 配置：$FRPS_TOML（root:$LQ_USER 0640）
${C_GRN}服务${C_OFF}
      systemctl status $LQ_SERVICE $LQ_FRPS_SERVICE
      journalctl -u $LQ_SERVICE -f      journalctl -u $LQ_FRPS_SERVICE -f
${C_GRN}回退${C_OFF}
      bash $LQ_ROOT/deploy/rollback.sh          # 停新服务，恢复被停的旧服务
      bash $LQ_ROOT/deploy/rollback.sh --backup $BK --restore-previous   # 回到安装前版本

${C_YLW}下一步（必须）${C_OFF}
  1. 阿里云安全组放行：TCP 8088（面板）、TCP 7000（frpc 接入）、TCP+UDP 20000-29999（隧道端口）。
     不要放行 18080、17500、9000/9001（旧面板除外，按需）。
  2. 首次登录后修改管理员密码，并删除含明文的 initial-admin.txt（若存在）。
  3. 迁移 home-ubuntu 客户端：在新面板新建节点，按「一键接入」在新平台生成新命令，不复用旧 FRP-Panel 配置。
  4. 域名/HTTPS 阶段：见 docs/DEPLOY.md「阶段二」，执行 bash $LQ_ROOT/deploy/setup-https.sh --email <邮箱> --dry-run 先审。
EOF
