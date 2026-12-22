#!/usr/bin/env bash
# 岚桥 LANQIAO · 一键安装脚本（Ubuntu / Debian · amd64）
#
# 最简单的用法（仓库已发布：https://github.com/Q-zhiai/lanqiao-FRP）：
#   curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install.sh | sudo bash
# 带域名 + 自动 HTTPS：
#   curl -fsSL https://raw.githubusercontent.com/Q-zhiai/lanqiao-FRP/main/install.sh | sudo bash -s -- --domain frp.example.com --email you@example.com
#
# 也可以下载后执行：
#   sudo bash install.sh [选项]
#
# 选项：
#   --domain <域名>        面板域名（HTTPS 模式；留空则 IP:8088 方式安装）
#   --tunnel-domain <域名> 平台子域后缀（默认 = --domain；例如 domain=panel.example.com 时隧道为 *.panel.example.com）
#   --email <邮箱>          Let's Encrypt 证书邮箱（可留空 = admin@<域名>）
#   --public-host <值>      公网 IP / 主机名（默认自动探测：阿里云 EIP 从元数据读取，其它云用外网回显）
#   --version <vX.Y.Z>      GitHub Release 版本（默认 latest）
#   --release-url <URL>     直接指定发布包地址（覆盖 GitHub 默认地址）
#   --release-file <路径>   使用本地发布包（.tar.gz 或已解压目录），适合离线/自建环境
#   --repo <owner/repo>     临时覆盖 GitHub 仓库（也可用环境变量 LANQIAO_REPO）
#   --no-https              强制 IP 模式（不安装 Caddy / 不配 HTTPS）
#   --no-ufw                不改动 ufw 防火墙
#   --dry-run               只显示将执行的操作，不改动系统
#   --yes                   不交互，全部用默认值（配合 --domain 使用）
#   --take-over-7000        允许接管占用 7000 的旧 frps（旧 FRP-Panel 场景）
#   -h, --help              显示帮助
#   --bundle <迁移包>       迁移模式：装好同版本后导入 `install.sh --bundle` 的迁移包（旧机设置页下载）
#   --cf-token <Token>      配合 --bundle：Cloudflare API Token（Zone:Read + DNS:Edit），自动把 A 记录切到新 IP
#
# 安装后：
#   控制面 /opt/lanqiao/bin/lanqiao，数据 /opt/lanqiao/data，配置 /etc/lanqiao
#   初始管理员密码：grep '^LQ_ADMIN_PASSWORD=' /etc/lanqiao/lanqiao.env | cut -d= -f2-
#   记得在云厂商安全组放行 TCP 8088、7000、20000-29999（域名模式另加 80/443）
set -euo pipefail

# 默认 GitHub 仓库（一键安装会从它的 Releases/latest 下载 lanqiao-linux-amd64.tar.gz）。
# 可用 --repo 或环境变量 LANQIAO_REPO 临时覆盖。
LANQIAO_DEFAULT_REPO="Q-zhiai/lanqiao-FRP"

REPO="${LANQIAO_REPO:-$LANQIAO_DEFAULT_REPO}"
VERSION="latest"
RELEASE_URL="${LANQIAO_RELEASE_URL:-}"
RELEASE_FILE=""
BUNDLE=""
CF_TOKEN="${CF_API_TOKEN:-}"
DOMAIN=""
TUNNEL_DOMAIN=""
EMAIL=""
PUBLIC_HOST=""
DRY_RUN=0
ASSUME_YES=0
NO_HTTPS=0
NO_UFW=0
EXTRA_INSTALL_ARGS=()

c_grn='\033[32m'; c_ylw='\033[33m'; c_red='\033[31m'; c_dim='\033[2m'; c_off='\033[0m'
[ -t 1 ] || { c_grn=''; c_ylw=''; c_red=''; c_dim=''; c_off=''; }
say()  { printf '%b\n' "${c_grn}==>${c_off} $*"; }
info() { printf '%b\n' "    $*"; }
warn() { printf '%b\n' "${c_ylw}[warn]${c_off} $*" >&2; }
die()  { printf '%b\n' "${c_red}[error]${c_off} $*" >&2; exit 1; }

