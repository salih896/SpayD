# Unity Editör açıkken de APK: depoyu %TEMP%\ksm aynasına kopyalar, aynada batch Android derlemesi yapar, APK'yı GameClient\Builds\Android'e getirir.
# İmza: KOY_KEYSTORE ortam değişkenleri yoksa hata ayıklama imzası (%USERPROFILE%\.android\debug.keystore) kullanılır.
# -Sunucu http://192.168.1.20:5008: APK bu ev sunucusuna kendiliğinden bağlanır (adres yalnız aynadaki pakete yazılır, depoya girmez).
param([string]$Sunucu)
$src = Split-Path -Parent $PSScriptRoot
$dst = Join-Path $env:TEMP 'ksm'
robocopy $src $dst /MIR /XD .git Library Temp Logs UserSettings obj Builds /NFL /NDL /NJH /NJS /NP | Out-Null
if ($Sunucu) { [IO.File]::WriteAllText("$dst\GameClient\Assets\Resources\sunucu.txt", $Sunucu) }
$ver = ((Get-Content "$src\GameClient\ProjectSettings\ProjectVersion.txt" | Where-Object { $_ -match '^m_EditorVersion:' }) -split ':')[1].Trim()
$unity = "$env:ProgramFiles\Unity\Hub\Editor\$ver\Editor\Unity.exe"
if (-not (Test-Path $unity)) { "HATA: Unity $ver yok ($unity)"; exit 2 }
$log = "$dst\apk-build.log"
$t0 = Get-Date
$p = Start-Process $unity -ArgumentList @('-batchmode', '-quit', '-projectPath', "`"$dst\GameClient`"", '-buildTarget', 'Android', '-executeMethod', 'GameClient.EditorTools.AndroidBuild.BuildApk', '-logFile', "`"$log`"") -Wait -PassThru
"Unity çıkış kodu $($p.ExitCode), süre $([int]((Get-Date) - $t0).TotalMinutes) dk"
$apk = Get-ChildItem "$dst\GameClient\Builds\Android\*.apk" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($apk -and $apk.LastWriteTime -gt $t0) {
    New-Item -ItemType Directory -Force "$src\GameClient\Builds\Android" | Out-Null
    Copy-Item $apk.FullName "$src\GameClient\Builds\Android\" -Force
    "APK: $src\GameClient\Builds\Android\$($apk.Name) ($([math]::Round($apk.Length / 1MB, 1)) MB)"
} else {
    "APK üretilmedi. Log sonu:"
    Get-Content $log -Tail 40
    exit 1
}
