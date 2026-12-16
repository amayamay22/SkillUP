# Разрешает другим компьютерам локальной сети подключаться к SkillUp.Server.
# Требуются права администратора: скрипт сам запросит повышение прав.
param(
    [int]$Port = 5080
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = Join-Path $root "SkillUp.Server\bin\Debug\net11.0\SkillUp.Server.exe"
$exeRelease = Join-Path $root "SkillUp.Server\bin\Release\net11.0\SkillUp.Server.exe"
if (Test-Path $exeRelease) { $exe = $exeRelease }

$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
$isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    Write-Host "Запрос прав администратора..." -ForegroundColor Yellow
    $quotedPath = '"' + $PSCommandPath + '"'
    $arguments = @(
        "-NoProfile",
        "-ExecutionPolicy", "Bypass",
        "-File", $quotedPath,
        "-Port", $Port
    )
    Start-Process powershell.exe -Verb RunAs -ArgumentList $arguments
    return
}

Get-NetFirewallRule -DisplayName "skillup.server.exe" -ErrorAction SilentlyContinue |
    Remove-NetFirewallRule -ErrorAction SilentlyContinue

New-NetFirewallRule `
    -DisplayName "SkillUp Server (TCP $Port)" `
    -Direction Inbound `
    -Action Allow `
    -Protocol TCP `
    -LocalPort $Port `
    -Profile Any `
    -Description "SkillUp central server for LAN clients" | Out-Null

# UDP-порт 5081 нужен для автопоиска сервера другими компьютерами.
Get-NetFirewallRule -DisplayName "SkillUp Discovery (UDP 5081)" -ErrorAction SilentlyContinue |
    Remove-NetFirewallRule -ErrorAction SilentlyContinue

New-NetFirewallRule `
    -DisplayName "SkillUp Discovery (UDP 5081)" `
    -Direction Inbound `
    -Action Allow `
    -Protocol UDP `
    -LocalPort 5081 `
    -Profile Any `
    -Description "SkillUp server auto-discovery in LAN" | Out-Null

Write-Host "Готово: TCP $Port и UDP 5081 разрешены." -ForegroundColor Green
Write-Host "Программа: $exe"