usage() { sed -n '2,33p' "$0" | sed 's/^# \{0,1\}//'; exit "${1:-0}"; }

while [ $# -gt 0 ]; do
  case "$1" in
    --domain)         DOMAIN="${2:-}"; shift 2 ;;
    --tunnel-domain)  TUNNEL_DOMAIN="${2:-}"; shift 2 ;;
    --email)          EMAIL="${2:-}"; shift 2 ;;
    --public-host)    PUBLIC_HOST="${2:-}"; shift 2 ;;
    --version)        VERSION="${2:-}"; shift 2 ;;
    --release-url)    RELEASE_URL="${2:-}"; shift 2 ;;
    --release-file)   RELEASE_FILE="${2:-}"; shift 2 ;;
    --repo)           REPO="${2:-}"; shift 2 ;;
    --bundle)         BUNDLE="${2:-}"; shift 2 ;;
    --cf-token)       CF_TOKEN="${2:-}"; shift 2 ;;
    --no-https)       NO_HTTPS=1; shift ;;
    --no-ufw)         NO_UFW=1; shift ;;
    --dry-run)        DRY_RUN=1; shift ;;
    --yes|-y)         ASSUME_YES=1; shift ;;
    --take-over-7000) EXTRA_INSTALL_ARGS+=(--take-over-7000); shift ;;
    -h|--help)        usage 0 ;;
    *) die "未知参数：$1（--help 查看用法）" ;;
  esac
done

[ "$(id -u)" = "0" ] || die "请用 root 运行：sudo bash $0 ..."
[ -d /run/systemd/system ] || die "需要 systemd（Ubuntu / Debian）。"
[ "$(uname -m)" = "x86_64" ] || die "目前仅提供 linux/amd64 发布包（当前架构：$(uname -m)）。"

ask() { # ask <var> <prompt>
  local __var="$1" __prompt="$2" __ans=""
  if [ -r /dev/tty ]; then read -r -p "$__prompt" __ans < /dev/tty || true; fi
  printf -v "$__var" '%s' "$__ans"
}

# ---- 域名：交互模式或命令行参数 ----
if [ "$NO_HTTPS" = 0 ] && [ -z "$DOMAIN" ] && [ -z "$BUNDLE" ] && [ "$ASSUME_YES" = 0 ] && [ -r /dev/tty ]; then
  ask DOMAIN "面板域名（如 frp.example.com；直接回车 = 先用 IP:8088 访问）: "
  if [ -n "$DOMAIN" ] && [ -z "$EMAIL" ]; then
    ask EMAIL "Let's Encrypt 邮箱（可留空，自动用 admin@域名）: "
  fi
fi
if [ "$NO_HTTPS" = 1 ]; then DOMAIN=""; fi
if [ -n "$DOMAIN" ]; then
  DOMAIN="$(printf '%s' "$DOMAIN" | tr '[:upper:]' '[:lower:]' | sed -E 's#^https?://##; s#/.*$##; s#:$##; s#\.$##')"
  [ -n "$TUNNEL_DOMAIN" ] || TUNNEL_DOMAIN="$DOMAIN"
  TUNNEL_DOMAIN="$(printf '%s' "$TUNNEL_DOMAIN" | tr '[:upper:]' '[:lower:]' | sed -E 's#^https?://##; s#/.*$##; s#:$##; s#\.$##')"
  [ -n "$EMAIL" ] || EMAIL="admin@$DOMAIN"
fi

WORK="$(mktemp -d /tmp/lanqiao-install.XXXXXX)"
trap 'rm -rf "$WORK"' EXIT

