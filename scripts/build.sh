#!/usr/bin/env bash
# 岚桥 LANQIAO · 本地构建脚本（Git Bash / WSL / Linux / macOS）
#
# 用法：
#   bash scripts/build.sh [--skip-frontend] [--skip-frp] [--with-frp] [--version vX.Y.Z] [--out dist]
#
# 产出：
#   dist/lanqiao-<ver>-linux-amd64/            发布包目录（bin/ web/ deploy/ docs/ manifest.txt）
#   dist/lanqiao-<ver>-linux-amd64.tar.gz     可直接上传到服务器的压缩包
#
# 步骤：
#   1. 前端：frontend/ 下 npm ci && npm run build → frontend/dist（--skip-frontend 跳过，需已有 dist）
#   2. 后端：GOOS=linux GOARCH=amd64 CGO_ENABLED=0 go build ./cmd/lanqiao（modernc sqlite 纯 Go，无 CGO）
#   3. frps/frpc v0.72.1 linux/amd64：默认尝试下载并放入 bin/frps、bin/frpc-lanqiao；失败只警告，
#      服务器端 install.sh 会再尝试下载。--skip-frp 完全跳过。
#   4. 打包 deploy/ 与 docs/，计算 sha256 写入 manifest.txt
#
# 环境变量：GO_BIN（可选，指定 go 可执行文件；默认用 PATH 中的 go）
#           FRP_URL / FRP_MIRROR（frp 下载地址）、FRP_CACHE（本地已有 frp_0.72.1_linux_amd64.tar.gz 的路径）
# 注意：pnpm 在本机已损坏，不要用；统一 npm。Windows 上请用 Git Bash 运行本脚本（保证 LF 与 tar 可用）。
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
FRONTEND_DIR="$ROOT/frontend"
BACKEND_DIR="${BACKEND_DIR:-$ROOT/backend}"
OUT="${OUT:-$ROOT/dist}"
FRP_VERSION="0.72.1"
FRP_URL="${FRP_URL:-https://github.com/fatedier/frp/releases/download/v${FRP_VERSION}/frp_${FRP_VERSION}_linux_amd64.tar.gz}"
FRP_MIRROR="${FRP_MIRROR:-https://ghfast.top/https://github.com/fatedier/frp/releases/download/v${FRP_VERSION}/frp_${FRP_VERSION}_linux_amd64.tar.gz}"
SKIP_FRONTEND=0; SKIP_FRP=0; VER=""

while [ $# -gt 0 ]; do
  case "$1" in
    --skip-frontend) SKIP_FRONTEND=1; shift ;;
    --skip-frp)      SKIP_FRP=1; shift ;;
    --with-frp)      shift ;; # 默认行为，保留兼容
    --version)       VER="$2"; shift 2 ;;
    --out)           OUT="$2"; shift 2 ;;
    -h|--help)       sed -n '2,19p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "未知参数：$1" >&2; exit 2 ;;
  esac
done

# ---- 工具探测 ----
find_go() {
  if [ -n "${GO_BIN:-}" ] && [ -x "$GO_BIN" ]; then echo "$GO_BIN"; return; fi
  if command -v go >/dev/null 2>&1; then command -v go; return; fi
  for c in "/usr/local/go/bin/go" "$HOME/go/bin/go"; do
    [ -x "$c" ] && { echo "$c"; return; }
  done
  return 1
}
GO_BIN="$(find_go)" || { echo "找不到 go，请设置 GO_BIN=/path/to/go" >&2; exit 1; }
echo ">> go: $GO_BIN ($("$GO_BIN" version))"
# 后端目录：需含 go.mod 与 cmd/lanqiao
if [ ! -f "$BACKEND_DIR/go.mod" ]; then
  for d in "$ROOT" "$ROOT/backend" "$ROOT/server" "$ROOT/cmd/.."; do
    [ -f "$d/go.mod" ] && [ -d "$d/cmd/lanqiao" ] && { BACKEND_DIR="$(cd "$d" && pwd)"; break; }
  done
fi
[ -f "$BACKEND_DIR/go.mod" ] || { echo "找不到 backend/go.mod（当前 BACKEND_DIR=$BACKEND_DIR）" >&2; exit 1; }
PKG="./cmd/lanqiao"; [ -d "$BACKEND_DIR/cmd/lanqiao" ] || PKG="."
echo ">> backend: $BACKEND_DIR (package $PKG)"

[ -n "$VER" ] || VER="$(git -C "$ROOT" describe --tags --always 2>/dev/null || true)"
[ -n "$VER" ] || VER="dev-$(date +%Y%m%d%H%M%S)"
NAME="lanqiao-${VER#v}-linux-amd64"
REL="$OUT/$NAME"
rm -rf "$REL"; mkdir -p "$REL/bin" "$REL/web" "$REL/deploy" "$REL/docs"
echo ">> release dir: $REL"

