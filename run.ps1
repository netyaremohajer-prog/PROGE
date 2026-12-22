[CmdletBinding()]
param()
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$app = Join-Path $root "artifacts\PROGE\PROGE.exe"
if (-not (Test-Path $app)) {
    Write-Host "نسخه Build شده پیدا نشد؛ ابتدا .\build.ps1 را اجرا کنید." -ForegroundColor Yellow
    exit 1
}
Start-Process -FilePath $app -WorkingDirectory (Split-Path $app)
