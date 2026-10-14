# Huong dan trien khai PharmaChat

## Yeu cau he thong

| Hang muc | Toi thieu | Khuyen nghi |
|---|---|---|
| RAM | 4GB | 8GB |
| Disk | 20GB | 50GB |
| CPU | 2 core | 4 core |
| OS | Ubuntu 22.04+ / Windows 10+ | Ubuntu 22.04 LTS |
| Docker | 24.0+ | 25.0+ |

---

## Cau hinh moi truong

### File .env

```env
# SQL Server — REQUIRED, min 8 chars, set your own strong value
SA_PASSWORD=<your-strong-password>

# Redis
REDIS_PASSWORD=

# RabbitMQ
RABBITMQ_USER=guest
RABBITMQ_PASS=guest

# Embeddings (Vilao proxy or OpenAI) — REQUIRED for KB/RAG
EMBEDDING_API_KEY=YOUR_EMBEDDING_API_KEY
EMBEDDING_BASE_URL=https://api.vilao.ai/v1
EMBEDDING_MODEL=text-embedding-3-large

# LLM for AgentService (Vilao proxy) — REQUIRED for AI replies
LLM_API_KEY=YOUR_VILAO_API_KEY
LLM_BASE_URL=https://api.vilao.ai/v1
LLM_MODEL=occ/claude-fable-5-1

# JWT — REQUIRED, generate with: openssl rand -base64 48
JWT_SIGNING_KEY=<random-32-char-or-longer-key>

# Meta Business Suite
META_APP_ID=YOUR_META_APP_ID
META_APP_SECRET=YOUR_META_APP_SECRET
# REQUIRED for webhook verification — pick your own secret
META_WEBHOOK_VERIFY_TOKEN=<your-webhook-secret>
# REQUIRED for page-token encryption — 32 random chars, generate with: openssl rand -hex 16
META_ENCRYPTION_KEY=<random-32-char-key>
```

**Luu y quan trong:**
- `SA_PASSWORD` phai >= 8 ky tu (tu dat, khong commit vao git)
- `META_ENCRYPTION_KEY` phai dung 32 ky tu (AES-256)
- `JWT_SIGNING_KEY` phai >= 32 ky tu — sinh bang `openssl rand -base64 48`
- `META_WEBHOOK_VERIFY_TOKEN` va `META_ENCRYPTION_KEY` phai tu dat, moi deployment khac nhau

---

## Docker Compose

### Khoi dong

```bash
# Clone repo
git clone <repo-url>
cd PharmaChat

# Cau hinh env
cp .env.example .env
# Chinh sua .env

# Khoi dong
docker compose up -d --build
```

### Kiem tra trang thai

```bash
# Kiem tra tat ca containers
docker compose ps

# Kiem tra logs
docker compose logs -f pharmachat-api

# Kiem tra health
curl http://localhost:5000/health
```

### Dung

```bash
docker compose down
```

### Reset data (xoa toan bo)

```bash
docker compose down -v
docker compose up -d --build
```

---

## Services

| Service | Port | Muc dich | Quan ly |
|---|---|---|---|
| sqlserver | 1433 | Database | SQL Server Management |
| redis | 6379 | Cache | redis-cli |
| qdrant | 6333 | Vector store | http://localhost:6333/dashboard |
| rabbitmq | 5672/15672 | Message queue | http://localhost:15672 (guest/guest) |
| pharmachat-api | 5000 | Backend API | Swagger: http://localhost:5000/swagger |
| pharmachat-agent | 5001 | gRPC Agent | gRPC port |
| frontend | 3000 | React UI | http://localhost:3000 |

---

## Cau hinh Meta Business Suite

### Buoc 1: Tao Facebook App

1. Truy cap https://developers.facebook.com/
2. Tao App moi > Chon loai "Business"
3. Them product "Messenger" va "Instagram"

### Buoc 2: Cau hinh Webhook

