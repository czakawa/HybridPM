# Buduje dwie paczki: na serwer firmy i na jeden komputer. Uruchamiać na komputerze programisty (potrzebny internet i .NET SDK).
# Wynik: wydania\HybridPM-<wersja>-serwer.zip i wydania\HybridPM-<wersja>-lokalna.zip
$ErrorActionPreference = 'Stop'
$katalog = Split-Path $PSScriptRoot
$projekt = Join-Path $katalog 'src/HybridPM.Web/HybridPM.Web.csproj'

if (-not (Get-ChildItem (Join-Path $katalog 'src/HybridPM.Core/Migrations') -Filter '*.cs' -ErrorAction SilentlyContinue)) {
    throw 'Brak migracji bazy. W konsoli menedżera pakietów wpisz: Add-Migration Start -Project HybridPM.Core -StartupProject HybridPM.Web'
}

$wersja = ([xml](Get-Content $projekt -Raw)).SelectSingleNode('//Version').InnerText
$wydania = Join-Path $katalog 'wydania'
$wspolne = Join-Path $wydania 'program'
if (Test-Path $wspolne) { Remove-Item $wspolne -Recurse -Force }

Write-Host 'Sprawdzam, czy biblioteki nie mają znanych luk...'
dotnet restore $projekt --force-evaluate | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Nie udało się pobrać bibliotek. Sprawdź połączenie z internetem.' }
$luki = dotnet list $projekt package --vulnerable --include-transitive
if ($LASTEXITCODE -ne 0) { throw "Nie udało się sprawdzić bibliotek:`n$($luki -join "`n")" }
if ($luki -match 'GHSA-') { throw "Biblioteki mają znane luki. Zaktualizuj je przed wydaniem:`n$($luki -join "`n")" }

Write-Host "Buduję HybridPM $wersja..."
# self-contained: .NET jest w paczce, u klienta niczego nie trzeba instalować ani pobierać
dotnet publish $projekt -c Release -r win-x64 --self-contained true -o $wspolne
if ($LASTEXITCODE -ne 0) { throw 'Budowanie nie powiodło się. Błąd jest wypisany wyżej.' }
Remove-Item (Join-Path $wspolne 'appsettings.Development.json') -ErrorAction SilentlyContinue

foreach ($rodzaj in 'serwer', 'lokalna') {
    $nazwa = "HybridPM-$wersja-$rodzaj"
    $paczka = Join-Path $wydania $nazwa
    $zip = "$paczka.zip"
    foreach ($stary in $paczka, $zip) { if (Test-Path $stary) { Remove-Item $stary -Recurse -Force } }
    New-Item $paczka -ItemType Directory | Out-Null
    Copy-Item $wspolne (Join-Path $paczka 'program') -Recurse
    Copy-Item (Join-Path $PSScriptRoot "$rodzaj/*") $paczka -Recurse
    Copy-Item (Join-Path $PSScriptRoot 'wspolne/*') $paczka -Recurse # instrukcja dla użytkowników
    Compress-Archive -Path $paczka -DestinationPath $zip
    $suma = (Get-FileHash $zip -Algorithm SHA256).Hash
    Set-Content "$zip.sha256.txt" "$suma  $nazwa.zip"
    Write-Host "Gotowe: $zip"
    Write-Host "SHA256: $suma"
}
Remove-Item $wspolne -Recurse -Force
