#!/usr/bin/env bash
# 岚桥 LANQIAO · 回退脚本：停用新平台，恢复被接管 7000 端口的旧 frp 服务
#
# 用法：
#   sudo bash /opt/lanqiao/deploy/rollback.sh [--backup <备份目录>] [--restore-previous] [--keep-new] [--yes] [--dry-run]
#
# 行为：
#   1. 读取 /opt/lanqiao-backups/<ts>/rollback.env（默认最新一份）
#   2. systemctl stop + disable lanqiao.service、lanqiao-frps.service（--keep-new 时只 stop，不 disable）
#   3. 恢复安装时被 stop/disable 的旧 frp 单元（按记录的 active/enabled 状态）
#   4. --restore-previous：若安装前已有旧版本岚桥（PREV_INSTALL=1），从 tgz 恢复 /opt/lanqiao、/etc/lanqiao 并启动
#   永远不删除 /opt/lanqiao/data 与备份目录；回退后旧 FRP-Panel（9000/9001）应恢复可用。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=common.sh
. "$SCRIPT_DIR/common.sh"

BK=""
RESTORE_PREVIOUS=0
KEEP_NEW=0
while [ $# -gt 0 ]; do
  case "$1" in
    --backup)          BK="$2"; shift 2 ;;
    --restore-previous) RESTORE_PREVIOUS=1; shift ;;
    --keep-new)        KEEP_NEW=1; shift ;;
    --yes|-y)          ASSUME_YES=1; shift ;;
    --dry-run)         DRY_RUN=1; shift ;;
    -h|--help)         sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) die "未知参数：$1" ;;
  esac
done
require_root
require_systemd
require_cmd systemctl tar

[ -n "$BK" ] || BK="$(latest_backup)"
[ -n "$BK" ] && [ -f "$BK/rollback.env" ] || die "找不到回退记录（/opt/lanqiao-backups/*/rollback.env）。可手工回退：
  systemctl stop lanqiao lanqiao-frps; systemctl disable lanqiao lanqiao-frps
  systemctl start <旧 frp 单元>"
# rollback.env 由 install.sh 生成（root 0600），只含简单 KEY=value
# shellcheck disable=SC1090
. "$BK/rollback.env"
info "使用回退记录：$BK（安装于 ${TS:-unknown}）"
info "安装前已有岚桥：$PREV_INSTALL；被停用的旧服务：${STOPPED_OLD:-无}"
info "旧 frp 服务快照：${OLD_SERVICES:-无}"
if [ -n "${PORTS_BEFORE_B64:-}" ]; then
  info "安装前端口占用："; printf '%s' "$PORTS_BEFORE_B64" | base64 -d | sed 's/^/    /'
fi

if [ "$RESTORE_PREVIOUS" = 1 ] && [ "$PREV_INSTALL" != 1 ]; then
  die "--restore-previous 需要 PREV_INSTALL=1 且备份目录含 tgz（本次安装前没有旧版本）"
fi

# ---- 预览 ----
step "将执行"
echo "  1. systemctl stop $LQ_SERVICE $LQ_FRPS_SERVICE$( [ "$KEEP_NEW" = 0 ] && echo ' + disable' )"
if [ -n "${STOPPED_OLD:-}" ]; then
  OLD_UNIT="${STOPPED_OLD%%:*}"
  old_note=""
  case "$STOPPED_OLD" in *:enabled) old_note="（安装前 enabled，将重新 enable）" ;; esac
  echo "  2. 恢复旧 frp 单元：systemctl start $OLD_UNIT$old_note"
else
  echo "  2. 无被停用的旧 frp 单元，无需恢复"
fi
if [ "$RESTORE_PREVIOUS" = 1 ]; then
  echo "  3. 从 $BK/*.tgz 恢复 /opt/lanqiao 与 /etc/lanqiao，并启动上一版本"
fi
echo "  数据目录 $LQ_ROOT/data 与备份 $LQ_BACKUPS 一律保留"
if [ "$DRY_RUN" = 1 ]; then info "[dry-run] 未做任何改动"; exit 0; fi
confirm "确认执行回退？" || die "已取消"

step "停止新平台服务"
systemctl stop "$LQ_SERVICE" 2>/dev/null || true
systemctl stop "$LQ_FRPS_SERVICE" 2>/dev/null || true
if [ "$KEEP_NEW" = 0 ]; then
  systemctl disable "$LQ_SERVICE" "$LQ_FRPS_SERVICE" >/dev/null 2>&1 || true
  info "已 stop + disable $LQ_SERVICE、$LQ_FRPS_SERVICE"
