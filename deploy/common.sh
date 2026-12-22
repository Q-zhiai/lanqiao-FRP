#!/usr/bin/env bash
# 岚桥 LANQIAO · 部署脚本公共函数（被 install/rollback/upgrade/uninstall 引入）
# 本文件必须 LF 换行、UTF-8；不要在 Windows 上用 CRLF 保存。
# shellcheck shell=bash

# ---- 常量（可用环境变量覆盖）----
LQ_ROOT="${LQ_ROOT:-/opt/lanqiao}"
LQ_ETC="${LQ_ETC:-/etc/lanqiao}"
LQ_BACKUPS="${LQ_BACKUPS:-/opt/lanqiao-backups}"
LQ_USER="${LQ_USER:-lanqiao}"
LQ_SERVICE="${LQ_SERVICE:-lanqiao}"
LQ_FRPS_SERVICE="${LQ_FRPS_SERVICE:-lanqiao-frps}"
LQ_DEFAULT_PUBLIC_HOST="${LQ_DEFAULT_PUBLIC_HOST:-}"
LQ_DEFAULT_DOMAIN="${LQ_DEFAULT_DOMAIN:-frp.example.com}"
FRPS_VERSION="${FRPS_VERSION:-0.72.1}"

# 端口约定（与 docs/PRODUCT.md 一致）
PORT_API=8088          # 控制面 HTTP（阶段一 0.0.0.0:8088 直连；阶段二由 Caddy 反代）
PORT_FRPS_BIND=7000   # frpc 控制连接
PORT_FRPS_ADMIN=17500 # frps Dashboard / Admin API（仅 127.0.0.1）
PORT_VHOST=18080      # frps vhost HTTP（Caddy 反代目标）
PORT_RANGE="20000-29999"

# ---- 输出 ----
if [ -t 1 ] && [ -z "${NO_COLOR:-}" ]; then
  C_RED=$'\033[31m'; C_GRN=$'\033[32m'; C_YLW=$'\033[33m'; C_DIM=$'\033[2m'; C_OFF=$'\033[0m'
else
  C_RED=''; C_GRN=''; C_YLW=''; C_DIM=''; C_OFF=''
fi
log()  { printf '%s\n' "$*"; }
info() { printf '%s[info]%s %s\n' "$C_GRN" "$C_OFF" "$*"; }
warn() { printf '%s[warn]%s %s\n' "$C_YLW" "$C_OFF" "$*" >&2; }
die()  { printf '%s[error]%s %s\n' "$C_RED" "$C_OFF" "$*" >&2; exit 1; }
step() { printf '\n%s==> %s%s\n' "$C_GRN" "$*" "$C_OFF"; }

# dry-run 下需要 sudo 时仅打印（脚本要求 root 运行，这里只是保护）
DRY_RUN="${DRY_RUN:-0}"
run() {
  if [ "$DRY_RUN" = "1" ]; then
    printf '%s[ dry-run]%s %s\n' "$C_DIM" "$C_OFF" "$*"
  else
    "$@"
  fi
}

# ---- 基础检查 ----
require_root() {
  if [ "$(id -u)" != "0" ]; then
    die "请以 root 运行：sudo bash $0 $*"
  fi
}

require_systemd() {
  if [ ! -d /run/systemd/system ]; then
    die "未检测到 systemd（pid1=$(ps -p 1 -o comm= 2>/dev/null || echo unknown)）。本安装脚本依赖 systemd 管理服务。"
  fi
  command -v systemctl >/dev/null 2>&1 || die "缺少 systemctl"
}

require_amd64() {
  local arch
  arch="$(uname -m)"
  case "$arch" in
    x86_64|amd64) ;;
    *) die "发布包仅提供 linux/amd64，当前架构：$arch" ;;
  esac
}

require_cmd() {
  local c
  for c in "$@"; do
    command -v "$c" >/dev/null 2>&1 || die "缺少命令：$c（apt install -y $c）"
  done
}

# 随机 hex 秘钥（openssl 优先，其次 /dev/urandom）
rand_hex() {
  local bytes="${1:-24}"
  if command -v openssl >/dev/null 2>&1; then
    openssl rand -hex "$bytes"
  else
    head -c "$bytes" /dev/urandom | od -An -tx1 | tr -d ' \n'
  fi
}

