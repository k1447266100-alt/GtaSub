# 模块化打包：只把「这次变了的那一块」打成 zip 发出去
#
#   .\打包模块.ps1 -Module core            程序本体（exe + ini + 说明 + 源码），约 100 KB
#   .\打包模块.ps1 -Module app             引擎代码（app / ui / resources.json / engine.json），约 1 MB
#   .\打包模块.ps1 -Module radio           电台字幕+指纹库，约 60 MB
#   .\打包模块.ps1 -Module music           音乐歌词+指纹库，约 62 MB
#   .\打包模块.ps1 -Module libs            Python 依赖，约 262 MB（很少动）
#   .\打包模块.ps1 -Module runtime         Python 运行时，约 21 MB（基本不动）
#   .\打包模块.ps1 -Module all             整包（首次分发用），约 184 MB
#
# 常用的几种情况
#   · 只是改了 GtaSub 程序          → -Module core（99 KB，对方只覆盖 exe）
#   · Veyra 更新了歌曲库            → -Module music（62 MB）
#   · Veyra 更新了电台/新闻台词     → -Module radio（60 MB）
#   · 引擎识别算法更新              → -Module app（1 MB）
#
# 参数
#   -Ver  <版本号>     打进文件名，默认取 dist\stage\GtaSub.ini 里的 version
#   -GameSub <路径>    默认 E:\xl\Veyra-2.2.4\GameSub
#   -OutDir <路径>     默认 E:\xl\GtaSub\dist
#   -DryRun            只打印会打什么，不执行

param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("core", "app", "radio", "music", "libs", "runtime", "all")]
    [string]$Module,
    [string]$Ver,
    [string]$GameSub = "E:\xl\Veyra-2.2.4\GameSub",
    [string]$OutDir = "E:\xl\GtaSub\dist",
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression.FileSystem   # 用 .NET 打包：条目名 UTF-8、不带 './' 前缀，Windows 资源管理器才能正常打开
$stamp = (Get-Date).ToString("yyyyMMdd")

if (-not $Ver) {
    $ini = Join-Path $OutDir "stage\GtaSub.ini"
    if (Test-Path -LiteralPath $ini) {
        $m = Select-String -LiteralPath $ini -Pattern '^version=(.+)$'
        $Ver = if ($m) { $m.Matches[0].Groups[1].Value.Trim() } else { "1.0" }
    }
    else { $Ver = "1.0" }
}

function Pack([string]$srcPath, [string]$zipPath, [string]$note) {
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    Write-Host ("打包 {0}  ←  {1}" -f (Split-Path $zipPath -Leaf), $note)
    if ($DryRun) { Write-Host "  (DryRun，未执行)"; return }
    $parent = Split-Path $srcPath -Parent
    $leaf = Split-Path $srcPath -Leaf
    # 不要用 tar.exe -a：它写出的 zip 条目是 './xxx' 且文件名按 GBK 存，资源管理器会显示空包
    # 用 Python 打包：条目名写 UTF-8 并置 bit 11；.NET 的 CreateFromDirectory 不置位，
    # 百度网盘/资源管理器一解压，中文名（说明-引擎包.txt 之类）就成乱码。
    & python -X utf8 (Join-Path $PSScriptRoot 'zip_utf8.py') $srcPath $zipPath

    $mb = (Get-Item -LiteralPath $zipPath).Length / 1MB
    Write-Host ("  完成 {0:N1} MB  {1}" -f $mb, $zipPath) -ForegroundColor Green
}

switch ($Module) {
    "core" {
        $stage = Join-Path $OutDir "stage"
        if (-not (Test-Path -LiteralPath (Join-Path $stage "GtaSub.exe"))) { throw "缺少 $stage 里的 GtaSub.exe，先跑一次打包准备" }
        # 只刷 exe；stage 里的 GtaSub.ini 是「空路径模板」，绝不能拿本机 ini 覆盖
        Copy-Item 'E:\xl\GtaSub\GtaSub.exe' $stage -Force
        Copy-Item 'E:\xl\GtaSub\GtaSub.cs' (Join-Path $stage "源码") -Force -ErrorAction SilentlyContinue
        Copy-Item 'E:\xl\GtaSub\README.md' $stage -Force -ErrorAction SilentlyContinue
        # 内容直接铺在压缩包根目录：对方解压到 D:\GtaSub 就是成品目录，不会多套一层 stage\
        $zipPath = Join-Path $OutDir ("GtaSub_v{0}.zip" -f $Ver)
        if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
        Write-Host ("打包 {0}  ←  主程序 {1}" -f (Split-Path $zipPath -Leaf), $Ver)
        if (-not $DryRun) {
            & python -X utf8 (Join-Path $PSScriptRoot 'zip_utf8.py') $stage $zipPath

            Write-Host ("  完成 {0:N1} KB  {1}" -f ((Get-Item -LiteralPath $zipPath).Length / 1KB), $zipPath) -ForegroundColor Green
        } else { Write-Host "  (DryRun，未执行)" }
    }
    "app" {
        $tmp = Join-Path $env:TEMP ("gs_pack_app_{0}" -f $stamp)
        if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
        New-Item -ItemType Directory -Force -Path $tmp | Out-Null
        Copy-Item (Join-Path $GameSub "app") $tmp -Recurse
        Copy-Item (Join-Path $GameSub "ui") $tmp -Recurse -ErrorAction SilentlyContinue
        Copy-Item (Join-Path $GameSub "resources.json") $tmp -ErrorAction SilentlyContinue
        Copy-Item (Join-Path $GameSub "engine.json") $tmp -ErrorAction SilentlyContinue
        Get-ChildItem $tmp -Recurse -Directory -Filter "__pycache__" | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
        Pack $tmp (Join-Path $OutDir ("GameSub_app_{0}_{1}.zip" -f $Ver, $stamp)) "引擎代码"
        Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
    }
    "radio" { Pack (Join-Path $GameSub "radio") (Join-Path $OutDir ("GameSub_radio_{0}.zip" -f $stamp)) "电台库" }
    "music" { Pack (Join-Path $GameSub "music") (Join-Path $OutDir ("GameSub_music_{0}.zip" -f $stamp)) "音乐库" }
    "libs" { Pack (Join-Path $GameSub "libs") (Join-Path $OutDir ("GameSub_libs_{0}.zip" -f $stamp)) "Python 依赖" }
    "runtime" { Pack (Join-Path $GameSub "runtime") (Join-Path $OutDir ("GameSub_runtime_{0}.zip" -f $stamp)) "Python 运行时" }
    "all" { Pack $GameSub (Join-Path $OutDir ("GameSub_full_{0}.zip" -f $stamp)) "整包（首次分发）" }
}

Write-Host ""
Write-Host "发出去时在说明里写清这两句就行：" -ForegroundColor Cyan
Write-Host "  1) 解压覆盖到 GtaSub 目录，不要动 GtaSub.ini"
Write-Host "  2) 覆盖前先退出正在运行的 GtaSub"