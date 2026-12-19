@echo off
rem Instalacja dla jednej osoby, bez praw administratora. Ten sam plik aktualizuje program. Dane zostaja.
setlocal
set "ZRODLO=%~dp0program"
set "CEL=%LOCALAPPDATA%\Programs\HybridPM"
if not exist "%ZRODLO%\HybridPM.Web.exe" (
  echo Obok tego pliku nie ma folderu program. Najpierw rozpakuj cala paczke ZIP.
  goto blad
)
if exist "%CEL%.poprzedni" rd /s /q "%CEL%.poprzedni"
if exist "%CEL%" move "%CEL%" "%CEL%.poprzedni" >nul 2>&1
if exist "%CEL%" (
  echo HybridPM jest uruchomiony. Zamknij jego okna, takze okno HybridPM na pasku zadan, i sprobuj ponownie.
  goto blad
)
echo Kopiuje program...
robocopy "%ZRODLO%" "%CEL%" /E /R:1 /W:1 /NFL /NDL /NJH /NJS /NP >nul
if errorlevel 8 (
  echo Nie udalo sie skopiowac programu.
  if exist "%CEL%" rd /s /q "%CEL%"
  if exist "%CEL%.poprzedni" move "%CEL%.poprzedni" "%CEL%" >nul
  goto blad
)
if exist "%CEL%.poprzedni" rd /s /q "%CEL%.poprzedni"
powershell -NoProfile -Command "$w = New-Object -ComObject WScript.Shell; foreach ($m in 'Desktop', 'Programs') { $s = $w.CreateShortcut((Join-Path ([Environment]::GetFolderPath($m)) 'HybridPM.lnk')); $s.TargetPath = Join-Path $env:CEL 'HybridPM.Web.exe'; $s.Arguments = '--lokalnie'; $s.WorkingDirectory = $env:LOCALAPPDATA; $s.WindowStyle = 7; $s.Save() }"
if errorlevel 1 (
  echo Program jest zainstalowany, ale skrot nie powstal. Uruchamiaj go plikiem uruchom-bez-instalacji.cmd.
  goto blad
)
echo.
echo Gotowe. Uruchom HybridPM ikona na pulpicie.
pause
exit /b 0
:blad
pause
exit /b 1
