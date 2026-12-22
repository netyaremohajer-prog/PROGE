$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$publish = Join-Path $root "artifacts\PROGE"
$app = Get-ChildItem $publish -Filter *.exe -File | Select-Object -First 1
if (-not $app) {
  Write-Host "Published application not found. Run .\build.ps1 first."
  exit 1
}
Start-Process -FilePath $app.FullName -WorkingDirectory $publish
