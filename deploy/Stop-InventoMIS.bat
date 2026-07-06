@echo off
rem Stops both InventoMIS hosts.
taskkill /im InventoMIS.Web.exe /f >nul 2>&1
taskkill /im InventoMIS.Api.exe /f >nul 2>&1
echo InventoMIS stopped.
