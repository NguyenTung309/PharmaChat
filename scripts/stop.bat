@echo off
chcp 65001 >nul 2>&1
title PharmaChat - Stop All Services
cd /d "%~dp0.."
set "COMPOSE_ENV_FILES=%CD%\.env"
if not exist "%COMPOSE_ENV_FILES%" set "COMPOSE_ENV_FILES=%~dp0..\..\..\.env"

echo.
echo  ============================================
echo    PharmaChat - Dung tat ca services
echo  ============================================
echo.

echo  [1/4] Dung dotnet (API + AgentService)...
for /f "tokens=5" %%p in ('netstat -ano 2^>nul ^| findstr /r "LISTENING" ^| findstr /r /c:":5000[^0-9]"') do (
    taskkill /PID %%p /F >nul 2>&1
    echo      Dung API (PID %%p)
)
for /f "tokens=5" %%p in ('netstat -ano 2^>nul ^| findstr /r "LISTENING" ^| findstr /r /c:":5001[^0-9]"') do (
    taskkill /PID %%p /F >nul 2>&1
    echo      Dung AgentService (PID %%p)
)

echo  [2/4] Dung Frontend (Vite :3001)...
for /f "tokens=5" %%p in ('netstat -ano 2^>nul ^| findstr /r "LISTENING" ^| findstr /r /c:":3001[^0-9]"') do (
    taskkill /PID %%p /F >nul 2>&1
    echo      Dung Vite (PID %%p)
)

echo  [3/4] Dung cac cua so console PharmaChat...
:: Close by window title - reliable method
taskkill /fi "WINDOWTITLE eq PharmaChat-*" /F >nul 2>&1

:: Clean up temp batch files
del /q "%TEMP%\pharmachat_agent.bat" >nul 2>&1
del /q "%TEMP%\pharmachat_api.bat" >nul 2>&1
del /q "%TEMP%\pharmachat_frontend.bat" >nul 2>&1

echo  [4/4] Dung Docker containers...
docker compose down

:: ngrok intentionally left running — its free domain is fixed per account, so
:: keeping it alive means the Facebook webhook URL stays valid across restarts.
:: To close it:  powershell -File scripts\tunnel.ps1 -Stop
echo      Giu nguyen ngrok de URL Facebook van hieu luc. Dung: scripts\tunnel.ps1 -Stop

echo.
echo  ============================================
echo    Da dung tat ca!
echo  ============================================
echo.
pause
