# SPDX-License-Identifier: MIT-0
param([switch]$Launch)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root "app\ClawdPet.cs"
$outExe = Join-Path $root "app\ClawdPet.exe"

# Stop running instance cleanly if active
try { Invoke-WebRequest -Uri "http://127.0.0.1:47831/quit" -TimeoutSec 1 -ErrorAction SilentlyContinue | Out-Null } catch {}
Start-Sleep -Milliseconds 250

$csc = Get-Item "$env:WINDIR\Microsoft.NET\Framework64\v4.0.*\csc.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $csc) {
  $csc = Get-Item "$env:WINDIR\Microsoft.NET\Framework\v4.0.*\csc.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
}
if (-not $csc) { throw ".NET Framework 4.x csc.exe not found." }

$wpfDir = Join-Path $csc.DirectoryName "WPF"
$args = @(
  "/nologo", "/target:winexe", "/optimize+",
  "/out:$outExe",
  "/r:$wpfDir\PresentationCore.dll",
  "/r:$wpfDir\PresentationFramework.dll",
  "/r:$wpfDir\WindowsBase.dll",
  "/r:$wpfDir\UIAutomationClient.dll",
  "/r:$wpfDir\UIAutomationTypes.dll",
  "/r:System.Xaml.dll",
  $src
)
Write-Host "Compiling ClawdPet.exe via $($csc.FullName)..."
& $csc.FullName @args
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE" }
Write-Host "Built: $outExe"

if ($Launch) {
  Start-Process -FilePath $outExe -WorkingDirectory $root
  Start-Sleep -Milliseconds 600
  try {
    $h = Invoke-RestMethod -Uri "http://127.0.0.1:47831/health" -TimeoutSec 2
    Write-Host "Launched & verified: $($h | ConvertTo-Json -Compress)"
  } catch {
    Write-Host "Launched ClawdPet.exe (health endpoint not yet reachable; check if assets/ PNGs exist)."
  }
}
