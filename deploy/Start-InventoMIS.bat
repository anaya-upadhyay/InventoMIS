@echo off
rem Starts InventoMIS (API + Web) and opens the browser.
rem Data lives in the "data" folder next to this script; back that folder up.
setlocal
cd /d "%~dp0"

start "InventoMIS API" /min /d "%~dp0api" cmd /c "set ASPNETCORE_ENVIRONMENT=Production&& set ASPNETCORE_URLS=http://localhost:5109&& InventoMIS.Api.exe"
start "InventoMIS Web" /min /d "%~dp0web" cmd /c "set ASPNETCORE_ENVIRONMENT=Production&& set ASPNETCORE_URLS=http://localhost:5081&& InventoMIS.Web.exe"

echo Starting InventoMIS ... the browser will open shortly.
timeout /t 5 >nul
start http://localhost:5081
endlocal
