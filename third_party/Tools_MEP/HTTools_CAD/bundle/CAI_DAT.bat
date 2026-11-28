@echo off
chcp 65001 >nul
rem Cai HTTools cho AutoCAD 2020 tro len (nguoi dung hien tai). Dong AutoCAD truoc khi cai.
set "DST=%APPDATA%\Autodesk\ApplicationPlugins\HTTools.bundle"
tasklist /FI "IMAGENAME eq acad.exe" | find /I "acad.exe" >nul
if not errorlevel 1 (
  echo AutoCAD dang mo. Hay luu ban ve, dong AutoCAD roi chay lai file nay.
  pause
  exit /b 1
)
if not exist "%~dp0HTTools.bundle\PackageContents.xml" (
  echo Khong thay thu muc HTTools.bundle canh file nay.
  pause
  exit /b 1
)
xcopy "%~dp0HTTools.bundle" "%DST%\" /E /I /Y >nul
if errorlevel 1 (
  echo Cai dat LOI.
  pause
  exit /b 1
)
echo Da cai HTTools vao: %DST%
echo Mo AutoCAD: ribbon co them 2 tab HT_Home va HT_MEP.
pause
