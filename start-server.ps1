# Запуск центрального сервера SkillUp.
# По умолчанию собирает Release и слушает http://0.0.0.0:5080.
param(
    [string]$Configuration = "Release",
    [switch]$NoBuild
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

if (-not $NoBuild) {
    Write-Host "Сборка SkillUp.Server ($Configuration)..." -ForegroundColor Cyan
    dotnet build "SkillUp.Server\SkillUp.Server.csproj" -c $Configuration --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Write-Host ""
Write-Host "SkillUp.Server запускается на http://0.0.0.0:5080" -ForegroundColor Green
Write-Host "Не закрывайте это окно, пока нужен общий доступ." -ForegroundColor DarkGray
Write-Host ""

dotnet run --project "SkillUp.Server\SkillUp.Server.csproj" -c $Configuration --no-build
