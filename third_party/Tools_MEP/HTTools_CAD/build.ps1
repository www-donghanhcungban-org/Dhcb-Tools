<#
  Build HTTools (Release: net8.0-windows + net48) và đóng gói dist\HTTools.bundle
  Chạy:  powershell -ExecutionPolicy Bypass -File build.ps1
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dotnet = 'dotnet'
$proj = Join-Path $root 'src\HTTools\HTTools.csproj'

Write-Host "== Build Release (net8.0-windows + net48)"
& $dotnet build $proj -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Build lỗi - xem thông báo ở trên." }

$dist = Join-Path $root 'dist\HTTools.bundle'
New-Item -ItemType Directory -Force (Join-Path $dist 'Contents\Net8') | Out-Null
New-Item -ItemType Directory -Force (Join-Path $dist 'Contents\Net48') | Out-Null
Copy-Item (Join-Path $root 'src\HTTools\bin\Release\net8.0-windows\HTTools.dll') (Join-Path $dist 'Contents\Net8\HTTools.dll') -Force
Copy-Item (Join-Path $root 'src\HTTools\bin\Release\net48\HTTools.dll') (Join-Path $dist 'Contents\Net48\HTTools.dll') -Force
Copy-Item (Join-Path $root 'bundle\PackageContents.xml') (Join-Path $dist 'PackageContents.xml') -Force
Copy-Item (Join-Path $root 'bundle\CAI_DAT.bat') (Join-Path $root 'dist\CAI_DAT.bat') -Force
Copy-Item (Join-Path $root 'bundle\HUONG_DAN_CAI.txt') (Join-Path $root 'dist\HUONG_DAN_CAI.txt') -Force

Get-ChildItem $dist -Recurse -File | ForEach-Object { "{0,9}  {1}" -f $_.Length, $_.FullName.Substring($root.Length + 1) }
Write-Host "== Xong: $dist"
