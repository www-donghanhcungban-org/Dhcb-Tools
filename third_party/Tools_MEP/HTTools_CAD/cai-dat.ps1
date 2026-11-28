<#
  Cài HTTools cho AutoCAD 2020 trở lên (user hiện tại): chép dist\HTTools.bundle vào
  %APPDATA%\Autodesk\ApplicationPlugins\HTTools.bundle. Mở lại AutoCAD -> menu HT-... tự hiện trên thanh menubar.
  Chạy:  powershell -ExecutionPolicy Bypass -File cai-dat.ps1
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'dist\HTTools.bundle'
$dst = Join-Path $env:APPDATA 'Autodesk\ApplicationPlugins\HTTools.bundle'
$logf = Join-Path $root 'cai-dat.log'
function Say($s) { Write-Host $s; Add-Content -Path $logf -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + '  ' + $s) -Encoding UTF8 }

if (-not (Test-Path (Join-Path $src 'PackageContents.xml'))) { throw "Chưa build: chạy build.ps1 trước." }

# AutoCAD đang mở và đã nạp HTTools -> DLL bị khoá
$locked = $false
foreach ($p in (Get-Process acad -ErrorAction SilentlyContinue)) {
    try { if ($p.Modules | Where-Object { $_.FileName -like '*\HTTools.bundle\*' }) { $locked = $true } } catch {}
}
if ($locked) { Say "AutoCAD đang mở và đã nạp HTTools: lưu bản vẽ, đóng AutoCAD rồi chạy lại cai-dat.ps1."; exit 1 }

New-Item -ItemType Directory -Force (Join-Path $dst 'Contents\Net8') | Out-Null
New-Item -ItemType Directory -Force (Join-Path $dst 'Contents\Net48') | Out-Null
Copy-Item (Join-Path $src 'PackageContents.xml') (Join-Path $dst 'PackageContents.xml') -Force
Copy-Item (Join-Path $src 'Contents\Net8\HTTools.dll') (Join-Path $dst 'Contents\Net8\HTTools.dll') -Force
Copy-Item (Join-Path $src 'Contents\Net48\HTTools.dll') (Join-Path $dst 'Contents\Net48\HTTools.dll') -Force
$v = (Get-Item (Join-Path $dst 'Contents\Net8\HTTools.dll')).VersionInfo.FileVersion
Say "Đã cài HTTools $v vào $dst"
if (Get-Process acad -ErrorAction SilentlyContinue) { Say "AutoCAD đang mở: lưu bản vẽ, đóng và mở lại AutoCAD để nạp HTTools." }
