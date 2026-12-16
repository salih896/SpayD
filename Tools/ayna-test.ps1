param([string]$Filter = '')
# Unity Editör açıkken de test: depoyu %TEMP%\ksm aynasına kopyalar (Library hariç, önbellek kalır), aynada batch test çalıştırır.
$src = Split-Path -Parent $PSScriptRoot
$dst = Join-Path $env:TEMP 'ksm'
robocopy $src $dst /MIR /XD .git Library Temp Logs UserSettings obj /NFL /NDL /NJH /NJS /NP | Out-Null
$a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "$dst\Tools\run-tests.ps1")
if ($Filter) { $a += @('-Filter', $Filter) }
& powershell @a
$code = $LASTEXITCODE
Copy-Item "$dst\docs\balance-report.txt" "$src\docs\balance-report.txt" -ErrorAction SilentlyContinue
exit $code
