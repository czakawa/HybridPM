#Requires -RunAsAdministrator
# Instaluje HybridPM jako usługę Windows albo aktualizuje istniejącą instalację z zachowaniem danych.
# Nie łączy się z internetem.
param([ValidateRange(1, 65535)][int]$Port = 8080)

$ErrorActionPreference = 'Stop'
$usluga = 'HybridPM'
$zrodlo = Join-Path $PSScriptRoot 'program'
$program = Join-Path $env:ProgramFiles 'HybridPM'
$poprzedni = "$program.poprzedni"
$dane = Join-Path $env:ProgramData 'HybridPM'
$ustawienia = Join-Path $dane 'ustawienia.json'
$exe = Join-Path $program 'HybridPM.Web.exe'

function Wywolaj([string]$polecenie, [string[]]$argumenty) {
    $wynik = & $polecenie @argumenty 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Polecenie $polecenie nie powiodło się: $wynik" }
}

function Zatrzymaj {
    $s = Get-Service $usluga
    if ($s.Status -ne 'Stopped') {
        Stop-Service $usluga
        $s.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(60))
    }
}

function Uruchom {
    Start-Service $usluga
    Start-Sleep -Seconds 5 # usługa, która nie może wstać, zatrzymuje się w tym czasie
    if ((Get-Service $usluga).Status -ne 'Running') { throw 'Usługa zatrzymała się zaraz po starcie.' }
}

if (-not (Test-Path (Join-Path $zrodlo 'HybridPM.Web.exe'))) { throw 'Obok skryptu nie ma katalogu program. Rozpakuj całą paczkę.' }

if (Get-Service $usluga -ErrorAction SilentlyContinue) {
    Write-Host 'Znaleziono instalację. Aktualizuję...'
    Zatrzymaj
    $kopia = Join-Path $dane ('przed-aktualizacja\' + (Get-Date -Format 'yyyy-MM-dd_HHmmss'))
    New-Item $kopia -ItemType Directory -Force | Out-Null
    Copy-Item (Join-Path $dane 'hybridpm.db*') $kopia
    if (Test-Path $poprzedni) { Remove-Item $poprzedni -Recurse -Force }
    Move-Item $program $poprzedni
    try {
        Copy-Item $zrodlo $program -Recurse
        Uruchom
    }
    catch {
        Write-Warning "Aktualizacja nie powiodła się: $_"
        Write-Host 'Przywracam poprzednią wersję programu i bazy...'
        Zatrzymaj
        if (Test-Path $program) { Remove-Item $program -Recurse -Force }
        Move-Item $poprzedni $program
        Remove-Item (Join-Path $dane 'hybridpm.db*')
        Copy-Item (Join-Path $kopia 'hybridpm.db*') $dane
        Uruchom
        throw 'Przywrócono poprzednią wersję. Przyczynę błędu pokazuje Podgląd zdarzeń: Dzienniki systemu Windows, Aplikacja.'
    }
    Write-Host "Zaktualizowano. Baza sprzed aktualizacji: $kopia"
    return
}

Write-Host 'Instaluję HybridPM...'
if (Test-Path $program) { throw "Katalog $program już istnieje, a usługi nie ma. Usuń go po sprawdzeniu zawartości i uruchom skrypt ponownie." }
Copy-Item $zrodlo $program -Recurse
New-Item $dane -ItemType Directory -Force | Out-Null
if (-not (Test-Path $ustawienia)) {
    Set-Content $ustawienia -Encoding UTF8 -Value @"
{
  "Kestrel": { "Endpoints": { "Http": { "Url": "http://*:$Port" } } },
  "Backup": { "Hour": 2, "Keep": 14 }
}
"@
}

New-Service -Name $usluga -BinaryPathName "`"$exe`"" -DisplayName 'HybridPM' -Description 'Hybrydowe zarządzanie projektami' -StartupType Automatic | Out-Null
# Konto wirtualne: bez hasła i bez praw administratora. Dane widzi tylko ono, administratorzy i system.
Wywolaj 'sc.exe' @('config', $usluga, 'obj=', "NT SERVICE\$usluga")
Wywolaj 'sc.exe' @('failure', $usluga, 'reset=', '86400', 'actions=', 'restart/60000/restart/60000/restart/60000')
Wywolaj 'icacls.exe' @($dane, '/inheritance:r', '/grant:r', '*S-1-5-32-544:(OI)(CI)F', '*S-1-5-18:(OI)(CI)F', "NT SERVICE\${usluga}:(OI)(CI)M")
if (-not [System.Diagnostics.EventLog]::SourceExists('HybridPM.Web')) { New-EventLog -LogName Application -Source 'HybridPM.Web' }
Uruchom

Write-Host ''
Write-Host "Usługa działa. Otwórz teraz na tym serwerze http://localhost:$Port i załóż konto administratora."
Write-Host 'Do tej chwili zapora nie wpuszcza nikogo z sieci, bo pierwsza osoba na stronie zostaje administratorem.'
Read-Host 'Po założeniu konta naciśnij Enter, aby otworzyć port w zaporze'
New-NetFirewallRule -Name 'HybridPM' -DisplayName 'HybridPM' -Direction Inbound -Protocol TCP -LocalPort $Port -Action Allow -Profile Domain, Private | Out-Null

Write-Host ''
Write-Host "Gotowe. Adres dla pracowników: http://$($env:COMPUTERNAME):$Port"
Write-Host "Dane i kopie zapasowe: $dane"
