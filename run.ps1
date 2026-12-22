$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$app = Join-Path $root "artifacts\PROGE\PROGE.exe"
if (-not (Test-Path $app)) { Write-Host "Run .\build.ps1 first."; exit 1 }
Start-Process -FilePath $app -WorkingDirectory (Split-Path $app)
