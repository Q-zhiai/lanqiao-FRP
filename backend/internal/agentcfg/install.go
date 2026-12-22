package agentcfg

import (
	"strings"
)

const defaultLinuxFRPCURL = "https://github.com/fatedier/frp/releases/download/v0.72.1/frp_0.72.1_linux_amd64.tar.gz"
const defaultWindowsFRPCURL = "https://github.com/fatedier/frp/releases/download/v0.72.1/frp_0.72.1_windows_amd64.zip"

// linuxDownload returns the effective frpc download URL (setting over default).
func (c Config) linuxDownload() string {
	if c.ClientDownload != "" {
		return c.ClientDownload
	}
	return defaultLinuxFRPCURL
}

func (c Config) windowsDownload() string {
	if strings.Contains(c.ClientDownload, "windows") || strings.Contains(c.ClientDownload, ".zip") {
		return c.ClientDownload
	}
	return defaultWindowsFRPCURL
}

// InstallScript renders the self-contained Linux install + sync script for a
// main tunnel (one frpc instance per server). The generated script is
// idempotent: it installs frpc only when missing (or when --frpc-url is
// explicitly given), and rewrites config/units on each run.
func InstallScript(c Config, tunnelID, agentKey string) string {
	script := `#!/usr/bin/env bash
# 岚桥 LANQIAO 节点接入脚本（frpc + 配置同步）
set -uo pipefail

PANEL_URL="__PANEL_URL__"
NODE_ID="__NODE_ID__"
NODE_KEY="__NODE_KEY__"
DEFAULT_FRPC_URL="__DEFAULT_FRPC_URL__"
SETTING_FRPC_URL="__SETTING_FRPC_URL__"
FRPC_URL=""
FRPC_URL_EXPLICIT=0
FRPC_BIN="/usr/local/bin/frpc-lanqiao"
CONF_DIR="/etc/lanqiao-client"
CONF_FILE="$CONF_DIR/frpc.toml"
SYNC_BIN="/usr/local/bin/lanqiao-sync.sh"
SYSTEMD_DIR="/etc/systemd/system"

log()  { printf '\033[1;32m[lanqiao]\033[0m %s\n' "$*"; }
err()  { printf '\033[1;31m[lanqiao:错误]\033[0m %s\n' "$*" >&2; }
die()  { err "$*"; exit 1; }

# 覆盖下载地址：--frpc-url <url>
while [ $# -gt 0 ]; do
  case "$1" in
    --frpc-url)
      [ $# -ge 2 ] || die "--frpc-url 需要一个下载地址参数"
      FRPC_URL="$2"; FRPC_URL_EXPLICIT=1; shift 2 ;;
    -h|--help)
      echo "用法: bash install.sh [--frpc-url <frpc 压缩包 URL>]"; exit 0 ;;
    *) die "未知参数: $1" ;;
  esac
done

[ "$(id -u)" -eq 0 ] || die "请以 root 运行：curl -fsSL ... | sudo bash"
[ -n "$NODE_ID" ] && [ -n "$NODE_KEY" ] || die "缺少节点 ID 或密钥"
[ -n "$PANEL_URL" ] || die "面板地址为空"

command -v curl >/dev/null 2>&1 || die "缺少 curl，请先安装：apt install -y curl"
command -v tar >/dev/null 2>&1 || die "缺少 tar，请先安装"
command -v systemctl >/dev/null 2>&1 || die "缺少 systemd，本脚本仅支持 systemd 发行版"

mkdir -p "$CONF_DIR"

# 1) 安装 frpc 二进制（幂等：已存在且未显式指定 --frpc-url 则跳过）
if [ -x "$FRPC_BIN" ] && [ "$FRPC_URL_EXPLICIT" -eq 0 ]; then
  log "frpc 已存在，跳过下载（如需升级请加 --frpc-url）"
else
  if [ -z "$FRPC_URL" ]; then
    if [ -n "$SETTING_FRPC_URL" ]; then FRPC_URL="$SETTING_FRPC_URL"; else FRPC_URL="$DEFAULT_FRPC_URL"; fi
  fi
  log "下载 frpc: $FRPC_URL"
  TMPD="$(mktemp -d)" || die "无法创建临时目录"
  trap 'rm -rf "$TMPD"' EXIT
  if ! curl -fSL --retry 3 --connect-timeout 15 "$FRPC_URL" -o "$TMPD/frpc.tar.gz"; then
    die "下载 frpc 失败：$FRPC_URL（可用 --frpc-url 指定内网镜像地址）"
  fi
  tar -xzf "$TMPD/frpc.tar.gz" -C "$TMPD" || die "解压 frpc 压缩包失败"
  FRPC_PATH="$(find "$TMPD" -type f -name frpc | head -n 1)"
  [ -n "$FRPC_PATH" ] || die "压缩包中未找到 frpc 可执行文件"
  install -m 0755 "$FRPC_PATH" "$FRPC_BIN" || die "安装 frpc 到 $FRPC_BIN 失败"
  log "frpc 已安装: $FRPC_BIN"
fi

# 2) 拉取配置
if ! curl -fsSL --connect-timeout 15 "$PANEL_URL/api/agent/config?id=$NODE_ID&key=$NODE_KEY" -o "$CONF_FILE.new"; then
  rm -f "$CONF_FILE.new"
  die "拉取配置失败，请检查面板地址与节点密钥：$PANEL_URL"
fi
chmod 600 "$CONF_FILE.new"
mv -f "$CONF_FILE.new" "$CONF_FILE"
log "配置已写入: $CONF_FILE"

# 3) 配置同步脚本（每 20 秒拉取，哈希变化时原子替换并 restart）
cat > "$SYNC_BIN" <<'SYNC_EOF'
#!/usr/bin/env bash
# 岚桥 LANQIAO frpc 配置同步器：每 20 秒由 systemd timer 触发一次
set -uo pipefail
PANEL_URL="__PANEL_URL__"
NODE_ID="__NODE_ID__"
NODE_KEY="__NODE_KEY__"
CONF_FILE="/etc/lanqiao-client/frpc.toml"

TMPD="$(mktemp -d)" || exit 0
trap 'rm -rf "$TMPD"' EXIT

if ! curl -fsSL --connect-timeout 10 --max-time 15 \
    -D "$TMPD/headers" \
    "$PANEL_URL/api/agent/config?id=$NODE_ID&key=$NODE_KEY" -o "$TMPD/body"; then
  exit 0
fi

NEWHASH="$(awk 'BEGIN{IGNORECASE=1} /^x-config-hash:/{gsub("\r",""); print $2}' "$TMPD/headers" | tr -d '[:space:]')"
OLDHASH=""
if [ -f "$CONF_FILE" ]; then
  OLDHASH="$(sha256sum "$CONF_FILE" | awk '{print $1}')"
fi

if [ -n "$NEWHASH" ] && [ "$NEWHASH" != "$OLDHASH" ]; then
  cat "$TMPD/body" > "$CONF_FILE.new"
  chmod 600 "$CONF_FILE.new"
  mv -f "$CONF_FILE.new" "$CONF_FILE"
  systemctl restart lanqiao-frpc.service 2>/dev/null || true
fi
SYNC_EOF
chmod 0755 "$SYNC_BIN"

# 4) systemd 单元
cat > "$SYSTEMD_DIR/lanqiao-frpc.service" <<'UNIT_EOF'
[Unit]
Description=LANQIAO frpc client
After=network-online.target
Wants=network-online.target

[Service]
Type=simple
ExecStart=/usr/local/bin/frpc-lanqiao -c /etc/lanqiao-client/frpc.toml
Restart=always
RestartSec=5
LimitNOFILE=65535

[Install]
WantedBy=multi-user.target
UNIT_EOF

cat > "$SYSTEMD_DIR/lanqiao-frpc-sync.service" <<'SYNC_UNIT_EOF'
[Unit]
Description=LANQIAO frpc config sync

[Service]
Type=oneshot
ExecStart=/usr/local/bin/lanqiao-sync.sh
SYNC_UNIT_EOF

cat > "$SYSTEMD_DIR/lanqiao-frpc-sync.timer" <<'TIMER_EOF'
[Unit]
Description=LANQIAO frpc config sync timer

[Timer]
OnActiveSec=0
OnUnitActiveSec=20s
AccuracySec=5s

[Install]
WantedBy=timers.target
TIMER_EOF

systemctl daemon-reload || die "systemctl daemon-reload 失败"
systemctl enable lanqiao-frpc.service || die "启用 lanqiao-frpc.service 失败"
systemctl enable --now lanqiao-frpc-sync.timer || die "启用 lanqiao-frpc-sync.timer 失败"
systemctl restart lanqiao-frpc.service || die "启动 lanqiao-frpc.service 失败"
log "服务已启动并设为开机自启（lanqiao-frpc + 每 20 秒配置同步）"
log "查看状态: systemctl status lanqiao-frpc"
log "查看同步日志: journalctl -u lanqiao-frpc-sync -n 20"
`
	repl := strings.NewReplacer(
		"__PANEL_URL__", c.PanelBaseURL,
		"__NODE_ID__", tunnelID,
		"__NODE_KEY__", agentKey,
		"__DEFAULT_FRPC_URL__", defaultLinuxFRPCURL,
		"__SETTING_FRPC_URL__", c.linuxDownload(),
	)
	return repl.Replace(script)
}

