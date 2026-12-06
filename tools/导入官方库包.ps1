# 导入官方四库包（LocalizationPlus-Database-*.zip）
#
# 官方包的结构是 GameSub/radio、GameSub/music、GameSub/npc、GameSub/police，
# 这个脚本负责：校验 → 逐文件比对（新增/变化/相同）→ 备份旧库 → 覆盖 → 检查 resources.json 有没有把这几个库打开。
#
# 只检查不改动（默认）：
#   .\导入官方库包.ps1 -Zip "C:\...\LocalizationPlus-Database-Radio-2026.12.06.zip","C:\...\...Music...zip"
#
# 真的装进去：
#   .\导入官方库包.ps1 -Zip <四个包> -Apply
#
# 参数
#   -Target   GameSub 目录，默认 E:\xl\Veyra-2.2.4\GameSub
#   -Ver      版本标签，只用来写日志和备份目录名
#   -Apply    不传则只报告
#   -NoBackup 覆盖前不备份（不建议）
#   -StopApp  覆盖前自动结束正在运行的 GtaSub（它会占着库文件）

param(
    [Parameter(Mandatory = $true)][string[]]$Zip,
    [string]$Target = "E:\xl\Veyra-2.2.4\GameSub",
    [string]$Ver = "",
    [switch]$Apply,
    [switch]$NoBackup,
    [switch]$StopApp
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
if (-not (Test-Path -LiteralPath $Target)) { throw "目标不是目录: $Target" }
if (-not $Ver) { $Ver = (Get-Date).ToString("yyyyMMdd") }

$tmp = Join-Path ([IO.Path]::GetTempPath()) ("veyra-import-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Force -Path $tmp | Out-Null

try {
    # ---------- 1. 校验 + 解压 ----------
    foreach ($z in $Zip) {
        if (-not (Test-Path -LiteralPath $z)) { throw "找不到压缩包: $z" }
        $h = (Get-FileHash -LiteralPath $z -Algorithm SHA256).Hash.ToLowerInvariant()
        Write-Host ("{0}" -f (Split-Path $z -Leaf))
        Write-Host ("  SHA256 {0}  {1:N1} MB" -f $h, ((Get-Item -LiteralPath $z).Length / 1MB))
        $mark = "sha_" + (Split-Path $z -Leaf)
        $sum = Join-Path (Split-Path $z -Parent) "SHA256SUMS.txt"
        if (Test-Path -LiteralPath $sum) {
            $line = Select-String -LiteralPath $sum -SimpleMatch (Split-Path $z -Leaf) | Select-Object -First 1
            if ($line) {
                $want = ($line.Line -split '\s+')[0].ToLowerInvariant()
                if ($want -eq $h) { Write-Host "  校验：与 SHA256SUMS.txt 一致" -ForegroundColor Green }
                else { Write-Host "  校验：和 SHA256SUMS.txt 不一致，别用这个包！" -ForegroundColor Red }
            }
        }
        Write-Host "  解压…"
        Expand-Archive -LiteralPath $z -DestinationPath $tmp -Force
    }

    # ---------- 2. 找 GameSub 根 ----------
    $root = $null
    # 用枚举出来的 FullName 作为根（8.3 短路径的 %TEMP% 会和实际问题路径对不上，导致长度算错）
    $gsDir = Get-ChildItem -LiteralPath $tmp -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -eq "GameSub" } | Select-Object -First 1
    if ($gsDir) { $root = $gsDir.FullName }
    else {
        $hit = Get-ChildItem $tmp -Directory -Recurse -Depth 2 |
            Where-Object { (Test-Path (Join-Path $_.FullName "radio")) -or (Test-Path (Join-Path $_.FullName "music")) -or
                           (Test-Path (Join-Path $_.FullName "npc")) -or (Test-Path (Join-Path $_.FullName "police")) } |
            Select-Object -First 1
        if ($hit) { $root = $hit.FullName }
    }
    if (-not $root) { throw "压缩包里没找到 GameSub/radio|music|npc|police 结构" }

    # ---------- 3. 逐文件比对 ----------
    $plan = @()          # 待覆盖文件
    $sameCount = 0; $sameBytes = 0
    Write-Host ""
    Write-Host "对比目标：$Target"
    $mods = Get-ChildItem $root -Directory | Where-Object { $_.Name -in @("radio", "music", "npc", "police") }
    foreach ($m in $mods) {
        $add = 0; $chg = 0; $sm = 0; $bytes = 0
        foreach ($f in Get-ChildItem $m.FullName -Recurse -File) {
            $rel = $f.FullName.Substring($root.Length + 1)
            $dst = Join-Path $Target $rel
            if (-not (Test-Path -LiteralPath $dst -PathType Leaf)) { $add++; $bytes += $f.Length; $plan += ,@($f.FullName, $rel); continue }
            $d = Get-Item -LiteralPath $dst
            if ($d.Length -ne $f.Length) { $chg++; $bytes += $f.Length; $plan += ,@($f.FullName, $rel); continue }
            if ((Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $dst -Algorithm SHA256).Hash) {
                $chg++; $bytes += $f.Length; $plan += ,@($f.FullName, $rel)
            }
            else { $sm++; $sameBytes += $f.Length }
        }
        $sameCount += $sm
        $status = if ($add + $chg -eq 0) { "已是最新" } else { "需更新" }
        Write-Host ("  {0,-8} 新增 {1,3}  变化 {2,3}  相同 {3,3}  需写入 {4,7:N1} MB   {5}" -f `
                $m.Name, $add, $chg, $sm, ($bytes / 1MB), $status) -ForegroundColor $(if ($add + $chg -eq 0) { "Green" } else { "Yellow" })
    }

    # 包里的 resources.json / 还原清单
    $extra = @("resources.json", "prepare-ready.txt", "prepare-needed.txt", ".distribution")
    $extraFound = @()
    foreach ($e in $extra) {
        $p = Join-Path $root $e
        if (Test-Path -LiteralPath $p) { $extraFound += $e }
    }
    if ($extraFound.Count) { Write-Host ("  包内另含: " + ($extraFound -join ", ")) -ForegroundColor Cyan }
    else { Write-Host "  包内没有 resources.json（这个包只放库目录）" }
    Write-Host ""
    Write-Host ("合计：需写入 {0} 个文件，{1:N1} MB；相同 {2} 个文件跳过" -f $plan.Count, (($plan | ForEach-Object { (Get-Item -LiteralPath $_[0]).Length } | Measure-Object -Sum).Sum / 1MB), $sameCount)

    if (-not $Apply) {
        Write-Host ""
        Write-Host "只是检查，没动文件。确认无误后加 -Apply 执行。" -ForegroundColor Yellow
        return
    }
    if ($plan.Count -eq 0 -and $extraFound.Count -eq 0) { Write-Host "已经是最新，无需覆盖。" -ForegroundColor Green; return }

    # ---------- 4. 执行 ----------
    if ($StopApp) {
        Get-Process GtaSub -ErrorAction SilentlyContinue | Stop-Process -Force
        Write-Host "已结束 GtaSub 进程"
        Start-Sleep -Milliseconds 700
    }
    elseif (Get-Process GtaSub -ErrorAction SilentlyContinue) {
        Write-Host "警告：GtaSub 正在运行，库文件可能被占用。建议先退出，或加 -StopApp。" -ForegroundColor Yellow
    }

    $stamp = Get-Date -Format "yyyyMMdd-HHmmss"
    if (-not $NoBackup) {
        $bk = Join-Path (Split-Path $Target -Parent) ("GameSub-backup-" + $stamp)
        New-Item -ItemType Directory -Force -Path $bk | Out-Null
        foreach ($m in $mods) {
            $old = Join-Path $Target $m.Name
            if (Test-Path -LiteralPath $old) { Move-Item -LiteralPath $old -Destination (Join-Path $bk $m.Name) -Force }
        }
        $tj = Join-Path $Target "resources.json"
        if (Test-Path -LiteralPath $tj) { Copy-Item -LiteralPath $tj -Destination (Join-Path $bk "resources.json") -Force }
        Write-Host ("旧库已备份到 {0}" -f $bk) -ForegroundColor Green
    }

    foreach ($m in $mods) {
        $dstDir = Join-Path $Target $m.Name
        New-Item -ItemType Directory -Force -Path $dstDir | Out-Null
        Copy-Item -Path (Join-Path $m.FullName "*") -Destination $dstDir -Recurse -Force
        Write-Host ("  已写入 {0}\" -f $m.Name)
    }
    # resources.json 用新的；.distribution / prepare-*.txt 按官方说明保留已有的
    $rj = Join-Path $root "resources.json"
    if (Test-Path -LiteralPath $rj) {
        Copy-Item -LiteralPath $rj -Destination (Join-Path $Target "resources.json") -Force
        Write-Host "  已更新 resources.json"
    }
    foreach ($keep in @(".distribution", "prepare-needed.txt", "prepare-ready.txt")) {
        $s = Join-Path $root $keep
        $d = Join-Path $Target $keep
        if ((Test-Path -LiteralPath $s) -and -not (Test-Path -LiteralPath $d)) {
            Copy-Item -LiteralPath $s -Destination $d -Recurse -Force
            Write-Host ("  已补入 {0}" -f $keep)
        }
    }

    # ---------- 5. 检查 resources.json 与目录是否对得上 ----------
    $rjson = Join-Path $Target "resources.json"
    if (Test-Path -LiteralPath $rjson) {
        $cfg = Get-Content -LiteralPath $rjson -Raw -Encoding UTF8 | ConvertFrom-Json
        Write-Host ""
        Write-Host "resources.json 里启用的库："
        foreach ($r in $cfg.resources) {
            $dbPath = Join-Path $Target ($r.database -replace '/', '\')
            $ok = if (Test-Path -LiteralPath $dbPath) { "目录在" } else { "缺文件！" }
            Write-Host ("  {0,-8} enabled={1,-5} {2}" -f $r.id, $r.enabled, $ok) -ForegroundColor $(if ($ok -eq "目录在") { "Green" } else { "Red" })
        }
        Write-Host "  注意：引擎只加载这里列出的库；目录存在但没列出＝不会生效。"
    }
    else {
        Write-Host "警告：目标里没有 resources.json，GtaSub 会退回去用 --db/--config 单库模式！" -ForegroundColor Red
    }

    Write-Host ""
    Write-Host "完成。官方说明：首次启动会解压/还原警频资源，安装盘至少预留 12 GiB。" -ForegroundColor Cyan
    Write-Host "GtaSub 这边不用改任何配置，重启一次就会按新的 resources.json 加载。" -ForegroundColor Cyan
}
finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}