# ---- 1. 准备发布包 ----
say "准备发布包"
REL=""
if [ -n "$RELEASE_FILE" ]; then
  if [ -d "$RELEASE_FILE" ] && [ -x "$RELEASE_FILE/bin/lanqiao" ]; then
    REL="$(cd "$RELEASE_FILE" && pwd)"
    info "使用本地发布目录：$REL"
  elif [ -f "$RELEASE_FILE" ]; then
    tar -xzf "$RELEASE_FILE" -C "$WORK"
    LC="$(find "$WORK" -maxdepth 4 -type f -path '*/bin/lanqiao' | head -n1)"
    [ -n "$LC" ] || die "发布包 $RELEASE_FILE 里没有 bin/lanqiao"
    REL="$(dirname "$(dirname "$LC")")"
    chmod +x "$REL/bin/"* "$REL/deploy/"*.sh 2>/dev/null || true
    info "已解压本地发布包：$RELEASE_FILE"
  else
    die "--release-file 不存在：$RELEASE_FILE"
  fi
else
  if [ -z "$RELEASE_URL" ]; then
    [ -n "$REPO" ] || die "未指定发布包来源：请用 --repo <owner/repo>、--release-url <URL> 或 --release-file <本地包>（发布到 GitHub 后也有默认地址）。"
    if [ "$VERSION" = "latest" ]; then
      RELEASE_URL="https://github.com/$REPO/releases/latest/download/lanqiao-linux-amd64.tar.gz"
    else
      RELEASE_URL="https://github.com/$REPO/releases/download/$VERSION/lanqiao-linux-amd64.tar.gz"
    fi
  fi
  info "下载：$RELEASE_URL"
  if [ "$DRY_RUN" != 1 ]; then
    command -v curl >/dev/null 2>&1 || die "缺少 curl，请先 apt-get install -y curl"
    curl -fL --retry 3 --retry-delay 2 --connect-timeout 20 --max-time 600 -o "$WORK/release.tar.gz" "$RELEASE_URL" \
      || die "发布包下载失败。可检查网络/版本号，或改用 --release-file <本地包>。"
    tar -xzf "$WORK/release.tar.gz" -C "$WORK"
    LC="$(find "$WORK" -maxdepth 4 -type f -path '*/bin/lanqiao' | head -n1)"
    [ -n "$LC" ] || die "发布包里没有 bin/lanqiao"
    REL="$(dirname "$(dirname "$LC")")"
    chmod +x "$REL/bin/"* "$REL/deploy/"*.sh 2>/dev/null || true
  fi
fi

# ---- 2. 执行服务器端安装 ----
say "安装岚桥控制面 + frps"
if [ "$DRY_RUN" = 1 ]; then
  info "[dry-run] 将执行：deploy/install.sh --dir <发布目录> --yes${PUBLIC_HOST:+ --public-host $PUBLIC_HOST}${DOMAIN:+ --subdomain-host ${TUNNEL_DOMAIN:-$DOMAIN}}$([ "$NO_UFW" = 1 ] && echo " --no-ufw") --dry-run"
  if [ -n "$REL" ]; then
    INSTALL_ARGS=(--dir "$REL" --yes --dry-run)
    [ -n "$PUBLIC_HOST" ] && INSTALL_ARGS+=(--public-host "$PUBLIC_HOST")
    [ -n "$DOMAIN" ] && INSTALL_ARGS+=(--subdomain-host "${TUNNEL_DOMAIN:-$DOMAIN}")
    [ "$NO_UFW" = 1 ] && INSTALL_ARGS+=(--no-ufw)
    INSTALL_ARGS+=("${EXTRA_INSTALL_ARGS[@]}")
    bash "$REL/deploy/install.sh" "${INSTALL_ARGS[@]}"
  else
    info "（dry-run 模式下未下载发布包；去掉 --dry-run 才会真正下载并安装）"
  fi
  exit 0
