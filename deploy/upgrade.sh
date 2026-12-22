#!/usr/bin/env bash
# 岚桥 LANQIAO · 升级脚本：替换二进制与前端，保留配置与数据；健康检查失败自动回滚
#
# 用法：
#   sudo bash /opt/lanqiao/deploy/upgrade.sh --dir <新发布包目录> [--yes] [--dry-run] [--skip-frps]
#
# 行为：
#   1. 校验发布包（bin/lanqiao、web/），新 frps 若存在则 frps verify 当前 /etc/lanqiao/frps.toml
#   2. 当前 bin/ web/ deploy/ 复制到 /opt/lanqiao/previous（只保留上一版本）
#   3. 替换 → restart lanqiao → 健康检查（30s）；失败则从 previous 恢复并重启，退出码 1
#   不触碰 /etc/lanqiao（密钥、env）与 /opt/lanqiao/data；不重置管理员密码。
#   frps 二进制仅在 --dir/bin/frps 存在且与当前不同才替换（--skip-frps 跳过）。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=common.sh
. "$SCRIPT_DIR/common.sh"

REL=""
SKIP_FRPS=0
while [ $# -gt 0 ]; do
  case "$1" in
    --dir)       REL="$2"; shift 2 ;;
    --skip-frps) SKIP_FRPS=1; shift ;;
    --yes|-y)    ASSUME_YES=1; shift ;;
    --dry-run)   DRY_RUN=1; shift ;;
    -h|--help)   sed -n '2,12p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) die "未知参数：$1" ;;
  esac
done
require_root
require_systemd
[ -n "$REL" ] || REL="$(cd "$SCRIPT_DIR/.." && pwd)"
[ -x "$REL/bin/lanqiao" ] || die "缺少 $REL/bin/lanqiao"
[ -d "$REL/web" ] || die "缺少 $REL/web"
[ -x "$LQ_ROOT/bin/lanqiao" ] || die "$LQ_ROOT/bin/lanqiao 不存在，请先用 install.sh 安装"
[ -f "$LQ_ETC/lanqiao.env" ] || die "缺少 $LQ_ETC/lanqiao.env，请先用 install.sh 安装"

sha() { sha256sum "$1" 2>/dev/null | cut -c1-16 || stat -c %Y "$1"; }
NEW_FRPS=0
if [ "$SKIP_FRPS" = 0 ] && [ -x "$REL/bin/frps" ]; then
  [ "$(sha "$REL/bin/frps")" = "$(sha "$LQ_ROOT/bin/frps" 2>/dev/null)" ] || NEW_FRPS=1
fi
NEW_LANQIAO=0; [ "$(sha "$REL/bin/lanqiao")" = "$(sha "$LQ_ROOT/bin/lanqiao")" ] || NEW_LANQIAO=1

step "升级计划"
echo "  发布包：$REL"
echo "  lanqiao 二进制：$([ "$NEW_LANQIAO" = 1 ] && echo '更新' || echo '相同（仍会重新拷贝 web/deploy）')"
echo "  frps 二进制：$([ "$NEW_FRPS" = 1 ] && echo '更新并重启 lanqiao-frps' || echo '不变')"
echo "  上一版本备份：$LQ_ROOT/previous（覆盖）"
echo "  保留：/etc/lanqiao（密钥/env）、$LQ_ROOT/data"
if [ "$DRY_RUN" = 1 ]; then info "[dry-run] 未做任何改动"; exit 0; fi
confirm "确认升级？" || die "已取消"

step "备份当前版本 → $LQ_ROOT/previous"
rm -rf "$LQ_ROOT/previous"
install -d -m 0755 "$LQ_ROOT/previous"
cp -a "$LQ_ROOT/bin" "$LQ_ROOT/web" "$LQ_ROOT/deploy" "$LQ_ROOT/previous/"
[ -f "$LQ_ROOT/previous/bin/frps" ] || warn "当前无 frps 二进制"

rollback_now() {
  warn "升级失败，自动回滚到上一版本"
  systemctl stop "$LQ_SERVICE" 2>/dev/null || true
  rm -rf "$LQ_ROOT/bin" "$LQ_ROOT/web" "$LQ_ROOT/deploy"
  cp -a "$LQ_ROOT/previous/bin" "$LQ_ROOT/previous/web" "$LQ_ROOT/previous/deploy" "$LQ_ROOT/"
  if [ "$NEW_FRPS" = 1 ]; then
    systemctl restart "$LQ_FRPS_SERVICE" 2>/dev/null || true
  fi
  systemctl restart "$LQ_SERVICE"
  if wait_health "http://127.0.0.1:8088/api/health" 30; then info "已回滚到上一版本并恢复健康"; else print_troubleshoot; fi
  exit 1
}

step "替换文件"
systemctl stop "$LQ_SERVICE"
rm -rf "$LQ_ROOT/web.new" && cp -a "$REL/web" "$LQ_ROOT/web.new" && chown -R root:root "$LQ_ROOT/web.new"
rm -rf "$LQ_ROOT/web" && mv "$LQ_ROOT/web.new" "$LQ_ROOT/web"
install -m 0755 -o root -g root "$REL/bin/lanqiao" "$LQ_ROOT/bin/lanqiao"
[ -x "$REL/bin/frpc-lanqiao" ] && install -m 0755 -o root -g root "$REL/bin/frpc-lanqiao" "$LQ_ROOT/bin/frpc-lanqiao"
rm -rf "$LQ_ROOT/deploy.new" && cp -a "$SCRIPT_DIR" "$LQ_ROOT/deploy.new" && rm -rf "$LQ_ROOT/deploy" && mv "$LQ_ROOT/deploy.new" "$LQ_ROOT/deploy"
chmod 0755 "$LQ_ROOT"/deploy/*.sh 2>/dev/null || true
if [ "$NEW_FRPS" = 1 ]; then
  install -m 0755 -o root -g root "$REL/bin/frps" "$LQ_ROOT/bin/frps.new"
  chmod 0640 "$LQ_ETC/frps.toml" 2>/dev/null; chgrp "$LQ_USER" "$LQ_ETC/frps.toml" 2>/dev/null || true
  # 用新二进制校验现有配置（frps verify 不需要读权限以外的任何东西）
  "$LQ_ROOT/bin/frps.new" verify -c "$LQ_ETC/frps.toml" || { rm -f "$LQ_ROOT/bin/frps.new"; die "新 frps 无法通过当前 frps.toml 校验，已中止（lanqiao 二进制已替换，可重跑或回滚）"; }
  mv -f "$LQ_ROOT/bin/frps.new" "$LQ_ROOT/bin/frps"
  systemctl restart "$LQ_FRPS_SERVICE"
  sleep 1
  [ -n "$(listen_info 7000 tcp)" ] || rollback_now
fi
systemctl restart "$LQ_SERVICE"
if wait_health "http://127.0.0.1:8088/api/health" 30; then
  info "健康检查通过：http://127.0.0.1:8088/api/health"
  info "服务状态：lanqiao=$(systemctl is-active $LQ_SERVICE)  lanqiao-frps=$(systemctl is-active $LQ_FRPS_SERVICE)"
  info "如需回到上一版本：见 docs/OPERATIONS.md「升级失败」；手工回滚：从 $LQ_ROOT/previous 复制 bin/ web/ 后 systemctl restart $LQ_SERVICE"
else
  print_troubleshoot
  rollback_now
fi
