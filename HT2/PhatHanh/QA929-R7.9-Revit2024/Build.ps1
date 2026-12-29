param([string]$Mode="all")
$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
$sdk="$HOME\Desktop\GPT\HT2_NGHIEM_THU_CAD_TANG6\dotnet_sdk"
$fx="C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$cad="C:\Program Files\Autodesk\AutoCAD 2026"
function Build-Module($out,$refs,$files){
 $opts=@('/nologo','/nostdlib','/parallel-','/deterministic+','/optimize+','/platform:x64','/codepage:65001',"/out:$out")
 if($out.EndsWith('.dll')){$opts+='/target:library'}
 if($out -eq "Trial.exe"){$opts+="/main:HT2.Issue.Trial"}
 if($out.StartsWith("HT2.Issue")){$opts+="/resource:Issue.png,issue.png";$opts+="/resource:PatchPages.py,patch.py";$opts+="/resource:PdfRuntime.txt,runtime.txt"}
 $opts+=@($refs|ForEach-Object {"/r:$_"})
 & "$sdk\dotnet.exe" "$sdk\sdk\10.0.403\Roslyn\bincore\csc.dll" @opts @files
 if($LASTEXITCODE){throw "Build $out"}
 "$out OK"
}
$refs=@("mscorlib","System","System.Core","System.Drawing","System.Windows.Forms","System.Runtime","System.Runtime.WindowsRuntime","System.Runtime.InteropServices.WindowsRuntime","WPF\PresentationCore","WPF\WindowsBase","WPF\PresentationFramework")|ForEach-Object {"$fx\$_.dll"}
$refs+=@('Data','Foundation','Storage','Graphics','UI')|ForEach-Object {"C:\Windows\System32\WinMetadata\Windows.$_.winmd"}
if($Mode -in 'cad','all'){
 $desktop=(Get-ChildItem 'C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App' -Directory -Filter '10.0.*'|Sort-Object {[version]$_.Name} -Descending|Select-Object -First 1).FullName
 $net=(Get-ChildItem "$sdk\packs\Microsoft.NETCore.App.Ref\10.0.14\ref\net10.0\*.dll").FullName
 Build-Module "HT2Layout.dll" ($net+@("$cad\acdbmgd.dll","$cad\accoremgd.dll","$desktop\System.Drawing.Common.dll","$desktop\System.Private.Windows.Core.dll","$desktop\System.Private.Windows.GdiPlus.dll")) @("Cad.cs","Frame76.cs")
}
if($Mode -in 'revit','all'){
 foreach($year in 2024){
 $a="C:\Program Files\Autodesk\Revit $year"
 Build-Module "HT2.Issue.R79.$year.dll" ($refs+@("$a\RevitAPI.dll","$a\RevitAPIUI.dll")) @("Core.cs","Look.cs","Pack76.cs","Wec.cs","DwgPack.cs","Revit.cs","Ui.cs","Screen.cs","Browser.cs","FolderPicker.cs","Review.cs","Checklist.cs","Distribution.cs","RevisionGrid.cs","Pdf.cs","Progress.cs","Output.cs","VerifiedSet.cs")
 }
}



if($Mode -in 'revit','all'){
 foreach($year in 2024){
 $file=Join-Path $PSScriptRoot "HT2.Issue.R79.$year.dll"
 $xml="<RevitAddIns><AddIn Type='Application'><Name>HT2 Phát hành QA929 R7.9</Name><Assembly>$file</Assembly><AddInId>e9254fb7-8bde-464a-9e82-d2c6f66e90db</AddInId><FullClassName>HT2.Issue.App</FullClassName><VendorId>HT2</VendorId><VendorDescription>HT2 MEP</VendorDescription></AddIn></RevitAddIns>"
 ([xml]$xml).Save("$PSScriptRoot\QA929R79_$year.addin")
 if(!(Test-Path ([xml](Get-Content "QA929R79_$year.addin" -Raw)).RevitAddIns.AddIn.Assembly)){throw 'Missing DLL'}
 }
}

