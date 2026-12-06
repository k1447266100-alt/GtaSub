# GtaSub 增量更新器
#
# 作用：只把「变了的文件」拷/下下来，没变的一律跳过。字幕库、指纹索引（那些大 npy / sqlite）
#      每次更新只动其中一两个，用这个就不必重下 400 MB。
#
# 三种用法
#   1) 对方更新（本地源：U 盘、网盘同步目录、解压出来的新版目录）
#        .\updater.ps1 -Source "D:\新版\GtaSub"
#
#   2) 对方更新（HTTP 源，需要能访问一个直链目录）
#        .\updater.ps1 -Source "https://example.com/gtsub/manifest.json"
#      清单里的路径会拼到该 URL 所在目录下。
#
#   3) 自己发版：给当前安装目录生成清单（后面配合打包）
#        .\updater.ps1 -MakeManifest -Target "E:\xl\GtaSub" -Out "E:\xl\GtaSub\dist\manifest.json"
#
# 其它参数
#   -Target <目录>   要更新的本地目录，默认是本脚本所在目录
#   -WhatIf          只报告会改哪些文件，不落盘
#   -Force           大小相同也强制比哈希（默认大小不同才算变，快很多）

param(
    [string]$Source,
    [string]$Target = $PSScriptRoot,
    [switch]$MakeManifest,
    [string]$Out = "manifest.json",
    [switch]$WhatIf,
    [switch]$Force,
    [string[]]$Include = @("GtaSub.exe", "GameSub")
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

# 这些是本机运行产物，绝不能同步（否则会把对方的日志/配置覆盖掉）

function Test-Excluded([string]$rel) {
    $name = Split-Path $rel -Leaf
    # 日志在任何层级都不同步
    if ($name -like "*.log" -or $name -like "*.tmp" -or $name -like "*.part") { return $true }
    # 本机运行产物只在根目录，按相对路径判断，避免误伤 GameSub 里同名的素材
    if ($rel -notmatch '[\\/]') {
        if ($name -ieq "GtaSub.ini") { return $true }
        if ($name -like "*.png") { return $true }
    }
    return $false
}

function Get-Sha256([string]$path) {
    (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-Manifest([string]$root) {
    $files = [ordered]@{}
    foreach ($inc in $Include) {
        $p = Join-Path $root $inc
        if (Test-Path -LiteralPath $p -PathType Leaf) {
            $rel = $inc
            if (Test-Excluded $rel) { continue }
            $files[$rel] = [ordered]@{
                size   = (Get-Item -LiteralPath $p).Length
                sha256 = Get-Sha256 $p
            }
        }
        elseif (Test-Path -LiteralPath $p -PathType Container) {
            Get-ChildItem -LiteralPath $p -Recurse -File | ForEach-Object {
                $rel = $_.FullName.Substring($root.TrimEnd('\').Length + 1).Replace('\', '/')
                if (-not (Test-Excluded $rel)) {
                    $files[$rel] = [ordered]@{
                        size   = $_.Length
                        sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
                    }
                }
            }
        }
    }
    return $files
}

function Get-Remote([string]$url, [string]$dest) {
    $dir = Split-Path $dest -Parent
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    $tmp = "$dest.part"
    Invoke-WebRequest -Uri $url -OutFile $tmp -UseBasicParsing
    Move-Item -LiteralPath $tmp -Destination $dest -Force
}

# ---------------- 生成清单 ----------------
if ($MakeManifest) {
    if (-not (Test-Path -LiteralPath $Target)) { throw "目录不存在: $Target" }
    $files = Get-Manifest $Target
    $ver = "unknown"
    $ini = Join-Path $Target "GtaSub.ini"
    if (Test-Path -LiteralPath $ini) {
        $m = Select-String -LiteralPath $ini -Pattern '^version=(.+)$'
        if ($m) { $ver = $m.Matches[0].Groups[1].Value.Trim() }
    }
    $doc = [ordered]@{
        tool     = "GtaSub"
        version  = $ver
        built    = (Get-Date).ToString("yyyy-MM-ddTHH:mm:sszzz")
        includes = $Include
        files    = $files
    }
    $json = $doc | ConvertTo-Json -Depth 6
    [IO.File]::WriteAllText($Out, $json, (New-Object Text.UTF8Encoding($false)))
    $total = ($files.Values | Measure-Object -Property size -Sum).Sum
    Write-Host ("清单已生成: {0}" -f $Out)
    Write-Host ("  文件 {0} 个，合计 {1:N1} MB" -f $files.Count, ($total / 1MB))
    exit 0
}

# ---------------- 执行更新 ----------------
if (-not $Source) { throw "缺少 -Source（本地目录，或 manifest.json 的 URL）" }
if (-not (Test-Path -LiteralPath $Target)) { throw "目标目录不存在: $Target" }

$remoteBase = $null
$manifest = $null

if ($Source -match '^https?://') {
    Write-Host "拉取清单: $Source"
    $json = (Invoke-WebRequest -Uri $Source -UseBasicParsing).Content
    $manifest = $json | ConvertFrom-Json
    $remoteBase = $Source.Substring(0, $Source.LastIndexOf('/') + 1)
}
else {
    if (-not (Test-Path -LiteralPath $Source)) { throw "源目录不存在: $Source" }
    $mf = Join-Path $Source "manifest.json"
    if (Test-Path -LiteralPath $mf) {
        $manifest = Get-Content -LiteralPath $mf -Raw -Encoding UTF8 | ConvertFrom-Json
    }
    else {
        Write-Host "源目录没有 manifest.json，现场扫描（会稍慢）..."
        $files = Get-Manifest $Source
        $manifest = [pscustomobject]@{ files = $files }
    }
}

$entries = @()
if ($manifest.files -is [System.Management.Automation.PSCustomObject]) {
    foreach ($p in $manifest.files.PSObject.Properties) {
        $entries += [pscustomobject]@{ rel = $p.Name; size = $p.Value.size; sha256 = $p.Value.sha256 }
    }
}
elseif ($manifest.files -is [System.Collections.IDictionary]) {
    foreach ($k in $manifest.files.Keys) {
        $v = $manifest.files[$k]
        $entries += [pscustomobject]@{ rel = $k; size = $v.size; sha256 = $v.sha256 }
    }
}

if ($entries.Count -eq 0) { throw "清单里没有文件条目" }

$chk = 0; $same = 0; $changed = 0; $bytes = 0
$t0 = Get-Date
foreach ($e in $entries) {
    $chk++
    $rel = $e.rel.Replace('/', '\')
    $dst = Join-Path $Target $rel
    $need = $true
    if (Test-Path -LiteralPath $dst -PathType Leaf) {
        $li = Get-Item -LiteralPath $dst
        if (-not $Force -and $li.Length -ne $e.size) { $need = $true }
        else {
            $need = ((Get-FileHash -LiteralPath $dst -Algorithm SHA256).Hash.ToLowerInvariant() -ne $e.sha256)
        }
    }
    if (-not $need) { $same++; continue }

    $changed++
    $bytes += [int64]$e.size
    Write-Host ("  更新 {0}  ({1:N2} MB)" -f $rel, ($e.size / 1MB)) -ForegroundColor Yellow
    if ($WhatIf) { continue }

    if ($remoteBase) {
        Get-Remote ($remoteBase + $rel.Replace('\', '/')) $dst
    }
    else {
        $src = Join-Path $Source $rel
        if (-not (Test-Path -LiteralPath $src)) { Write-Warning "源里缺这个文件，跳过: $rel"; continue }
        $dir = Split-Path $dst -Parent
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
        # 先写 .part 再改名：中途断了不会留下半截文件
        Copy-Item -LiteralPath $src -Destination "$dst.part" -Force
        Move-Item -LiteralPath "$dst.part" -Destination $dst -Force
    }
    if (($chk % 200) -eq 0) { Write-Host ("  ...已检查 {0}/{1}" -f $chk, $entries.Count) }
}

$sec = [int]((Get-Date) - $t0).TotalSeconds
Write-Host ""
Write-Host ("完成：检查 {0} 个文件，更新 {1} 个（{2:N1} MB），跳过 {3} 个未变，用时 {4}s" -f `
        $chk, $changed, ($bytes / 1MB), $same, $sec) -ForegroundColor Green
if ($WhatIf -and $changed -gt 0) { Write-Host "（-WhatIf 模式，没真的写盘）" }
if ($changed -gt 0) { Write-Host "提示：如果 GtaSub 正在运行，退出后重开一次，新文件才生效。" }