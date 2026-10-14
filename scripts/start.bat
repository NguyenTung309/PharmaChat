@echo off
setlocal EnableDelayedExpansion
chcp 65001 >nul 2>&1
title PharmaChat - Start All Services
cd /d "%~dp0.."

echo.
echo  ============================================
echo    PharmaChat - AI Agent Chat cho Duoc Pham
echo  ============================================

:: --- 1. CHECK DOCKER -------------------------------------------------------
echo.
echo  [1/6] Kiem tra Docker...
docker version >nul 2>&1
if %errorlevel% neq 0 (
    echo.
    echo  [X] Chua cai Docker hoac Docker chua chay.
    echo      Cai: https://www.docker.com/products/docker-desktop/
    echo      Mo Docker Desktop truoc khi chay lai.
    goto :pause_exit
)
docker info >nul 2>&1
if %errorlevel% neq 0 (
    echo.
    echo  [X] Docker dang dong! Mo Docker Desktop len roi thu lai.
    goto :pause_exit
)
echo  [v] Docker san sang.

:: --- 2. CHECK / CREATE .env ------------------------------------------------
echo.
echo  [2/6] Kiem tra .env...
if exist ".env" (
    echo  [v] .env da co san.
    goto :env_done
)
echo  [!] Chua co .env - dang tao voi gia tri dev mac dinh...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$k = [Convert]::ToBase64String((1..48 | ForEach-Object {[byte](Get-Random -Max 256)})); $s = @('SA_PASSWORD=PharmaChat2024!Strong','REDIS_PASSWORD=','RABBITMQ_USER=guest','RABBITMQ_PASS=guest',('JWT_SIGNING_KEY=' + $k),'EMBEDDING_API_KEY=dummy','EMBEDDING_BASE_URL=https://api.openai.com/v1','EMBEDDING_MODEL=text-embedding-3-large','LLM_API_KEY=dummy','LLM_BASE_URL=https://api.vilao.ai/v1','LLM_MODEL=occ/claude-fable-5-1','META_APP_ID=','META_APP_SECRET=','META_WEBHOOK_VERIFY_TOKEN=test_verify_token','META_ENCRYPTION_KEY=0123456789abcdef0123456789abcdef','AGENT_API_KEY=','OPENAI_API_KEY=dummy','OPENAI_BASE_URL=https://api.openai.com/v1'); $s | Set-Content -Path '.env' -Encoding UTF8 -Force"
if exist ".env" (
    echo  [v] Da tao .env.
) else (
    echo  [X] Tao .env that bai - tao thu cong tu .env.example
    goto :pause_exit
)
:env_done

:: Load JWT_SIGNING_KEY into env (appsettings placeholder triggers startup throw otherwise)
for /f "tokens=1,* delims==" %%A in ('findstr /b "JWT_SIGNING_KEY=" .env') do set "Jwt__SigningKey=%%B"
:: Load Meta webhook verify token — dotnet run does NOT read .env, only env vars.
:: Without this, MetaEndpoints.VerifyWebhookAsync compares against "" and Facebook verify fails.
for /f "tokens=1,* delims==" %%A in ('findstr /b "META_WEBHOOK_VERIFY_TOKEN=" .env') do set "Meta__WebhookVerifyToken=%%B"
:: Meta app credentials — MetaService reads these from IConfiguration, never from
:: the meta_configs table (SaveConfigAsync writes to DB but no reader exists).
for /f "tokens=1,* delims==" %%A in ('findstr /b "META_APP_ID=" .env') do set "Meta__AppId=%%B"
for /f "tokens=1,* delims==" %%A in ('findstr /b "META_APP_SECRET=" .env') do set "Meta__AppSecret=%%B"
:: EncryptToken throws immediately if empty — needed on the first OAuth exchange.
for /f "tokens=1,* delims==" %%A in ('findstr /b "META_ENCRYPTION_KEY=" .env') do set "Meta__EncryptionKey=%%B"
set "ASPNETCORE_ENVIRONMENT=Development"

:: --- 3. START DOCKER INFRASTRUCTURE ----------------------------------------
echo.
echo  [3/6] Khoi dong Docker infrastructure...
docker compose up -d redis qdrant rabbitmq
if %errorlevel% neq 0 (
    echo  [X] Docker compose that bai! Kiem tra Docker.
    goto :pause_exit
)
echo  [v] Redis, Qdrant, RabbitMQ da khoi dong (SQL Server: local Windows Auth).