1. Vao Messenger > Settings > Webhooks
2. Callback URL: `https://your-domain.com/api/webhooks/meta`
3. Verify Token: dat gia tri `META_WEBHOOK_VERIFY_TOKEN` trong `.env`
4. Subscribe to: messages, messaging_postbacks

### Buoc 3: Lay Page Access Token

1. Vao Messenger > Settings > Access Tokens
2. Chon trang can ket noi
3. Lay Page Access Token

### Buoc 4: Cau hinh trong PharmaChat

1. Dang nhap PharmaChat > Admin > Meta
2. Nhap App ID, App Secret
3. Click "Ket noi Facebook"
4. Dang nhap Facebook va cap quyen
5. Chon trang can ket noi

---

## Backup & Restore

### Backup SQL Server

```bash
# Backup database
docker exec -t pharmachat-sqlserver /opt/mssql-tools/bin/sqlcmd \
  -S localhost -U SA -P "$SA_PASSWORD" \
  -Q "BACKUP DATABASE pharmachat TO DISK = '/var/opt/mssql/backup/pharmachat.bak'"

# Copy backup ra ngoai
docker cp pharmachat-sqlserver:/var/opt/mssql/backup/pharmachat.bak ./backup/
```

### Restore SQL Server

```bash
# Copy backup vao container
docker cp ./backup/pharmachat.bak pharmachat-sqlserver:/var/opt/mssql/backup/

# Restore
docker exec -t pharmachat-sqlserver /opt/mssql-tools/bin/sqlcmd \
  -S localhost -U SA -P "$SA_PASSWORD" \
  -Q "RESTORE DATABASE pharmachat FROM DISK = '/var/opt/mssql/backup/pharmachat.bak' WITH REPLACE"
```

### Backup Qdrant

```bash
# Qdrant data luu trong volume
docker cp pharmachat-qdrant:/qdrant/storage ./backup/qdrant-storage
```

---

## Monitoring

### Health Checks

```bash
# API health
curl http://localhost:5000/health

# Qdrant
curl http://localhost:6333/healthz

# RabbitMQ
curl -u guest:guest http://localhost:15672/api/overview
```

### Logs

```bash
# API logs
docker compose logs -f pharmachat-api

# Agent logs
docker compose logs -f pharmachat-agent

# Tat ca logs
docker compose logs -f
```

### Dashboards

| Service | URL | Login |
|---|---|---|
| RabbitMQ | http://localhost:15672 | guest/guest |
| Qdrant | http://localhost:6333/dashboard | — |

---

## Scaling Notes

### VPS 8GB RAM (MVP)

- Chay du 7 services
- 1 API instance, 1 Agent instance
- Qdrant + Redis + SQL Server + RabbitMQ

### Tang RAM (> 8GB)

- Tang Qdrant memory allocation
- Tang Redis maxmemory
- Them API instances (load balancer)

### Multi-instance API

- Su dung Docker Swarm hoac Kubernetes
- Redis lam shared cache + SignalR backplane
- RabbitMQ cho message queue (da co tu TASK-22)

---

## Troubleshooting

| Van de | Giai phap |
|---|---|
| Docker khong chay | Mo Docker Desktop, doi den khi icon xanh |
| Port bi chiem | `netstat -ano | findstr :PORT` -> kill process |
| API khong start | `docker compose logs pharmachat-api` -> xem loi |
| SQL Server loi | Kiem tra SA_PASSWORD >= 8 ky tu |
| Frontend khong load | Kiem tra API: `curl http://localhost:5000/health` |
| Build that bai | `docker compose down -v` -> chay lai |
| Het RAM | Dong app khong can thiet, tang RAM cho Docker |
| Webhook khong nhan | Kiem tra HTTPS, Firewall, Meta App Secret |
| AI tra loi cham | Kiem tra OpenAI/Anthropic API key, network |

---

## Uptime

```bash
# Khoi dong lai sau reboot
docker compose up -d

# Hoac them vao systemd (Linux)
# Tao file /etc/systemd/system/pharmachat.service
# Enable va start
```