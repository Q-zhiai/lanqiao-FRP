# 岚桥联机 Windows 客户端构建脚本
# 用法： pwsh -File scripts/build-client.ps1 [-Configuration Release] [-OutDir dist]
# 需要： Windows + .NET Framework 4.8 + dotnet SDK（net48 引用程序集由 NuGet 包提供）
param(
  [string]$Configuration = "Release",
  [string]$OutDir = "dist"
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root "apps/play-client/PlayClient.csproj"
$out  = Join-Path $root $OutDir
Write-Host ">> dotnet build $proj ($Configuration)"
dotnet build $proj -c $Configuration -nologo
$exe = Join-Path $root "apps/play-client/bin/$Configuration/net48/LanqiaoPlay.exe"
if (-not (Test-Path $exe)) { throw "未找到构建产物: $exe" }
New-Item -ItemType Directory -Force -Path $out | Out-Null
Copy-Item $exe (Join-Path $out "LanqiaoPlay.exe") -Force
Write-Host ">> 完成: $(Join-Path $out 'LanqiaoPlay.exe')"