fi
[ -n "$REL" ] || die "内部错误：发布包目录为空"
INSTALL_ARGS=(--dir "$REL" --yes)
[ -n "$PUBLIC_HOST" ] && INSTALL_ARGS+=(--public-host "$PUBLIC_HOST")
[ -n "$DOMAIN" ] && INSTALL_ARGS+=(--subdomain-host "${TUNNEL_DOMAIN:-$DOMAIN}")
[ "$NO_UFW" = 1 ] && INSTALL_ARGS+=(--no-ufw)
INSTALL_ARGS+=("${EXTRA_INSTALL_ARGS[@]}")
bash "$REL/deploy/install.sh" "${INSTALL_ARGS[@]}"

# 安装脚本会自动探测公网 IP；这里读回最终生效值
if [ -z "$PUBLIC_HOST" ]; then
  PUBLIC_HOST="$(grep '^LQ_PUBLIC_HOST=' /etc/lanqiao/lanqiao.env 2>/dev/null | tail -n1 | cut -d= -f2- || true)"
fi

# ---- 迁移模式：恢复旧机数据 + 按旧域名启用 HTTPS（+ 可选 Cloudflare DNS 切换）----
if [ -n "$BUNDLE" ]; then
  [ -f "$BUNDLE" ] || die "迁移包不存在：$BUNDLE"
  say "导入迁移包（恢复旧机数据与域名配置）"
  MIG_ARGS=(--bundle "$BUNDLE" --release-dir "$REL")
  [ -n "$PUBLIC_HOST" ] && MIG_ARGS+=(--public-host "$PUBLIC_HOST")
  [ -n "$CF_TOKEN" ] && MIG_ARGS+=(--cf-token "$CF_TOKEN")
  bash "$REL/deploy/migrate-import.sh" "${MIG_ARGS[@]}"
  exit 0
fi

# ---- 3. 域名 + 自动 HTTPS（可选）----
if [ -n "$DOMAIN" ] && [ "$NO_HTTPS" = 0 ]; then
  say "配置域名与自动 HTTPS（Caddy + Let's Encrypt）"
  if ! bash /opt/lanqiao/deploy/setup-https.sh --email "$EMAIL" --panel-domain "$DOMAIN" \
        --tunnel-domain "${TUNNEL_DOMAIN:-$DOMAIN}" --force; then
    warn "HTTPS 配置未完全成功。常见原因：443 未放行 / DNS 未解析到本机。"
    warn "放行端口、改好 DNS 后可重跑：bash /opt/lanqiao/deploy/setup-https.sh --email $EMAIL --panel-domain $DOMAIN --tunnel-domain ${TUNNEL_DOMAIN:-$DOMAIN} --force"
  fi
fi

# ---- 4. 完成提示 ----
if [ -n "$DOMAIN" ]; then URL="https://$DOMAIN"; else URL="http://${PUBLIC_HOST:-127.0.0.1}:8088"; fi
say "安装完成"
cat <<EOF

  面板地址：${URL}
  管理员账号：admin
  初始密码：  grep '^LQ_ADMIN_PASSWORD=' /etc/lanqiao/lanqiao.env | cut -d= -f2-

  下一步：
    1. 云服务器请到安全组放行：TCP 8088（IP 模式面板）、TCP 7000（frpc 接入）、TCP+UDP 20000-29999（隧道端口）
       ${DOMAIN:+域名模式另需放行 TCP 80 / 443}
    2. 打开面板登录，建议先在「设置 → 管理员账号」里改掉初始密码
    3. 新建主隧道 → 复制接入命令到你的服务器执行；或直接用「添加映射」
       - 纯 TCP / UDP（SSH、Minecraft 等）：用 域名:远程端口 或 IP:远程端口 访问
       - HTTP / HTTPS 站点：需要域名模式（本机给该域名加 A 记录 + Caddy）

  文档：https://github.com/${REPO:-Q-zhiai/lanqiao-FRP}#readme
  日志：journalctl -u lanqiao -f / journalctl -u lanqiao-frps -f / journalctl -u caddy -f
  回退：bash /opt/lanqiao/deploy/rollback.sh --dry-run

EOF
