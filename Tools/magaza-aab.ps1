# Google Play'e yüklenecek imzalı dosyayı (AAB) tek komutla üretir.
# İlk çalıştırmada imza anahtarını oluşturur. Parolayı yalnız sen yazarsın: ekranda görünmez, dosyaya ve depoya yazılmaz.
# Anahtar kaybolursa oyunu güncellemek zorlaşır: <Belgeler>\KoyImza klasörünü iki ayrı yere yedekle.
# -Imzasiz: anahtar sormadan deneme paketi (Play kabul etmez).
param([switch]$Imzasiz)
$ErrorActionPreference = 'Stop'
$src = Split-Path -Parent $PSScriptRoot
$dst = Join-Path $env:TEMP 'ksm'
$ver = ((Get-Content "$src\GameClient\ProjectSettings\ProjectVersion.txt" | Where-Object { $_ -match '^m_EditorVersion:' }) -split ':')[1].Trim()
$editor = "$env:ProgramFiles\Unity\Hub\Editor\$ver\Editor"
if (-not (Test-Path "$editor\Unity.exe")) { "HATA: Unity $ver yok"; exit 2 }

if (-not $Imzasiz) {
    $dir = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'KoyImza'; $ks = Join-Path $dir 'koy.keystore'
    $yeni = -not (Test-Path $ks)
    if ($yeni) { 'Yeni imza anahtarı oluşturulacak. En az 12 karakterli bir parola belirle ve parola yöneticine kaydet.' }
    $s = Read-Host 'İmza parolası' -AsSecureString
    $pass = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($s))
    if ($yeni) {
        $s2 = Read-Host 'Parola (tekrar)' -AsSecureString
        if ($pass.Length -lt 12 -or $pass -cne [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($s2))) { 'HATA: parola en az 12 karakter olmalı ve iki yazım aynı olmalı.'; exit 1 }
        New-Item -ItemType Directory -Force $dir | Out-Null
    }
    # parola komut satırına değil yalnız bu işlemin ortamına konur (işlem listesinde görünmesin)
    $env:KOY_KEYSTORE = $ks; $env:KOY_KEYSTORE_PASS = $pass; $env:KOY_KEY_ALIAS = 'koy'; $env:KOY_KEY_PASS = $pass
    $keytool = "$editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK\bin\keytool.exe"
    $ErrorActionPreference = 'Continue' # keytool bilgiyi hata akışına yazar
    if ($yeni) { & $keytool -genkeypair -keystore $ks -alias koy -keyalg RSA -keysize 4096 -validity 10000 -dname 'CN=Koy Savunmasi' -storepass:env KOY_KEYSTORE_PASS -keypass:env KOY_KEYSTORE_PASS }
    & $keytool -list -keystore $ks -alias koy -storepass:env KOY_KEYSTORE_PASS | Out-Null
    if ($LASTEXITCODE -ne 0) { 'HATA: parola yanlış ya da anahtar okunamadı.'; exit 1 }
}

'Paket hazırlanıyor, birkaç dakika sürer...'
robocopy $src $dst /MIR /XD .git Library Temp Logs UserSettings obj Builds /NFL /NDL /NJH /NJS /NP | Out-Null
$log = "$dst\aab-build.log"; $t0 = Get-Date
$p = Start-Process "$editor\Unity.exe" -ArgumentList @('-batchmode', '-quit', '-projectPath', "`"$dst\GameClient`"", '-buildTarget', 'Android', '-executeMethod', 'GameClient.EditorTools.AndroidBuild.BuildAab', '-logFile', "`"$log`"") -Wait -PassThru
$aab = Get-ChildItem "$dst\GameClient\Builds\Android\*.aab" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($p.ExitCode -ne 0 -or -not $aab -or $aab.LastWriteTime -lt $t0) { "Dosya üretilmedi (Unity kodu $($p.ExitCode)). Günlük: $log"; exit 1 }
Select-String -Path $log -Pattern '^\[Store\]' | ForEach-Object { $_.Line } | Select-Object -Unique
$out = "$src\GameClient\Builds\Android"; New-Item -ItemType Directory -Force $out | Out-Null; Copy-Item $aab.FullName $out -Force
"HAZIR: $out\$($aab.Name) ($([math]::Round($aab.Length / 1MB, 1)) MB)"
exit 0
