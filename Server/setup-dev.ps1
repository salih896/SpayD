# Yerel geliştirme kurulumu: rastgele veritabanı parolası ve oturum imza anahtarı üretir (depoya girmez), PostgreSQL'i başlatır.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
function New-Hex($n) { $b = New-Object byte[] $n; [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); -join ($b | ForEach-Object { '{0:x2}' -f $_ }) }
$envFile = Join-Path $here '.env'
if (-not (Test-Path $envFile)) { "GAME_DB_PASSWORD=$(New-Hex 16)" | Out-File $envFile -Encoding ascii }
$pw = (@(Get-Content $envFile) -match '^GAME_DB_PASSWORD=')[0].Split('=', 2)[1]
$dev = Join-Path $here 'GameServer\appsettings.Development.json'
if (-not (Test-Path $dev)) {
@"
{
  "Logging": { "LogLevel": { "Default": "Information", "Microsoft.AspNetCore": "Warning" } },
  "ConnectionStrings": { "Game": "Host=127.0.0.1;Port=5433;Database=game;Username=game;Password=$pw" },
  "Auth": { "Key": "$(New-Hex 32)" }
}
"@ | Out-File $dev -Encoding utf8
}
docker compose -f (Join-Path $here 'docker-compose.yml') up -d
