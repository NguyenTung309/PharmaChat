# Huong dan chay PharmaChat voi Docker

## Yeu cau

- **Docker Desktop**: https://www.docker.com/products/docker-desktop/
- **RAM**: Toi thieu 4GB (khuyen nghi 8GB)
- **Port trong**: 5000, 5001, 3000, 1433, 6379, 6333, 5672, 15672

---

## Cach chay

### Buoc 1: Cai Docker Desktop

1. Tai tu: https://www.docker.com/products/docker-desktop/
2. Cai dat va restart may neu can
3. Mo Docker Desktop, doi cho den khi icon Docker xanh (running)

### Buoc 2: Chay file start.bat

1. Mo folder `PharmaChat/scripts/`
2. Double-click vao **`start.bat`**
3. Doi qua trinh build va khoi dong (~5-10 phut lan dau)
4. Chon Y de mo trinh duyet

### Buoc 3: Login

1. Trinh duyet mo http://localhost:3000
2. Dang nhap:
   - **Email:** admin@huyensongkhoe.com
   - **Password:** admin123
3. Thay Inbox page -> thanh cong!

---

## Cac trang truy cap

| Trang | URL | Mo ta |
|---|---|---|
| Frontend | http://localhost:3000 | App chinh |
| API Swagger | http://localhost:5000/swagger | Test API endpoints |
| RabbitMQ | http://localhost:15672 | Message queue (guest/guest) |

---

## Cac script

| Script | Chuc nang |
|---|---|
| `scripts/start.bat` | Khoi dong toan bo he thong |
| `scripts/stop.bat` | Dung toan bo containers |
| `scripts/rebuild.bat` | Build lai sau khi code thay doi |

---

## Thay doi code va rebuild

Sau khi sua code, can build lai:

```
scripts/rebuild.bat
```

Hoac lenh tay:

```powershell
docker compose down
docker compose up -d --build
```

---

## Xem logs

```powershell
# Xem logs API
docker compose logs pharmachat-api

# Xem logs realtime
docker compose logs -f pharmachat-api

# Xem logs tat ca
docker compose logs
```

---

## Reset toan bo (xoa data)

```powershell
docker compose down -v
```

Sau do chay lai `start.bat` de seed data moi.

---

## Stop he thong

```powershell
scripts/stop.bat
```

Hoac:

```powershell
docker compose down
```

---

## Troubleshooting

| Van de | Giai phap |
|---|---|
| Docker khong chay | Mo Docker Desktop, doi den khi icon xanh |
| Port 5000 bi chiem | `netstat -ano | findstr :5000` -> kill process |
| API khong start | `docker compose logs pharmachat-api` -> xem loi |
| SQL Server loi | Kiem tra SA_PASSWORD >= 8 ky tu trong .env |
| Frontend khong load | Kiem tra API dang chay: curl http://localhost:5000/health |
| Build that bai | `docker compose down -v` -> chay lai `start.bat` |
| Het RAM | Dong cac app khong can thiet, tang RAM cho Docker |

---

## Cau hinh .env

File `.env` chua cac bien moi truong. Copy `.env.example` thanh `.env` va chinh sua truoc khi chay:

```env
# SQL Server
SA_PASSWORD=<your-strong-password-at-least-8-chars>

# JWT — generate with: openssl rand -base64 48
JWT_SIGNING_KEY=<random-32-char-or-longer-key>

# Embeddings (Vilao proxy or OpenAI)
EMBEDDING_API_KEY=YOUR_EMBEDDING_API_KEY
EMBEDDING_BASE_URL=https://api.vilao.ai/v1
EMBEDDING_MODEL=text-embedding-3-large

# LLM for AgentService
LLM_API_KEY=YOUR_VILAO_API_KEY
LLM_BASE_URL=https://api.vilao.ai/v1
LLM_MODEL=occ/claude-fable-5-1

# Meta (optional — cau hinh sau)
META_APP_ID=
META_APP_SECRET=
META_WEBHOOK_VERIFY_TOKEN=<your-webhook-secret>
META_ENCRYPTION_KEY=<random-32-char-key>
```

---

## Cau truc du an

```
PharmaChat/
├── docker-compose.yml          # 7 services
├── .env.example                # Template env vars
├── .env                        # Env vars (chinh sua)
├── scripts/
│   ├── start.bat               # Khoi dong
│   ├── stop.bat                # Dung
│   └── rebuild.bat             # Build lai
├── deploy/docker/
│   ├── Dockerfile.api          # API image
│   ├── Dockerfile.agent        # AgentService image
│   ├── Dockerfile.frontend     # Frontend image (nginx)
│   └── nginx.conf              # Nginx config
├── src/
│   ├── api/PharmaChat.Api/     # Backend API
│   ├── agents/                 # AgentService (gRPC)
│   ├── shared/                 # Domain + Infrastructure
│   └── pharmachat-web/         # Frontend (React)
├── proto/                      # gRPC contracts
├── tests/                      # Unit tests
└── PharmaChat-SDD/             # SDD documents
```

---

## Hotline

Neu gap van de, lien he:
- Email: admin@huyensongkhoe.com
- GitHub: (them link repo)

---

## Tao shortcut tren Desktop

Chay script de tao shortcut:

`powershell
cd scripts
powershell -ExecutionPolicy Bypass -File create-shortcut.ps1
`

Sau do se thay icon **PharmaChat** tren Desktop. Double-click de chay!
