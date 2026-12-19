@echo off
rem Uruchamia program prosto z tego folderu, na tych samych danych co wersja zainstalowana.
"%~dp0program\HybridPM.Web.exe" --lokalnie
if errorlevel 1 pause