else
  info "已 stop（--keep-new：保持 enabled，之后可 systemctl start 恢复）"
fi

step "恢复旧 frp 服务"
if [ -n "${STOPPED_OLD:-}" ]; then
  OLD_UNIT="${STOPPED_OLD%%:*}"
  WAS_ACTIVE="$(echo "$STOPPED_OLD" | cut -d: -f2)"
  WAS_ENABLED="$(echo "$STOPPED_OLD" | cut -d: -f3)"
  if unit_exists "$OLD_UNIT"; then
    [ "$WAS_ENABLED" = "enabled" ] && systemctl enable "$OLD_UNIT" >/dev/null 2>&1 || true
    if [ "$WAS_ACTIVE" = "active" ]; then
      systemctl start "$OLD_UNIT" && sleep 1 && systemctl is-active "$OLD_UNIT" >/dev/null \
        && info "旧单元 $OLD_UNIT 已恢复运行" || warn "旧单元 $OLD_UNIT 启动失败：systemctl status $OLD_UNIT"
    else
      info "旧单元 $OLD_UNIT 安装前未运行（$WAS_ACTIVE），不启动"
    fi
  else
    warn "旧单元 $OLD_UNIT 已不存在，无法自动恢复"
  fi
fi
for svc in $(echo "${OLD_SERVICES:-}" | tr ' ' '\n' | awk -F: '{print $1":"$2}' | grep -v '^$' | grep ':active$' | cut -d: -f1); do
  case "$svc" in "$LQ_SERVICE"|"$LQ_FRPS_SERVICE") continue ;; esac
  systemctl is-active "$svc" >/dev/null 2>&1 || { systemctl start "$svc" >/dev/null 2>&1 || true; info "已尝试启动 $svc（安装前为 active）"; }
done

if [ "$RESTORE_PREVIOUS" = 1 ]; then
  step "恢复上一版本文件"
  systemctl stop "$LQ_SERVICE" "$LQ_FRPS_SERVICE" 2>/dev/null || true
  if [ -f "$BK/opt-lanqiao.tgz" ]; then tar -xzf "$BK/opt-lanqiao.tgz" -C / ; info "已恢复 /opt/lanqiao（含当时的 data）"; fi
  if [ -f "$BK/etc-lanqiao.tgz" ]; then tar -xzf "$BK/etc-lanqiao.tgz" -C / ; info "已恢复 /etc/lanqiao"; fi
  systemctl daemon-reload
  systemctl enable "$LQ_SERVICE" "$LQ_FRPS_SERVICE" >/dev/null 2>&1 || true
  systemctl restart "$LQ_FRPS_SERVICE"; sleep 1; systemctl restart "$LQ_SERVICE"
  if wait_health "http://127.0.0.1:8088/api/health" 30; then info "上一版本岚桥已恢复并健康"; else print_troubleshoot; die "上一版本启动失败"; fi
  exit 0
fi

step "回退完成"
cat <<EOF

${C_GRN}旧面板访问${C_OFF}
  FRP-Panel：http://203.0.113.10:9000  （仅当 9000 已在安全组放行；未放行时用 SSH 隧道：
      ssh -N -L 9000:127.0.0.1:9000 -p 520 root@203.0.113.10   然后浏览器打开 http://127.0.0.1:9000）
  旧 frps / 客户端：沿用安装前的端口与配置（见上方「旧 frp 服务快照」）。
${C_GRN}验证命令${C_OFF}
  systemctl is-active lanqiao lanqiao-frps        # 应为 inactive
  ss -ltnp | grep -E ':(7000|8088|17500|18080|9000|9001)\b'
  systemctl status <旧 frp 单元> --no-pager
  journalctl -u <旧 frp 单元> -n 30 --no-pager
${C_GRN}数据与再次启用${C_OFF}
  新平台数据保留在 $LQ_ROOT/data（未删除），备份在 $BK。
  重新启用：bash $LQ_ROOT/deploy/install.sh --dir $LQ_ROOT --yes   （会再次接管 7000，需加 --take-over-7000）
  彻底移除：bash $LQ_ROOT/deploy/uninstall.sh（默认 dry-run；--purge 才删除）
EOF
