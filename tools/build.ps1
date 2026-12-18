# 重新编译 GtaSub 主程序（.NET Framework 4.x 自带 csc）
# 用法： powershell -ExecutionPolicy Bypass -File tools\build.ps1 [-Out <输出exe路径>]
# 说明：没有第三方 NuGet / 原生依赖需要打包；DualSense 采集复用系统自带 WASAPI COM 互操作。
param(
    [string]$Out
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $Out) { $Out = Join-Path $root "GtaSub.exe" }
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) { throw "找不到 .NET Framework 4.x 编译器：$csc" }
$src = @(
    (Join-Path $root "GtaSub.cs"),
    (Join-Path $root "GtaSubUpdate.cs"),
    (Join-Path $root "uiexp\Theme2.cs"),
    (Join-Path $root "uiexp\UiTabs.cs"),
    (Join-Path $root "uiexp\UiScale.cs")
)
$args = @(
    "/nologo", "/unsafe", "/target:exe", "/optimize+", "/platform:x64",
    ("/out:" + $Out),
    "/r:System.Windows.Forms.dll", "/r:System.Drawing.dll", "/r:System.Web.Extensions.dll"
) + $src
& $csc @args
if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }
Write-Host ("已生成 " + $Out)
Get-Item -LiteralPath $Out | Select-Object FullName, Length, LastWriteTime