// InstallScriptWindows renders a simplified PowerShell install script.
func InstallScriptWindows(c Config, tunnelID, agentKey string) string {
	script := `# 岚桥 LANQIAO Windows 节点接入脚本（简版）
param(
    [string]$FrpcUrl = ""
)
$ErrorActionPreference = "Stop"
$PanelUrl = "__PANEL_URL__"
$NodeId   = "__NODE_ID__"
$NodeKey  = "__NODE_KEY__"
$Dir      = "C:\lanqiao-client"
$Config   = Join-Path $Dir "frpc.toml"
$Exe      = Join-Path $Dir "frpc.exe"

if (-not $FrpcUrl) { $FrpcUrl = "__DEFAULT_FRPC_URL__" }

Write-Host "[lanqiao] 目录: $Dir" -ForegroundColor Green
New-Item -ItemType Directory -Force -Path $Dir | Out-Null

# 1) 下载 frpc（已存在且未显式指定 -FrpcUrl 时跳过）
if (-not (Test-Path $Exe) -or $PSBoundParameters.ContainsKey("FrpcUrl")) {
    Write-Host "[lanqiao] 下载 frpc: $FrpcUrl" -ForegroundColor Green
    $Zip = Join-Path $Dir "frpc.zip"
    Invoke-WebRequest -Uri $FrpcUrl -OutFile $Zip -UseBasicParsing
    Expand-Archive -Path $Zip -DestinationPath $Dir -Force
    $Found = Get-ChildItem -Path $Dir -Recurse -Filter "frpc.exe" | Select-Object -First 1
    if (-not $Found) { throw "压缩包中未找到 frpc.exe" }
    if ($Found.FullName -ne $Exe) { Copy-Item $Found.FullName $Exe -Force }
    Remove-Item $Zip -Force -ErrorAction SilentlyContinue
    Write-Host "[lanqiao] frpc 已安装: $Exe" -ForegroundColor Green
}

# 2) 拉取配置
$cfgUrl = "$PanelUrl/api/agent/config?id=$NodeId&key=$NodeKey"
Write-Host "[lanqiao] 拉取配置: $cfgUrl" -ForegroundColor Green
Invoke-WebRequest -Uri $cfgUrl -OutFile $Config -UseBasicParsing

# 3) 注册为 Windows 服务（需要管理员；失败则提示手动前台运行）
try {
    if (Get-Service "lanqiao-frpc" -ErrorAction SilentlyContinue) {
        Stop-Service "lanqiao-frpc" -Force -ErrorAction SilentlyContinue
        sc.exe delete "lanqiao-frpc" | Out-Null
    }
    $binPath = '"' + $Exe + '" -c "' + $Config + '"'
    New-Service -Name "lanqiao-frpc" -BinaryPathName $binPath -DisplayName "LANQIAO frpc client" -StartupType Automatic | Out-Null
    Start-Service "lanqiao-frpc"
    Write-Host "[lanqiao] 已注册并启动服务 lanqiao-frpc" -ForegroundColor Green
} catch {
    Write-Host "[lanqiao] 无法注册为服务（可能缺少管理员权限），可手动运行：" -ForegroundColor Yellow
    Write-Host ("  " + $Exe + " -c " + $Config) -ForegroundColor Yellow
    Write-Host "[lanqiao] 如需开机自启，请用 NSSM 或任务计划程序注册上述命令。" -ForegroundColor Yellow
}
Write-Host "[lanqiao] 完成。" -ForegroundColor Green
`
	repl := strings.NewReplacer(
		"__PANEL_URL__", c.PanelBaseURL,
		"__NODE_ID__", tunnelID,
		"__NODE_KEY__", agentKey,
		"__DEFAULT_FRPC_URL__", c.windowsDownload(),
	)
	// Leading UTF-8 BOM so Windows PowerShell 5.1 decodes the Chinese text correctly.
	return "\ufeff" + repl.Replace(script)
}
