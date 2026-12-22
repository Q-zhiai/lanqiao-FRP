#!/usr/bin/env bash
# 岚桥 LANQIAO · 卸载脚本（默认 dry-run；--purge 才真正删除，并需二次确认）
#
# 用法：
#   sudo bash /opt/lanqiao/deploy/uninstall.sh [--purge] [--keep-data] [--keep-user] [--purge-backups] [--yes] [--dry-run]
#
# 行为：
#   默认（无 --purge 或带 --dry-run）：只列出将要执行的操作，不改动系统。
#   --purge：stop + disable + 删除 systemd 单元；删除 /opt/lanqiao（--keep-data 保留 data/）、/etc/lanqiao；
#            删除系统用户 lanqiao（--keep-user 保留）；--purge-backups 额外删除 /opt/lanqiao-backups。
#   不会触碰旧 FRP-Panel（9000/9001）与其 frp 服务；如需恢复旧服务先执行 rollback.sh。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=common.sh
. "$SCRIPT_DIR/common.sh"

PURGE=0; KEEP_DATA=0; KEEP_USER=0; PURGE_BACKUPS=0
while [ $# -gt 0 ]; do
  case "$1" in
    --purge)         PURGE=1; shift ;;
    --keep-data)     KEEP_DATA=1; shift ;;
    --keep-user)     KEEP_USER=1; shift ;;
    --purge-backups) PURGE_BACKUPS=1; shift ;;
    --yes|-y)        ASSUME_YES=1; shift ;;
    --dry-run)       DRY_RUN=1; shift ;;
    -h|--help)       sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) die "未知参数：$1" ;;
  esac
done
require_root
require_systemd

step "卸载计划"
echo "  1. systemctl stop + disable $LQ_SERVICE $LQ_FRPS_SERVICE"
echo "  2. 删除 /etc/systemd/system/$LQ_SERVICE.service $LQ_FRPS_SERVICE.service，daemon-reload"
[ "$KEEP_DATA" = 1 ] && echo "  3. 删除 $LQ_ROOT 下除 data/ 以外的内容（--keep-data）" || echo "  3. 删除 $LQ_ROOT（含 data/lanqiao.db！不可恢复，除非有备份）"
echo "  4. 删除 $LQ_ETC（含 frps token / 管理员密码，0600）"
[ "$KEEP_USER" = 1 ] && echo "  5. 保留系统用户 $LQ_USER（--keep-user）" || echo "  5. 删除系统用户 $LQ_USER"
[ "$PURGE_BACKUPS" = 1 ] && echo "  6. 删除 $LQ_BACKUPS（所有备份！）" || echo "  6. 保留 $LQ_BACKUPS（备份）"
echo "  不触碰旧 FRP-Panel 及其 frp 服务。"

if [ "$PURGE" != 1 ] || [ "$DRY_RUN" = 1 ]; then
  info "dry-run：未做任何改动。确认后执行：bash $0 --purge ${KEEP_DATA:+--keep-data}"
  exit 0
fi
[ -t 0 ] && [ "$ASSUME_YES" != 1 ] && { printf '%s此操作将删除数据与密钥，输入 PURGE 确认：%s ' "$C_RED" "$C_OFF"; read -r ans; [ "$ans" = "PURGE" ] || die "已取消"; }
[ -t 0 ] || [ "$ASSUME_YES" = 1 ] || die "非交互终端需显式 --yes"

step "停止并移除服务"
systemctl disable --now "$LQ_SERVICE" 2>/dev/null || true
systemctl disable --now "$LQ_FRPS_SERVICE" 2>/dev/null || true
rm -f "/etc/systemd/system/$LQ_SERVICE.service" "/etc/systemd/system/$LQ_FRPS_SERVICE.service"
systemctl daemon-reload
systemctl reset-failed "$LQ_SERVICE" "$LQ_FRPS_SERVICE" 2>/dev/null || true

step "删除文件"
if [ "$KEEP_DATA" = 1 ]; then
  find "$LQ_ROOT" -mindepth 1 -maxdepth 1 ! -name data -exec rm -rf -- {} + 2>/dev/null || true
  info "已保留 $LQ_ROOT/data"
else
  rm -rf -- "$LQ_ROOT"
fi
rm -rf -- "$LQ_ETC"
if [ "$KEEP_USER" = 0 ] && id "$LQ_USER" >/dev/null 2>&1; then
  userdel "$LQ_USER" 2>/dev/null || warn "删除用户 $LQ_USER 失败（可能有进程占用），可稍后 userdel $LQ_USER"
fi
if [ "$PURGE_BACKUPS" = 1 ]; then rm -rf -- "$LQ_BACKUPS"; info "已删除备份目录"; fi
info "卸载完成。旧 FRP-Panel 若需恢复 7000 端口：systemctl start <旧 frp 单元>（或先运行 rollback.sh）。"
