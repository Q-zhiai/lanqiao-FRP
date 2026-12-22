# 岚桥 LANQIAO · 本地构建脚本（PowerShell 版，Windows 原生；兼容 Windows PowerShell 5.1 与 PowerShell 7）
# 文件以 UTF-8 BOM 保存（5.1 需要 BOM 才能正确解析中文）。
# 用法：
#   pwsh -File scripts\build.ps1 [-SkipFrontend] [-SkipFrp] [-Version v1.0.0] [-Out dist]
# 产出：dist\lanqiao-<ver>-linux-amd64\ 与同名 .tar.gz（tar 在 Windows 10+ 自带）
# 等价于 scripts/build.sh；本脚本输出的文本文件不经过任何换行转换，deploy/ 源文件已是 LF。
param(
  [switch]$SkipFrontend,
  [switch]$SkipFrp,
  [string]$Version = "",
  [string]$Out = "",
  [string]$GoBin = "",
  [string]$BackendDir = "",
  [string]$FrpBinDir = ""
)
$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$Frontend = Join-Path $Root "frontend"
if (-not $Out) { $Out = Join-Path $Root "dist" }
if (-not $BackendDir) { $BackendDir = Join-Path $Root "backend" }
$FrpVersion = "0.72.1"
$FrpUrl = if ($env:FRP_URL) { $env:FRP_URL } else { "https://github.com/fatedier/frp/releases/download/v$FrpVersion/frp_${FrpVersion}_linux_amd64.tar.gz" }
$FrpMirror = if ($env:FRP_MIRROR) { $env:FRP_MIRROR } else { "https://ghfast.top/https://github.com/fatedier/frp/releases/download/v$FrpVersion/frp_${FrpVersion}_linux_amd64.tar.gz" }

function Step($msg) { Write-Host ">> $msg" -ForegroundColor Green }
function Fail($msg) { Write-Error $msg; exit 1 }

# ---- go ----
if (-not $GoBin) {
  $cand = @((Get-Command go -ErrorAction SilentlyContinue).Source, "C:\Go\bin\go.exe", "$env:ProgramFiles\Go\bin\go.exe") | Where-Object { $_ -and (Test-Path $_) }
  if ($cand) { $GoBin = $cand[0] } else { Fail "找不到 go，请传 -GoBin" }
}
Step ("go: " + $GoBin + " (" + (& $GoBin version) + ")")
if (-not (Test-Path (Join-Path $BackendDir "go.mod"))) { Fail "找不到 backend/go.mod（BackendDir=$BackendDir）" }
$Pkg = if (Test-Path (Join-Path $BackendDir "cmd\lanqiao")) { "./cmd/lanqiao" } else { "." }

if (-not $Version) { $Version = "dev-" + (Get-Date -Format "yyyyMMddHHmmss") }
$Name = "lanqiao-" + $Version.TrimStart("v") + "-linux-amd64"
$Rel = Join-Path $Out $Name
if (Test-Path $Rel) { Remove-Item -Recurse -Force $Rel }
New-Item -ItemType Directory -Force -Path "$Rel\bin", "$Rel\web", "$Rel\deploy", "$Rel\docs" | Out-Null
Step "release dir: $Rel"

# ---- 1. 前端 ----
if (-not $SkipFrontend) {
  if (-not (Test-Path (Join-Path $Frontend "package.json"))) { Fail "缺少 frontend/package.json" }
  Step ("npm ci && npm run build (npm " + (npm -v) + ")")
  Push-Location $Frontend
  try {
    npm ci --no-audit --no-fund; if ($LASTEXITCODE -ne 0) { Fail "npm ci 失败" }
    npm run build; if ($LASTEXITCODE -ne 0) { Fail "npm run build 失败" }
  } finally { Pop-Location }
}
$Dist = Join-Path $Frontend "dist"
if (-not (Test-Path $Dist)) { Fail "缺少 $Dist，先构建前端" }
New-Item -ItemType Directory -Force -Path "$Rel\web" | Out-Null
Copy-Item -Path (Join-Path $Dist "*") -Destination "$Rel\web" -Recurse -Force
Step ("web: " + (Get-ChildItem -Recurse -File "$Rel\web").Count + " files")

# ---- 2. 后端（交叉编译 linux/amd64，无 CGO）----
Step "go build linux/amd64 CGO_ENABLED=0"
Push-Location $BackendDir
try {
  $env:GOOS = "linux"; $env:GOARCH = "amd64"; $env:CGO_ENABLED = "0"
  & $GoBin build -trimpath -ldflags "-s -w -X main.version=$Version" -o "$Rel\bin\lanqiao" $Pkg
  if ($LASTEXITCODE -ne 0) { Fail "go build 失败" }
} finally { Remove-Item Env:GOOS, Env:GOARCH, Env:CGO_ENABLED -ErrorAction SilentlyContinue; Pop-Location }
(Get-Item "$Rel\bin\lanqiao").Length