# 读取 env 风格文件中的单个 key（不 source，避免执行任意内容）
env_get() {
  local file="$1" key="$2"
  [ -f "$file" ] || return 1
  grep -E "^${key}=" "$file" 2>/dev/null | tail -n1 | cut -d= -f2- | sed -e 's/^"//' -e 's/"$//' -e "s/^'//" -e "s/'$//"
}

# 判断 systemd 单元是否存在 / 状态
unit_exists()   { systemctl cat "$1" >/dev/null 2>&1; }
unit_active()   { [ "$(systemctl is-active "$1" 2>/dev/null)" = "active" ]; }
unit_enabled()  { [ "$(systemctl is-enabled "$1" 2>/dev/null)" = "enabled" ]; }

# 列出监听端口进程："port|proto|pid|process|unit"
listen_info() {
  local port="$1" proto="${2:-tcp}"
  # 无监听进程时 grep 会返回 1；在 set -euo pipefail 下必须临时关掉 pipefail，否则端口检查会中断安装。
  local pids
  pids="$(ss -ltnpH "sport = :${port}" 2>/dev/null | awk '{print $NF}' | grep -oE 'pid=[0-9]+' | cut -d= -f2 | sort -u || true)"
  if [ -z "$pids" ]; then return 0; fi
  local pid comm unit
  while read -r pid; do
    [ -n "$pid" ] || continue
    comm="$(ps -p "$pid" -o comm= 2>/dev/null || echo '?')"
    unit="$(ps -p "$pid" -o unit= 2>/dev/null | tr -d ' ')"
    printf '%s|%s|%s|%s|%s\n' "$port" "$proto" "$pid" "$comm" "${unit:--}"
  done <<< "$pids"
  return 0
}

# 是否是我们自己的服务占用（ps -o unit= 返回 "lanqiao-frps.service"，常量不带后缀）
is_own_unit() {
  local u="${1%.service}"
  case "$u" in
    "$LQ_SERVICE"|"$LQ_FRPS_SERVICE") return 0 ;;
    *) return 1 ;;
  esac
}

# HTTP 探活（curl 优先，回退 /dev/tcp）；成功返回 0
http_ok() {
  local url="$1"
  if command -v curl >/dev/null 2>&1; then
    curl -fsS -m 5 -o /dev/null "$url" 2>/dev/null
  else
    local host port
    host="${url#*://}"; host="${host%%/*}"; host="${host%%:*}"; port="${url#*:}"; port="${port%%/*}"
    (exec 3<>"/dev/tcp/$host/$port" && printf 'GET /api/health HTTP/1.0\r\nHost: %s\r\n\r\n' "$host" >&3 && grep -q '200' <&3) 2>/dev/null
  fi
}

wait_health() {
  local url="$1" tries="${2:-30}" i=0
  while [ "$i" -lt "$tries" ]; do
    if http_ok "$url"; then return 0; fi
    sleep 1; i=$((i+1))
  done
  return 1
}

# 统一打印健康检查失败时的排障命令
print_troubleshoot() {
  cat <<EOF
${C_YLW}排障命令：${C_OFF}
  systemctl status $LQ_SERVICE $LQ_FRPS_SERVICE --no-pager -l
  journalctl -u $LQ_SERVICE -n 80 --no-pager
  journalctl -u $LQ_FRPS_SERVICE -n 80 --no-pager
  ss -ltnp | grep -E ':(7000|8088|17500|18080)\b'
  回退：bash $LQ_ROOT/deploy/rollback.sh
EOF
}

# 最新备份目录（按名字排序，名字以时间戳开头）
latest_backup() {
  ls -1d "$LQ_BACKUPS"/*/ 2>/dev/null | sort | tail -n1 | sed 's:/$::'
}

# 确认；--yes 时自动通过
confirm() {
  local msg="$1"
  if [ "${ASSUME_YES:-0}" = "1" ]; then return 0; fi
  [ -t 0 ] || { warn "非交互终端且未传 --yes，视为拒绝：$msg"; return 1; }
  printf '%s [y/N] ' "$msg"
  local ans
  read -r ans
  case "$ans" in y|Y|yes|YES) return 0 ;; *) return 1 ;; esac
}
