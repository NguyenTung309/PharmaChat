# PharmaChat

Đây là checkout chứa code sản phẩm đang được phát triển, branch
`feat/pharmachat-completion-t01`. [Kế hoạch tiếp tục](docs/.sdd/README.md).

## Build

```powershell
dotnet build PharmaChat.sln
cd src/pharmachat-web
npm ci
npm run build
```

Solution chỉ chứa Domain, Infrastructure, Agents.Core, API, AgentService và
DocumentWorker. Worker PDF được build/copy bởi `Directory.Build.targets`.

## Khởi động khi cần

`scripts/start.bat` dùng `.env` ở đây hoặc file `.env` tại root repository.
Script khởi động services; API startup có thể chạy migrations/bootstrap, nên chỉ
chạy trên stack đã được chọn. Docker Compose trực tiếp cần truyền `--env-file ..\..\.env`
nếu sử dụng cấu hình root. Giữ nguyên project/volume đang chứa dữ liệu khi vận hành.

SQL là nguồn dữ liệu chính; Qdrant chứa vectors; originals dùng storage cấu hình.
Migrations nằm ở `deploy/migrations`. VietQR vẫn hoãn tích hợp và mặc định tắt.

Ngày 19/11/2026 đã xóa tests, test harness, demo/prototype, evidence và cache theo
yêu cầu người dùng. Các plan tương lai vẫn giữ tiêu chí kiểm thử; cần tạo lại kiểm
chứng phù hợp khi implement. [Trạng thái sau cleanup](docs/.sdd/CURRENT-STATE.md).
