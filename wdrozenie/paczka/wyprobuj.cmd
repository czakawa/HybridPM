@echo off
rem Proba na jednym komputerze: bez instalacji, bez praw administratora, dostep tylko z tego komputera.
setlocal
set "KATALOG=%~dp0"
if "%KATALOG:~0,2%"=="\\" (
  echo Skopiuj folder z udzialu sieciowego na dysk lokalny, np. C:\HybridPM-test, i uruchom ponownie.
  pause
  exit /b 1
)
cd /d "%~dp0program"
set "Storage__DataPath=%~dp0dane-testowe"
set "ASPNETCORE_URLS=http://localhost:8080"
echo HybridPM: http://localhost:8080
echo Strona otworzy sie za chwile. Aby zakonczyc, nacisnij Ctrl+C w tym oknie.
start "" /min cmd /c "timeout /t 6 /nobreak >nul & start http://localhost:8080"
HybridPM.Web.exe
pause
