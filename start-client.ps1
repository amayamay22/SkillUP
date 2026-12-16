# Запуск клиента SkillUp.
# Пример подключения к серверу на другом компьютере:
#   .\start-client.ps1 -ApiUrl http://192.168.0.110:5080
# Локальный режим без сервера:
#   .\start-client.ps1 -LocalOnly
param(
    [string]$ApiUrl = "",
    [switch]$LocalOnly,
    [switch]$Demo
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

if ($ApiUrl) { $env:SKILLUP_API_URL = $ApiUrl }
if ($LocalOnly) { $env:SKILLUP_LOCAL_ONLY = "1" }
if ($Demo) { $env:SKILLUP_DEMO = "1" }

dotnet run --project "SkillUp.csproj"
