[CmdletBinding()]
param(
    [switch]$Run,
    [switch]$Clean
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root "desktop\PROGE.Desktop.csproj"
$out = Join-Path $root "artifacts\PROGE"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET 10 SDK پیدا نشد. ابتدا SDK را نصب کنید: https://dotnet.microsoft.com/download/dotnet/10.0"
}
if (-not (Test-Path $project)) { throw "Desktop project not found: $project" }

Write-Host "==> Validate XAML and Worker source" -ForegroundColor Cyan
try {
    [xml]$xamlDocument = Get-Content -LiteralPath (Join-Path $root "desktop\MainWindow.xaml") -Raw
} catch {
    throw "MainWindow.xaml is not valid XML: $($_.Exception.Message)"
}
$node = Get-Command node -ErrorAction SilentlyContinue
if ($node) {
    $workerSource = Join-Path $root "web\worker.js"
    $workerCheck = Join-Path $env:TEMP ("proge-worker-" + [Guid]::NewGuid().ToString("N") + ".mjs")
    try {
        Copy-Item -LiteralPath $workerSource -Destination $workerCheck -Force
        node --check $workerCheck
        if ($LASTEXITCODE -ne 0) { throw "Cloudflare Worker JavaScript syntax check failed." }
    } finally {
        if (Test-Path $workerCheck) { Remove-Item $workerCheck -Force }
    }
    $webUiSource = Join-Path $root "web\index.html"
    $webUi = Get-Content -LiteralPath $webUiSource -Raw
    $scriptMatch = [regex]::Match($webUi, '<script>([\s\S]*?)</script>')
    if (-not $scriptMatch.Success) { throw "Web panel JavaScript was not found in web\index.html." }
    $uiCheck = Join-Path $env:TEMP ("proge-ui-" + [Guid]::NewGuid().ToString("N") + ".mjs")
    try {
        [System.IO.File]::WriteAllText($uiCheck, $scriptMatch.Groups[1].Value, [System.Text.UTF8Encoding]::new($false))
        node --check $uiCheck
        if ($LASTEXITCODE -ne 0) { throw "Web panel JavaScript syntax check failed." }
    } finally {
        if (Test-Path $uiCheck) { Remove-Item $uiCheck -Force }
    }
    node (Join-Path $root "scripts\check-web-sync.mjs")
    if ($LASTEXITCODE -ne 0) { throw "Worker and web panel source synchronization check failed." }
    node (Join-Path $root "scripts\check-worker-safety.mjs")
    if ($LASTEXITCODE -ne 0) { throw "PROGE safety invariant checks failed." }
} else {
    Write-Host "Node.js not found; Worker and web UI syntax checks skipped (desktop build continues)." -ForegroundColor Yellow
}
if ($Clean -and (Test-Path $out)) { Remove-Item $out -Recurse -Force }

Write-Host "==> Restore" -ForegroundColor Cyan
dotnet restore $project
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed ($LASTEXITCODE)." }

Write-Host "==> Build Release" -ForegroundColor Cyan
dotnet build $project -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed ($LASTEXITCODE)." }

Write-Host "==> Publish Windows x64 (self-contained)" -ForegroundColor Cyan
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $out
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }

$app = Join-Path $out "PROGE.exe"
if (-not (Test-Path $app)) { throw "Publish finished but PROGE.exe was not created." }
$zip = Join-Path $root "artifacts\PROGE-Windows-x64.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $out "*") -DestinationPath $zip -CompressionLevel Optimal
Write-Host "Build completed: $app" -ForegroundColor Green
Write-Host "Portable package: $zip" -ForegroundColor Green
if ($Run) { Start-Process -FilePath $app -WorkingDirectory $out }
