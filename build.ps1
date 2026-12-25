param(
    [string]$OutDir = "$PSScriptRoot\bin"
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc" }
$wpf = Join-Path (Split-Path $csc -Parent) "WPF"
if (-not (Test-Path $OutDir)) { New-Item -ItemType Directory -Path $OutDir | Out-Null }
$exe = Join-Path $OutDir "PocketDesk.exe"
$rsp = Join-Path $OutDir "PocketDesk.rsp"

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("/nologo")
$lines.Add("/target:winexe")
$lines.Add("/optimize+")
$lines.Add("/platform:anycpu")
$lines.Add('/win32manifest:"' + (Join-Path $root "app.manifest") + '"')
$lines.Add('/win32icon:"' + (Join-Path $root "app.ico") + '"')
$lines.Add('/out:"' + $exe + '"')
foreach ($r in @("System.dll", "System.Core.dll", "System.Drawing.dll", "System.Windows.Forms.dll", "System.Xml.dll", "Microsoft.VisualBasic.dll")) {
    $lines.Add("/reference:$r")
}
foreach ($r in @("UIAutomationProvider.dll", "UIAutomationTypes.dll", "WindowsBase.dll")) {
    $p = Join-Path $wpf $r
    if (-not (Test-Path $p)) { throw "WPF assembly not found: $p" }
    $lines.Add('/reference:"' + $p + '"')
}
foreach ($f in (Get-ChildItem -Path (Join-Path $root "src") -Filter *.cs | Sort-Object Name)) {
    $lines.Add('"' + $f.FullName + '"')
}
[System.IO.File]::WriteAllLines($rsp, $lines, (New-Object System.Text.UTF8Encoding($false)))

& $csc "@$rsp"
if ($LASTEXITCODE -ne 0) { throw "compile failed ($LASTEXITCODE)" }
Write-Host "built $exe ($((Get-Item $exe).Length) bytes)"
