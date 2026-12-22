$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root "desktop\PROGE.Desktop.csproj"
$out = Join-Path $root "artifacts\PROGE"
if (-not (Test-Path $project)) { throw "Desktop project not found: $project" }
dotnet restore $project
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed." }
dotnet build $project -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed." }
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o $out
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }
Write-Host "Build completed: $out\PROGE.exe"