:: --- 4. WAIT FOR LOCAL SQL SERVER ------------------------------------------
echo.
echo  [4/6] Kiem tra SQL Server local (Windows Auth)...
set /a "_retry=0"
:wait_sql
powershell -NoProfile -Command "try { $c = New-Object System.Data.SqlClient.SqlConnection('Server=localhost;Database=master;Integrated Security=True;TrustServerCertificate=True'); $c.Open(); $c.Close(); exit 0 } catch { exit 1 }" >nul 2>&1
if %errorlevel% equ 0 goto :sql_ready
set /a "_retry+=1"
if %_retry% geq 15 (
    echo  [!] SQL Server local khua phan hoi sau 45s.
    echo      Kiem tra service MSSQLSERVER da chay chua ^(services.msc^).
    goto :sql_ready
)
echo      Dang doi... (%_retry%/15)
timeout /t 3 /nobreak >nul
goto :wait_sql
:sql_ready
echo  [v] SQL Server local san sang.

:: --- 5. START ALL SERVICES ------------------------------------------------
echo.
echo  [5/6] Khoi dong services (mo cua so rieng)...

:: Kill old processes on our ports (exact port match with regex)
for /f "tokens=5" %%p in ('netstat -ano 2^>nul ^| findstr /r "LISTENING" ^| findstr /r /c:":5000[^0-9]"') do (
    taskkill /PID %%p /F >nul 2>&1
)
for /f "tokens=5" %%p in ('netstat -ano 2^>nul ^| findstr /r "LISTENING" ^| findstr /r /c:":5001[^0-9]"') do (
    taskkill /PID %%p /F >nul 2>&1
)
for /f "tokens=5" %%p in ('netstat -ano 2^>nul ^| findstr /r "LISTENING" ^| findstr /r /c:":3001[^0-9]"') do (
    taskkill /PID %%p /F >nul 2>&1
)

:: Check dotnet
dotnet --version >nul 2>&1
if %errorlevel% neq 0 (
    echo  [X] Chua cai .NET SDK 8.0 - cai tu https://dotnet.microsoft.com/download
    goto :pause_exit
)

:: Save ROOT as short 8.3 path to avoid spaces-in-path issues with nested quotes
for %%I in ("%~dp0..") do set "ROOT=%%~fI"
for %%I in ("!ROOT!") do set "ROOT_SHORT=%%~sI"

:: ------------------------------------------------------------------
:: KEY FIX: Use cmd /k (keep window open) + write a small temp .bat
:: for each service so path-with-spaces never breaks.
:: ------------------------------------------------------------------

:: AgentService (gRPC :5001)
set "_SVC_BAT=%TEMP%\pharmachat_agent.bat"
(
    echo @echo off
    echo title PharmaChat-AgentService [gRPC :5001]
    echo cd /d "!ROOT!"
    echo echo === AgentService starting... ===
    echo dotnet run --project src/agents/PharmaChat.AgentService --no-launch-profile
    echo echo.
    echo echo === AgentService da dung. Nhan phim bat ky de dong... ===
    echo pause ^>nul
) > "!_SVC_BAT!"
start "PharmaChat-AgentService [gRPC :5001]" /min cmd /k "call "!_SVC_BAT!""
echo      - AgentService  (gRPC :5001)  [minimized]

:: API (HTTP :5000)
set "_API_BAT=%TEMP%\pharmachat_api.bat"
(
    echo @echo off
    echo title PharmaChat-API [HTTP :5000]
    echo cd /d "!ROOT!"
    echo set "ASPNETCORE_ENVIRONMENT=Development"
    echo set "Jwt__SigningKey=!Jwt__SigningKey!"
    echo set "Meta__AppId=!Meta__AppId!"
    echo set "Meta__AppSecret=!Meta__AppSecret!"
    echo set "Meta__WebhookVerifyToken=!Meta__WebhookVerifyToken!"
    echo set "Meta__EncryptionKey=!Meta__EncryptionKey!"
    echo echo === API starting... ===
    echo echo [API] Meta__AppId=!Meta__AppId!
    echo echo [API] Meta__AppSecret is set: YES
    echo echo [API] Meta__WebhookVerifyToken is set: YES
    echo dotnet run --project src/api/PharmaChat.Api --urls http://localhost:5000 --no-launch-profile
    echo echo.
    echo echo === API da dung. Nhan phim bat ky de dong... ===
    echo pause ^>nul
) > "!_API_BAT!"
start "PharmaChat-API [HTTP :5000]" cmd /k "call "!_API_BAT!""
echo      - API            (HTTP :5000)