# ---- 3. frp（可选）----
if (-not $SkipFrp) {
  if ($FrpBinDir -and (Test-Path (Join-Path $FrpBinDir "frps")) -and (Test-Path (Join-Path $FrpBinDir "frpc"))) {
    Step "frp: 使用预置目录 $FrpBinDir"
    Copy-Item (Join-Path $FrpBinDir "frps") "$Rel\bin\frps"
    Copy-Item (Join-Path $FrpBinDir "frpc") "$Rel\bin\frpc-lanqiao"
  } else {
  $cache = if ($env:FRP_CACHE) { $env:FRP_CACHE } else { Join-Path $Root "tools\frp_${FrpVersion}_linux_amd64.tar.gz" }
  $tmp = Join-Path ([IO.Path]::GetTempPath()) ("frp-" + [guid]::NewGuid().ToString("N"))
  New-Item -ItemType Directory -Force $tmp | Out-Null
  $tgz = Join-Path $tmp "frp.tgz"
  try {
    if ((Test-Path $cache) -and ((Get-Item $cache).Length -gt 1000000)) { Copy-Item $cache $tgz; Step "frp: 本地缓存 $cache" }
    else {
      $ok = $false
      foreach ($u in @($FrpUrl, $FrpMirror)) {
        Step "frp: 下载 $u"
        try { Invoke-WebRequest -UseBasicParsing -OutFile $tgz -TimeoutSec 300 $u; $ok = $true; break } catch { Write-Warning "下载失败：$($_.Exception.Message)" }
      }
      if (-not $ok) { Write-Warning "frp 下载失败：服务器端 install.sh 会再试；或手工下载到 $cache 后重跑（-SkipFrp 可跳过）" }
    }
    if (Test-Path $tgz) {
      tar -xzf $tgz -C $tmp
      $frps = Get-ChildItem -Recurse $tmp -Filter frps | Select-Object -First 1
      $frpc = Get-ChildItem -Recurse $tmp -Filter frpc | Select-Object -First 1
      if ($frps) { Copy-Item $frps.FullName "$Rel\bin\frps" }
      if ($frpc) { Copy-Item $frpc.FullName "$Rel\bin\frpc-lanqiao" }
    }
  } finally { Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue }
  }
}

# ---- 4. deploy / docs ----
Get-ChildItem (Join-Path $Root "deploy") -File | Where-Object { $_.Name -ne ".gitkeep" } | ForEach-Object { Copy-Item $_.FullName "$Rel\deploy\" }
foreach ($d in "DEPLOY.md", "OPERATIONS.md", "PRODUCT.md") { $p = Join-Path $Root "docs\$d"; if (Test-Path $p) { Copy-Item $p "$Rel\docs\" } }

# ---- 5. manifest + tar ----
$lines = @("name=$Name", "version=$Version", "built=$(Get-Date -Format o)", "go=$(& $GoBin version)", "frps=$(if (Test-Path "$Rel\bin\frps") { $FrpVersion } else { 'none' })", "sha256:")
$fullRel = (Resolve-Path $Rel).Path
$lines += Get-ChildItem -Recurse -File $Rel | Where-Object { $_.Name -ne "manifest.txt" } | ForEach-Object {
  $h = (Get-FileHash -Algorithm SHA256 $_.FullName).Hash.ToLower()
  $relPath = "." + $_.FullName.Substring($fullRel.Length).Replace("\", "/")
  (([string]$h).ToLower()) + "  " + $relPath
}
$lines | Set-Content -Encoding utf8 "$Rel\manifest.txt"

Push-Location $Out
try {
  if (Test-Path "$Name.tar.gz") { Remove-Item -Force "$Name.tar.gz" }
  tar -czf "$Name.tar.gz" $Name
  # 稳定命名，供一键安装脚本（GitHub Releases latest）直接下载
  Copy-Item "$Name.tar.gz" "lanqiao-linux-amd64.tar.gz" -Force
} finally { Pop-Location }
$sha = (Get-FileHash -Algorithm SHA256 "$Out\$Name.tar.gz").Hash.ToLower()
Write-Host ""
Step "完成："
Write-Host "   $Out\$Name.tar.gz  ($([math]::Round((Get-Item "$Out\$Name.tar.gz").Length/1MB,1)) MB)"
Write-Host "   sha256: $sha"
Write-Host "   上传部署：python scripts\remote_deploy.py --release `"$Out\$Name.tar.gz`" --dry-run"
