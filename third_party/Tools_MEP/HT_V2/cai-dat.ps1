# HT v2 - CAI / GO cai vao Revit. Cai SONG SONG voi HTTools v1 (ten, GUID, thu muc rieng; khong dung HTTools.Revit.addin).
#   powershell -ExecutionPolicy Bypass -File cai-dat.ps1                    # cai 2022, 2024, 2026 tu bin\<nam>
#   powershell -ExecutionPolicy Bypass -File cai-dat.ps1 -Versions 2024
#   powershell -ExecutionPolicy Bypass -File cai-dat.ps1 -Go                # go: chuyen HT2.addin vao 0_CHO_XOA (khong xoa)
# Moi lan cai chep DLL vao thu muc MOI cai\<nam>\<ngay_gio> roi tro .addin vao do: Revit dang mo van giu DLL cu, lan mo sau nap ban moi.
# Ban cai cu (tru 2 ban moi nhat) chuyen vao 0_CHO_XOA - khong xoa vinh vien.
# 20/11 anh: hoan chinh ban 2024 truoc -> mac dinh chi cai 2024 (-Versions 2022,2024,2026 khi cac ban kia da thu dat)
param([string]$Versions = '2024', [switch]$Go)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$guid = '65ea35ce-dcea-4090-ac05-afda80241bd3'
# AppData THAT: phien Claude (MSIX) thay %APPDATA% ao -> di qua \\localhost\C$ khi co; nguoi dung chay tay thi %APPDATA% la that
$appThat = "\\localhost\C$\Users\$env:USERNAME\AppData\Roaming"
if (-not (Test-Path $appThat)) { $appThat = [Environment]::GetFolderPath('ApplicationData') }
$addinsGoc = Join-Path $appThat 'Autodesk\Revit\Addins'
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$choXoa = Join-Path $root '0_CHO_XOA'
if (-not (Test-Path $choXoa)) { New-Item -ItemType Directory -Path $choXoa | Out-Null }

foreach ($v in @($Versions -split '[,; ]+' | Where-Object { $_ })) {
    $thuMucAddin = Join-Path $addinsGoc $v
    $manifest = Join-Path $thuMucAddin 'HT2.addin'
    if ($Go) {
        if (Test-Path $manifest) { Move-Item -LiteralPath $manifest -Destination (Join-Path $choXoa "HT2_$v`_$stamp.addin"); Write-Host "  Revit $v : da go (HT2.addin -> 0_CHO_XOA)" }
        else { Write-Host "  Revit $v : chua cai" }
        continue
    }
    $bin = Join-Path $root "bin\$v"
    if (-not (Test-Path (Join-Path $bin 'HT2.Revit.dll'))) { Write-Host "  Revit $v : BO QUA - chua build (chay build.ps1)" -ForegroundColor Yellow; continue }
    if (-not (Test-Path $thuMucAddin)) { Write-Host "  Revit $v : BO QUA - may khong co $thuMucAddin" -ForegroundColor Yellow; continue }
    $dich = Join-Path $root "cai\$v\$stamp"
    New-Item -ItemType Directory -Path $dich -Force | Out-Null
    foreach ($t in 'HT2.Revit.dll', 'HT2.Revit.pdb', 'HT2.Core.dll', 'HT2.Core.pdb') {   # dung ten: khong bao gio chep bo thu HT2.Revit.Thu
        if (Test-Path (Join-Path $bin $t)) { Copy-Item -LiteralPath (Join-Path $bin $t) -Destination $dich }
    }
    if (Test-Path (Join-Path $bin 'Families')) { Copy-Item -LiteralPath (Join-Path $bin 'Families') -Destination $dich -Recurse }
    $dll = Join-Path $dich 'HT2.Revit.dll'
    $xml = @"
<?xml version="1.0" encoding="utf-8"?>
<RevitAddIns>
  <AddIn Type="Application">
    <Name>HT2</Name>
    <Assembly>$dll</Assembly>
    <AddInId>$guid</AddInId>
    <FullClassName>HT2.Revit.App</FullClassName>
    <VendorId>HT2</VendorId>
    <VendorDescription>HT v2 - tien ich MEP</VendorDescription>
  </AddIn>
</RevitAddIns>
"@
    [IO.File]::WriteAllText($manifest, $xml, (New-Object Text.UTF8Encoding($true)))
    Write-Host "  Revit $v : da cai -> $dich" -ForegroundColor Green
    # don ban cai cu: giu 2 ban moi nhat. Revit dang mo thi KHONG don: Revit mo tu truoc co the dang nap ban cu (DLL nap muon nhu HT2.Core
    # mat duong dan giua phien -> loi khi bam lenh); lan cai sau, luc Revit da dong, se don.
    $cu = @(Get-ChildItem -LiteralPath (Join-Path $root "cai\$v") -Directory | Sort-Object Name -Descending | Select-Object -Skip 2)
    if ($cu.Count -gt 0 -and @(Get-Process Revit -ErrorAction SilentlyContinue).Count -gt 0) {
        Write-Host "    Revit dang mo - de lai $($cu.Count) ban cai cu, lan cai sau (Revit da dong) se don."
        $cu = @()
    }
    foreach ($c in $cu) {
        try { Move-Item -LiteralPath $c.FullName -Destination (Join-Path $choXoa "cai_$v`_$($c.Name)") ; Write-Host "    ban cu $($c.Name) -> 0_CHO_XOA" }
        catch { Write-Host "    ban cu $($c.Name) dang bi Revit giu, de lai: $($_.Exception.Message)" }
    }
}
$rv = @(Get-Process Revit -ErrorAction SilentlyContinue)
if (-not $Go -and $rv.Count -gt 0) { Write-Host "Luu y: $($rv.Count) Revit dang mo - HT2 chi hien sau khi mo lai Revit." -ForegroundColor Yellow }