:: Frontend (Vite :3001)
where npm >nul 2>&1
if %errorlevel% neq 0 (
    echo  [!] Chua cai Node.js/npm - bo qua Frontend. Cai tu https://nodejs.org/
    goto :skip_frontend
)
set "_FE_BAT=%TEMP%\pharmachat_frontend.bat"
if not exist "src\pharmachat-web\node_modules" (
    echo      - Frontend: dang npm install ^(co the mat 1-2 phut^)...
    (
        echo @echo off
        echo title PharmaChat-Frontend [Vite :3001]
        echo cd /d "!ROOT!\src\pharmachat-web"
        echo echo === Frontend: npm install... ===
        echo call npm install
        echo echo === Frontend: npm run dev... ===
        echo call npm run dev
        echo echo.
        echo echo === Frontend da dung. Nhan phim bat ky de dong... ===
        echo pause ^>nul
    ) > "!_FE_BAT!"
) else (
    (
        echo @echo off
        echo title PharmaChat-Frontend [Vite :3001]
        echo cd /d "!ROOT!\src\pharmachat-web"
        echo echo === Frontend: npm run dev... ===
        echo call npm run dev
        echo echo.
        echo echo === Frontend da dung. Nhan phim bat ky de dong... ===
        echo pause ^>nul
    ) > "!_FE_BAT!"
)
start "PharmaChat-Frontend [Vite :3001]" cmd /k "call "!_FE_BAT!""
echo      - Frontend       (Vite :3001)
:skip_frontend
echo  [v] Tat ca services dang khoi dong.

:: --- 6. WAIT FOR API + OPEN BROWSER ----------------------------------------
echo.
echo  [6/6] Doi API san sang va mo trinh duyet...
set /a "_retry=0"
:wait_api
timeout /t 2 /nobreak >nul
curl -sf -o nul http://localhost:5000/health >nul 2>&1
if %errorlevel% equ 0 goto :api_ready
set /a "_retry+=1"
if %_retry% geq 20 (
    echo  [!] API chua san sang sau 40s. Mo browser thu cong: http://localhost:5000/swagger
    goto :api_ready
)
echo      Dang doi API... (%_retry%/20)
goto :wait_api
:api_ready

:: Start ngrok only if not already running — ngrok's free domain is fixed per
:: account, so leaving it alive keeps the URL (and the Facebook webhook) valid.
tasklist /fi "imagename eq ngrok.exe" 2>nul | find /i "ngrok.exe" >nul
if errorlevel 1 (
    echo.
    echo      Bat ngrok tunnel ^(Meta webhook public URL^)...
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tunnel.ps1" -Patch
    if errorlevel 1 (
        echo      [!] ngrok khong chay - Facebook webhook se khong hoat dong.
        echo          Cai dat: ngrok config add-authtoken ^<TOKEN^>
    ) else (
        echo      [!] Da them RedirectUri moi — restart API de ap dung.
    )
) else (
    echo      - ngrok         ^(da chay, giu nguyen URL^)
)

start "" "http://localhost:3001"

echo.
echo  ============================================
echo    PharmaChat san sang!
echo  ============================================
echo.
echo    Frontend:  http://localhost:3001
echo    API:       http://localhost:5000
echo    Swagger:   http://localhost:5000/swagger
echo    Agent:     gRPC localhost:5001
echo    RabbitMQ:  http://localhost:15672 (guest/guest)
echo.
echo    Meta webhook:  chay lai  .\scripts\tunnel.ps1  de lay URL + Verify Token
echo.
echo    Login:  admin@huyensongkhoe.com / admin123
echo.
echo  ============================================
echo    Dong: chay scripts\stop.bat hoac dong truc tiep cac cua so
echo  ============================================
echo.
goto :pause_ok

:pause_exit
echo.
echo  [!] Co loi xay ra - xem thong bao tren. Nhan phim bat ky de dong...
pause >nul
exit /b 1

:pause_ok
pause
