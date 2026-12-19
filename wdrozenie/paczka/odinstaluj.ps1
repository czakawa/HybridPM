#Requires -RunAsAdministrator
# Usuwa usługę, program i regułę zapory. Dane w C:\ProgramData\HybridPM zostają.
$ErrorActionPreference = 'Stop'
$program = Join-Path $env:ProgramFiles 'HybridPM'
$s = Get-Service HybridPM -ErrorAction SilentlyContinue
if ($s) {
    if ($s.Status -ne 'Stopped') { Stop-Service HybridPM; $s.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(60)) }
    sc.exe delete HybridPM | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Nie udało się usunąć usługi.' }
}
Remove-NetFirewallRule -Name 'HybridPM' -ErrorAction SilentlyContinue
foreach ($katalog in $program, "$program.poprzedni") { if (Test-Path $katalog) { Remove-Item $katalog -Recurse -Force } }
Write-Host "Odinstalowano. Dane zostały w $(Join-Path $env:ProgramData 'HybridPM')."
