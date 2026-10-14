@echo off
chcp 65001 >nul 2>&1
title PharmaChat - Rebuild

echo ============================================
echo   PharmaChat - Rebuild Docker
echo ============================================
echo.

cd /d "%~dp0.."

echo Dung containers cu...
docker compose down >nul 2>&1

echo Build lai...
docker compose up -d --build

echo.
echo Hoan thanh! Nhan phim bat ky de dong...
pause >nul
