# GameSub 前端性能补丁：把 radio / music / npc / police 四路共用的 stock Analyzer
# 换成引擎自带的 native 快分析器（gs_peak_prune + gs_peak_pair），并缓存高斯窗。
# 指纹结果逐位一致（480 窗 + 真实库对拍 0 差异），单 tick 前端耗时约降到 1/3。
#
# 用法：
#   .\apply-perf-patch.ps1 -Status    查看当前状态
#   .\apply-perf-patch.ps1 -Apply     打补丁（Veyra 升级覆盖后需重打）
#   .\apply-perf-patch.ps1 -Revert    还原成官方实现
param(
  [switch]$Apply,
  [switch]$Revert,
  [switch]$Status
)

$ErrorActionPreference = 'Stop'
$root = 'E:\xl\Veyra-2.2.4\GameSub\app\gamesub'
$fp = Join-Path $root 'fingerprint.py'
$pp = Join-Path $root 'police_fingerprint.py'
$utf8 = New-Object System.Text.UTF8Encoding $false

function Read-Text($p) { [System.IO.File]::ReadAllText($p, [System.Text.Encoding]::UTF8) }
function Write-Text($p, $s) { [System.IO.File]::WriteAllText($p, $s, $utf8) }

function Get-State {
  $s = Read-Text $fp
  if ($s -match 'self\.an=fast_analyzer\(cfg\.density\)') { return 'patched' }
  return 'stock'
}

function Show-Status {
  $state = Get-State
  "fingerprint.py      : $state"
  $st = if ((Read-Text $pp) -match '_gauss\(len\(threshold\)\)') { 'gauss cached' } else { 'stock' }
  "police_fingerprint  : $st"
  "备份               : " + ((Test-Path "$fp.bak-perf") -and (Test-Path "$pp.bak-perf"))
  "引擎需重启后生效    : 是（重启 GtaSub）"
}

if ($Status -or (-not $Apply -and -not $Revert)) { Show-Status; return }

if ($Revert) {
  if ((Test-Path "$fp.bak-perf") -and (Test-Path "$pp.bak-perf")) {
    Copy-Item "$fp.bak-perf" $fp -Force
    Copy-Item "$pp.bak-perf" $pp -Force
    "已还原为官方 stock 实现"
  } else { "没有备份文件，无法安全还原；可从 Veyra 升级包重取 $fp" }
  Show-Status
  return
}

if ($Apply) {
  if ((Get-State) -eq 'patched') { "已经打过补丁，无需重复"; Show-Status; return }
  # 每次对"官方原始文件"打补丁都刷新备份：Veyra 升级会覆盖这两个 .py，
  # 升级后重新 Apply 时备份必须对准新版本，否则 -Revert 会把新版本还原成旧版本。
  Copy-Item $fp "$fp.bak-perf" -Force
  Copy-Item $pp "$pp.bak-perf" -Force
  $engineRoot = Split-Path (Split-Path $root -Parent) -Parent
  "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')  备份自 $engineRoot" |
    Set-Content "$root\.perf-patch-backup.txt" -Encoding UTF8

  $s = Read-Text $fp
  $s = $s.Replace('        self.an=Analyzer(cfg.density)',
                  "        from .police_fingerprint import fast_analyzer`r`n        self.an=fast_analyzer(cfg.density)")
  $s = $s.Replace('        self.overlap_an=Analyzer(cfg.overlap_density) if cfg.overlap_density>cfg.density else None',
                  '        self.overlap_an=fast_analyzer(cfg.overlap_density) if cfg.overlap_density>cfg.density else None')
  Write-Text $fp $s

  $t = Read-Text $pp
  if ($t -notmatch 'def _gauss') {
    $anchor = '        def _decaying_threshold_fwd_prune(self, sgram, a_dec):'
    $helper = "        def _gauss(self, n):`r`n" +
              "            g = getattr(self, '_gauss_cache', None)`r`n" +
              "            if g is None or len(g) != 2 * n + 1:`r`n" +
              "                g = np.exp(-.5 * (np.arange(-n, n + 1) / self.f_sd) ** 2)`r`n" +
              "                self._gauss_cache = g`r`n" +
              "            return g`r`n`r`n"
    $t = $t.Replace($anchor, $helper + $anchor)
  }
  $t = $t.Replace('            gaussian = np.exp(-.5 * (np.arange(-len(threshold), len(threshold) + 1) / self.f_sd) ** 2)',
                  '            gaussian = self._gauss(len(threshold))')
  Write-Text $pp $t
  "补丁已应用，重启 GtaSub 生效"
  Show-Status
}