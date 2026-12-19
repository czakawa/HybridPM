@echo off
setlocal
set "CEL=%LOCALAPPDATA%\Programs\HybridPM"
if exist "%CEL%" move "%CEL%" "%CEL%.usun" >nul 2>&1
if exist "%CEL%" (
  echo HybridPM jest uruchomiony. Zamknij go i sprobuj ponownie.
  pause
  exit /b 1
)
if exist "%CEL%.usun" rd /s /q "%CEL%.usun"
powershell -NoProfile -Command "foreach ($m in 'Desktop', 'Programs') { Remove-Item (Join-Path ([Environment]::GetFolderPath($m)) 'HybridPM.lnk') -ErrorAction SilentlyContinue }"
echo Odinstalowano. Dane zostaly w folderze %LOCALAPPDATA%\HybridPM
pause