# ---- 1. 前端 ----
if [ "$SKIP_FRONTEND" = 0 ]; then
  [ -f "$FRONTEND_DIR/package.json" ] || { echo "缺少 $FRONTEND_DIR/package.json" >&2; exit 1; }
  command -v npm >/dev/null 2>&1 || { echo "找不到 npm（请先安装 Node.js，并确保 node/npm 在 PATH 中）" >&2; exit 1; }
  echo ">> npm ci && npm run build ($(npm -v))"
  ( cd "$FRONTEND_DIR" && npm ci --no-audit --no-fund && npm run build )
fi
[ -d "$FRONTEND_DIR/dist" ] || { echo "缺少 $FRONTEND_DIR/dist，先构建前端" >&2; exit 1; }
# rsync 不一定有：先清空再 cp
rm -rf "$REL/web"; mkdir -p "$REL/web"; cp -R "$FRONTEND_DIR/dist"/. "$REL/web"/
echo ">> web: $(find "$REL/web" -type f | wc -l | tr -d ' ') files"

# ---- 2. 后端 ----
echo ">> go build linux/amd64 CGO_ENABLED=0"
( cd "$BACKEND_DIR" && GOOS=linux GOARCH=amd64 CGO_ENABLED=0 GOCFLAGS= "$GO_BIN" build -trimpath \
    -ldflags "-s -w -X main.version=${VER}" -o "$REL/bin/lanqiao" "$PKG" )
chmod 0755 "$REL/bin/lanqiao"
ls -la "$REL/bin/lanqiao"

# ---- 3. frp 二进制（可选）----
if [ "$SKIP_FRP" = 0 ]; then
  cache="${FRP_CACHE:-$ROOT/tools/frp_${FRP_VERSION}_linux_amd64.tar.gz}"
  tmp="$(mktemp -d)"
  if [ -f "$cache" ]; then
    echo ">> frp: 使用本地缓存 $cache"
    cp "$cache" "$tmp/frp.tgz"
  else
    ok=0
    for u in "$FRP_URL" "$FRP_MIRROR"; do
      echo ">> frp: 下载 $u"
      if curl -fL --retry 1 --connect-timeout 15 --max-time 300 -o "$tmp/frp.tgz" "$u" 2>/dev/null; then ok=1; break; fi
    done
    if [ "$ok" != 1 ]; then
      echo ">> frp: 下载失败（本机可能无法访问 GitHub）。install.sh 会在服务器上再试；或手工下载 frp_${FRP_VERSION}_linux_amd64.tar.gz 到 $cache 后重跑" >&2
      rm -rf "$tmp"; SKIP_FRP=1
    fi
  fi
  if [ "${SKIP_FRP:-0}" = 0 ]; then
    tar -xzf "$tmp/frp.tgz" -C "$tmp"
    install -m 0755 "$(find "$tmp" -type f -name frps | head -n1)" "$REL/bin/frps"
    install -m 0755 "$(find "$tmp" -type f -name frpc | head -n1)" "$REL/bin/frpc-lanqiao"
    echo ">> frp: $(find "$tmp" -type f -name frps | head -n1 | xargs dirname | xargs basename)"
  fi
  rm -rf "$tmp"
fi

# ---- 4. deploy / docs ----
for f in "$ROOT"/deploy/*; do
  b="$(basename "$f")"; [ "$b" = ".gitkeep" ] && continue
  cp "$f" "$REL/deploy/"
done
chmod 0755 "$REL"/deploy/*.sh
for f in DEPLOY.md OPERATIONS.md PRODUCT.md; do [ -f "$ROOT/docs/$f" ] && cp "$ROOT/docs/$f" "$REL/docs/"; done
# 统一 LF（防止 Windows CRLF 混入）
if command -v dos2unix >/dev/null 2>&1; then dos2unix -q "$REL"/deploy/* "$REL"/docs/* 2>/dev/null || true; fi

# ---- 5. manifest + tar ----
( cd "$REL" && { echo "name=$NAME"; echo "version=$VER"; echo "built=$(date -Is)"; echo "go=$("$GO_BIN" version)"; \
   echo "frps=$( [ -x bin/frps ] && echo "$FRP_VERSION" || echo none )"; echo "sha256:"; find . -type f ! -name manifest.txt -exec sha256sum {} \; | sort -k2; } > manifest.txt )
( cd "$OUT" && tar -czf "$NAME.tar.gz" "$NAME" && cp -f "$NAME.tar.gz" "lanqiao-linux-amd64.tar.gz" )
echo
echo ">> 完成："
echo "   $OUT/$NAME.tar.gz  ($(du -h "$OUT/$NAME.tar.gz" | cut -f1))"
echo "   sha256: $(sha256sum "$OUT/$NAME.tar.gz" | cut -d' ' -f1)"
echo "   内容：$(ls "$REL" | tr '\n' ' ')"
echo ">> 上传部署：python scripts/remote_deploy.py --release $OUT/$NAME.tar.gz --dry-run"
