@echo off
chcp 65001 >nul 2>&1
title PharmaChat - Rebuild

echo ============================================
echo   PharmaChat - Rebuild Docker
echo ============================================
echo.

cd /d "%~dp0.."
set "COMPOSE_ENV_FILES=%CD%\.env"
if not exist "%COMPOSE_ENV_FILES%" set "COMPOSE_ENV_FILES=%~dp0..\..\..\.env"

echo Dung containers cu...
docker compose down >nul 2>&1

echo Build lai...
docker compose up -d --build

echo.
echo Hoan thanh! Nhan phim bat ky de dong...
pause >nul
