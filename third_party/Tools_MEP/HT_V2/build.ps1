# HT v2 - build + chay unit test. CHAY LAN LUOT, uu tien thap, 1 node MSBuild (luat nhiet may: <= 90 C).
#   powershell -ExecutionPolicy Bypass -File build.ps1                 # test Core + build Revit 2024 (ban dang lam cho hoan chinh)
#   powershell -ExecutionPolicy Bypass -File build.ps1 -Versions 2022,2024,2026   # khi 2024 da hoan chinh moi mo rong ban khac
#   powershell -ExecutionPolicy Bypass -File build.ps1 -ChiThu         # chi unit test Core (khong build Revit)
#   powershell -ExecutionPolicy Bypass -File build.ps1 -BoThu          # bo unit test
# In ra: dong TONG + dong LOI (khong in dong dat). Log day du: build-log\
# 20/11 anh: "build 1 ban hoan chinh truoc, roi tinh ap dung cho cac ban khac sau" -> mac dinh CHI 2024.
# 20/11 23:12 anh: "khong can gioi han nhiet do, toi da gioi han xung nhip roi" -> mac dinh KHONG cho nhiet (-NhietToiDa 85 de bat lai).
param([string]$Versions = '2024', [switch]$ChiThu, [switch]$BoThu, [int]$NhietToiDa = 0)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dn = 'dotnet'
if (-not (Test-Path $dn)) { $dn = 'dotnet' }
$logDir = Join-Path $root 'build-log'
if (-not (Test-Path $logDir)) { New-Item -ItemType Directory -Path $logDir | Out-Null }
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch { Write-Host "  (khong ha duoc uu tien tien trinh: $($_.Exception.Message))" }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

function Get-NhietCpu {
    # 1) LibreHardwareMonitor (CLAUDE_LAM_VIEC\LHM_NHIET_NHAN) - nhiet tung nhan, lay max; 2) du phong: WMI thermal zone
    $app = (Join-Path $root '..\LHM_NHIET_NHAN\app')
    $f = Get-ChildItem -LiteralPath $app -Filter 'LibreHardwareMonitorLog-*.csv' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($f -and ((Get-Date) - $f.LastWriteTime).TotalSeconds -lt 30) {
        $fs = [IO.File]::Open($f.FullName, 'Open', 'Read', 'ReadWrite')
        try {
            $sr = New-Object IO.StreamReader($fs)
            $hdr = ($sr.ReadLine() -split ',') | ForEach-Object { $_ -replace '"', '' }
            $cols = @(); for ($i = 0; $i -lt $hdr.Count; $i++) { if ($hdr[$i] -match '^/intelcpu/0/temperature/[2-9]$') { $cols += $i } }
            $len = $fs.Length; $fs.Seek([Math]::Max(0, $len - 16384), 'Begin') | Out-Null
            $sr.DiscardBufferedData()
            $tail = $sr.ReadToEnd() -split "`n" | Where-Object { $_.Trim() } | Select-Object -Last 1
            $v = $tail -split ','
            $mx = -1.0
            foreach ($c in $cols) { $x = 0.0; if ($c -lt $v.Count -and [double]::TryParse(($v[$c] -replace '"', ''), [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$x)) { if ($x -gt $mx) { $mx = $x } } }
            if ($mx -gt 0) { return [int]$mx }
        } finally { $fs.Dispose() }
    }
    try { return [int](((Get-CimInstance Win32_PerfFormattedData_Counters_ThermalZoneInformation -ErrorAction Stop | Measure-Object Temperature -Maximum).Maximum) - 273) } catch { return -1 }
}

function Wait-MayNguoi([string]$buoc) {
    if ($NhietToiDa -le 0) { return }
    for ($k = 0; $k -lt 24; $k++) {
        $t = Get-NhietCpu
        if ($t -lt 0 -or $t -le $NhietToiDa) { return }
        if ($k -eq 0) { Write-Host "  [$buoc] CPU $t C > $NhietToiDa C - cho may nguoi..." }
        Start-Sleep -Seconds 5
    }
    throw "CPU van nong sau 2 phut ($(Get-NhietCpu) C) - dung build de bao ve may."
}

function Invoke-Buoc([string]$ten, [string[]]$arg) {
    Wait-MayNguoi $ten
    $log = Join-Path $logDir ($ten + '.log')
    $sw = [Diagnostics.Stopwatch]::StartNew()
    # PS 5.1: dong stderr cua dotnet (vd test [FAIL]) thanh loi dung script khi ErrorActionPreference = Stop -> tam 'Continue'
    $eapCu = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    & $dn @arg *> $log
    $code = $LASTEXITCODE
    $ErrorActionPreference = $eapCu
    $sw.Stop()
    $txt = Get-Content -LiteralPath $log -ErrorAction SilentlyContinue
    $loi = @($txt | Where-Object { $_ -match ': error |\[FAIL\]|Failed!|error MSB|error NU' } | Select-Object -Unique)
    $tg = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
    $tn = Get-NhietCpu
    if ($code -ne 0 -or $loi.Count -gt 0) {
        Write-Host "  LOI $ten ($tg s, CPU $tn C):" -ForegroundColor Red
        $loi | Select-Object -First 25 | ForEach-Object { Write-Host "    $_" }
        if ($loi.Count -eq 0) { $txt | Select-Object -Last 15 | ForEach-Object { Write-Host "    $_" } }
        return $false
    }
    $tong = @($txt | Where-Object { $_ -match '(Passed!|Total tests|Tong|warn)' } | Select-Object -Last 2) -join ' | '
    Write-Host "  OK  $ten ($tg s, CPU $tn C) $tong" -ForegroundColor Green
    return $true
}

$swAll = [Diagnostics.Stopwatch]::StartNew()
$hong = @()
$common = @('-nologo', '-v', 'minimal', '-m:1', '-nodeReuse:false', '-p:UseSharedCompilation=false')

if (-not $BoThu) {
    $ok = Invoke-Buoc 'test-core' (@('test', (Join-Path $root 'tests\HT2.Core.Tests\HT2.Core.Tests.csproj'), '-c', 'Release') + $common)
    if (-not $ok) { $hong += 'test-core' }
}
if (-not $ChiThu) {
    foreach ($v in @($Versions -split '[,; ]+' | Where-Object { $_ })) {
        $ok = Invoke-Buoc "revit-$v" (@('build', (Join-Path $root 'src\HT2.Revit\HT2.Revit.csproj'), '-c', 'Release', "-p:RevitVersion=$v") + $common)
        if (-not $ok) { $hong += "revit-$v"; continue }
        # bo thu trong Revit (DLL rieng -> bin\<nam>_thu, khong bao gio cai cho nguoi dung)
        $ok = Invoke-Buoc "thu-$v" (@('build', (Join-Path $root 'src\HT2.Revit.Thu\HT2.Revit.Thu.csproj'), '-c', 'Release', "-p:RevitVersion=$v") + $common)
        if (-not $ok) { $hong += "thu-$v" }
    }
}
$swAll.Stop()
$tgAll = [Math]::Round($swAll.Elapsed.TotalSeconds, 1)
if ($hong.Count -gt 0) { Write-Host "TONG: LOI $($hong -join ', ') ($tgAll s)" -ForegroundColor Red; exit 1 }
Write-Host "TONG: DAT ($tgAll s). DLL: $root\bin\<nam>\HT2.Revit.dll" -ForegroundColor Green
