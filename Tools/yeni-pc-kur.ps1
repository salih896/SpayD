# Yeni bilgisayar kurulumu (Koy Savunmasi): gerekli programlari kurar, projeyi indirir, yerel ayarlari hazirlar.
# Calistirma (normal PowerShell; kurulumlar yonetici izni penceresi acabilir):
#   irm https://raw.githubusercontent.com/salih896/SpayD/feature/combat-prototype/Tools/yeni-pc-kur.ps1 | iex
# Tekrar calistirmak guvenlidir: kurulu olani atlar. Rehber: docs/YENI-PC.md
# Not: iex ile calistigi icin dosyada yalnizca ASCII karakter var.
$ErrorActionPreference = 'Continue'
$repo = 'https://github.com/salih896/SpayD.git'
$branch = 'feature/combat-prototype'
$dir = if ($env:KOY_DIR) { $env:KOY_DIR } else { Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'GameStudio-repo' }
$unityVer = '6000.3.28f1'; $unityRev = '8f082d2fe476'   # GameClient/ProjectSettings/ProjectVersion.txt ile ayni olmali
$notes = New-Object System.Collections.Generic.List[string]

if (-not (Get-Command winget -ErrorAction SilentlyContinue)) { Write-Host 'winget yok: Microsoft Store > "App Installer" guncelleyip tekrar deneyin.' -ForegroundColor Red; return }

# 1) Programlar
$apps = 'Git.Git', 'GitHub.cli', 'Microsoft.DotNet.SDK.8', 'Python.Python.3.12', 'Unity.UnityHub', 'Docker.DockerDesktop'
foreach ($id in $apps) {
    winget list --id $id -e --accept-source-agreements *> $null
    if ($LASTEXITCODE -eq 0) { Write-Host "VAR  $id"; continue }
    Write-Host "KUR  $id ..."
    winget install --id $id -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity
    if ($LASTEXITCODE -ne 0) { $notes.Add("$id kurulamadi (winget kodu $LASTEXITCODE). Elle: winget install --id $id -e") }
}
$env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')

# 2) Proje
if (-not (Get-Command git -ErrorAction SilentlyContinue)) { Write-Host 'git bulunamadi: PowerShell penceresini kapatip acin, betigi tekrar calistirin.' -ForegroundColor Red; return }
if (Test-Path (Join-Path $dir '.git')) { Write-Host "VAR  proje: $dir (guncelleniyor)"; git -C $dir pull --ff-only }
else { Write-Host "KUR  proje: $dir"; git clone -b $branch $repo $dir }
if (-not (Test-Path (Join-Path $dir '.git'))) { Write-Host 'Proje indirilemedi.' -ForegroundColor Red; return }
git -C $dir config user.name 'Claude'
git -C $dir config user.email 'noreply@anthropic.com'

# 3) Python Pillow (ekran goruntusu kirpma/karsilastirma)
if (Get-Command py -ErrorAction SilentlyContinue) { py -m pip install --user --quiet --disable-pip-version-check pillow } else { $notes.Add('Python (py) bulunamadi: pillow kurulmadi') }

# 4) Unity editoru + Android modulleri
$unityExe = "$env:ProgramFiles\Unity\Hub\Editor\$unityVer\Editor\Unity.exe"
$hub = "$env:ProgramFiles\Unity Hub\Unity Hub.exe"
if (Test-Path $unityExe) { Write-Host "VAR  Unity $unityVer" }
elseif (Test-Path $hub) {
    Write-Host "KUR  Unity $unityVer + Android (birkac GB, uzun surer) ..."
    & $hub -- --headless install-path -s "$env:ProgramFiles\Unity\Hub\Editor" | Out-Host   # hic acilmamis Hub'da kurulum yeri bos olabilir; betik editoru burada arar
    & $hub -- --headless install --version $unityVer --changeset $unityRev --module android android-sdk-ndk-tools android-open-jdk | Out-Host
    if (-not (Test-Path $unityExe)) { $notes.Add("Unity $unityVer kurulamadi: Unity Hub > Installs > Install Editor > Archive'dan $unityVer, Android Build Support (SDK/NDK ve OpenJDK ile)") }
}
else { $notes.Add('Unity Hub bulunamadi: winget install --id Unity.UnityHub -e') }

# 5) Sunucu yerel ayarlari (rastgele parola ve imza anahtari; depoya girmez). Docker kapaliysa veritabani sonra baslatilir.
powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $dir 'Server\setup-dev.ps1')
docker info *> $null
if ($LASTEXITCODE -ne 0) { $notes.Add('Veritabani baslamadi (Docker kapali olabilir). Docker Desktop acildiktan sonra: Server\setup-dev.ps1') }

Write-Host ''
Write-Host '==== KURULUM BITTI ====' -ForegroundColor Green
Write-Host "Proje klasoru: $dir"
foreach ($n in $notes) { Write-Host "UYARI: $n" -ForegroundColor Yellow }
Write-Host 'Yalnizca senin yapabilecegin adimlar (docs/YENI-PC.md):'
Write-Host '  1. Unity Hub''i ac, Unity hesabinla gir (ucretsiz Personal lisans). Lisans olmadan derleme/test calismaz.'
Write-Host '  2. GitHub girisi: gh auth login  (tarayicida onayla). Gondermek ve APK paylasmak icin gerekli.'
Write-Host '  3. Docker Desktop''i bir kez ac, sartlari kabul et (yalniz sunucu testleri icin). Yeniden baslatma isterse yeniden baslat.'
Write-Host "  4. Claude'da bu klasoru ac: $dir"
