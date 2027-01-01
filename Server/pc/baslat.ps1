# Bu bilgisayarı oyun sunucusu yapar: veritabanını, sunucuyu ve 100 bot oyuncuyu başlatır (Docker Desktop açık olmalı).
# Parola ve imza anahtarı ilk çalıştırmada rastgele üretilir (Server\pc\.env, depoya girmez). Durdurma: docker compose -p koy-pc stop
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
function New-Hex($n) { $b = New-Object byte[] $n; [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); -join ($b | ForEach-Object { '{0:x2}' -f $_ }) }
$envFile = Join-Path $here '.env'
if (-not (Test-Path $envFile)) { "DB_PASSWORD=$(New-Hex 16)", "AUTH_KEY=$(New-Hex 32)" | Out-File $envFile -Encoding ascii }
New-Item -ItemType Directory -Force (Join-Path $here 'apk') | Out-Null
$ErrorActionPreference = 'Continue' # docker bilgiyi hata akışına yazar
docker compose -f (Join-Path $here 'docker-compose.yml') up -d --build
if ($LASTEXITCODE -ne 0) { 'HATA: sunucu başlamadı. Docker Desktop açık mı?'; exit 1 }
$ok = $false
for ($i = 0; $i -lt 40 -and -not $ok; $i++) { try { $ok = (Invoke-RestMethod 'http://127.0.0.1:5008/v1/health' -TimeoutSec 2).ok } catch { Start-Sleep 1 } }
if (-not $ok) { 'HATA: sunucu yanıt vermiyor'; docker compose -p koy-pc logs --tail 30 game; exit 1 }
$route = Get-NetRoute -DestinationPrefix '0.0.0.0/0' | Sort-Object { $_.RouteMetric + $_.InterfaceMetric } | Select-Object -First 1
$ip = (Get-NetIPAddress -InterfaceIndex $route.InterfaceIndex -AddressFamily IPv4 | Select-Object -First 1).IPAddress
"Sunucu çalışıyor. Telefon aynı Wi-Fi'de olmalı. Oyundaki sunucu adresi: http://${ip}:5008"
Get-ChildItem (Join-Path $here 'apk\*.apk') | ForEach-Object { "Oyunu telefona indirme: http://${ip}:5008/apk/$($_.Name)" }
