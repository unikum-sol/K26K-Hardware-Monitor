<#
  Pictures of the Braid design for the design council (no administrator rights needed).

  Draws the Braid Fancy dashboard and the bars of the main window from the scenarios in ..\sample-data with the real
  program code and saves them as JPEG in the folder of the round. The pictures of the whole main window come from the running
  program and are not made here.

  Usage: .\capture.ps1 -Round 4 [-Build ..\..\..\bin\Release\net10.0-windows]
#>
param(
  [Parameter(Mandatory = $true)][int]$Round,
  [string]$Build = ""
)

$ErrorActionPreference = 'Stop'
# (Windows PowerShell has no $PSScriptRoot in parameter defaults)
if (-not $Build) { $Build = Join-Path $PSScriptRoot "..\..\..\bin\Release\net10.0-windows" }
$exe = Join-Path (Resolve-Path $Build) "K26KHardwareMonitor.exe"
$out = Join-Path $PSScriptRoot ("round-{0:00}" -f $Round)
New-Item -ItemType Directory -Force $out | Out-Null
$env:__COMPAT_LAYER = 'RunAsInvoker'

Add-Type -AssemblyName System.Drawing
$jpeg = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq 'image/jpeg' }
$quality = New-Object System.Drawing.Imaging.EncoderParameters 1
$quality.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality, [long]88)

function Save-Picture($sample, $name, $size, $view = "braid-fancy", $more = @()) {
  $png = Join-Path $env:TEMP "k26k-braid-$name.png"
  $json = Join-Path $PSScriptRoot "..\sample-data\$sample.json"
  $arguments = @("--render-snapshot", "`"$json`"", "`"$png`"", "--view", $view, "--size", $size, "--t", "8") + $more
  $process = Start-Process $exe -ArgumentList $arguments -PassThru -WindowStyle Hidden
  $process.WaitForExit(60000) | Out-Null
  $picture = [System.Drawing.Image]::FromFile($png)
  $picture.Save((Join-Path $out "$name.jpg"), $jpeg, $quality)
  $picture.Dispose()
  Remove-Item -LiteralPath $png
}

Save-Picture "idle" "fancy-idle" "1920x1080"
Save-Picture "load" "fancy-load" "1920x1080"
Save-Picture "hot" "fancy-hot" "1920x1080"
Save-Picture "laptop" "fancy-laptop" "1366x768"
Save-Picture "threads64" "fancy-64-threads" "2560x1440"
Save-Picture "load" "fancy-small" "1040x700"
Save-Picture "load" "fancy-calm" "1920x1080" "braid-fancy" @("--reduced-motion", "--no-glow")
foreach ($sample in "idle", "load", "hot", "laptop") {
  Save-Picture $sample "header-$sample" "1600x84" "braid-header"
  Save-Picture $sample "status-$sample" "1600x32" "braid-status"
}
# display scaling of 150 %
Save-Picture "load" "header-load-150" "2400x126" "braid-header" @("--scale", "1.5")

Get-ChildItem $out | Select-Object Name, Length
