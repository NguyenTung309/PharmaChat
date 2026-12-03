using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Auth;
using PharmaChat.Domain.KnowledgeBase;
using PharmaChat.Domain.Tenants;

namespace PharmaChat.Api.Services;

public sealed class SeedDataService
{
    private readonly AppDbContext _db;
    private readonly ILogger<SeedDataService> _logger;
    private readonly IConfiguration _configuration;

    public SeedDataService(AppDbContext db, ILogger<SeedDataService> logger, IConfiguration configuration)
    {
        _db = db;
        _logger = logger;
        _configuration = configuration;
    }

    public async Task SeedAsync(CancellationToken ct = default)
        => await _db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            await SeedCoreAsync(ct);
        });

    private async Task SeedCoreAsync(CancellationToken ct)
    {
        if (await _db.Tenants.AnyAsync(ct))
        {
            _logger.LogInformation("Database already seeded, skipping");
            return;
        }

        _logger.LogInformation("Seeding database...");

        var initialPassword = _configuration["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(initialPassword) || initialPassword.Length < 12 ||
            initialPassword.StartsWith("__", StringComparison.Ordinal) || initialPassword.Contains("YOUR_", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Set Seed:AdminPassword to a non-placeholder password of at least 12 characters before first startup.");

        await using var transaction = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(ct) : null;

        // 1. Tenant
        var tenant = Tenant.Create(Guid.Parse("a1b2c3d4-e5f6-7890-abcd-ef1234567890"), "huyen-song-khoe", "Huyen Song Khoe", "pro");
        _db.Tenants.Add(tenant);
        await _db.SaveChangesAsync(ct);

        // 2. Roles
        var adminRole = Role.Create(tenant.Id, "Admin", "Quan tri vien he thong");
        var saleRole = Role.Create(tenant.Id, "Sale", "Nhan vien ban hang");
        _db.Roles.Add(adminRole);
        _db.Roles.Add(saleRole);
        await _db.SaveChangesAsync(ct);

        // 3. Admin user (PBKDF2 — see AuthService.HashPassword; SHA256 kept for legacy verification)
        var adminHash = CreateAdminHash(initialPassword);
        var adminUser = User.Create(tenant.Id, "Admin PharmaChat", "admin@huyensongkhoe.com", adminHash);
        adminUser.RequirePasswordChange();
        _db.Users.Add(adminUser);
        await _db.SaveChangesAsync(ct);

        _db.UserRoles.Add(new UserRole { UserId = adminUser.Id, RoleId = adminRole.Id });
        await _db.SaveChangesAsync(ct);

        // 4. KB Modules
        var modules = new[]
        {
            KbModule.Create(tenant.Id, "san-pham", "San pham", "Thong tin san pham: thanh phan, cong dung, lieu dung, gia"),
            KbModule.Create(tenant.Id, "faq", "FAQ", "Cau hoi pho bien: cach dung, bao quan, van chuyen"),
            KbModule.Create(tenant.Id, "chinh-sach", "Chinh sach", "Doi tra, thanh toan, bao mat"),
            KbModule.Create(tenant.Id, "compliance", "Compliance", "Canh bao y te, quyen dinh quang cao thuoc"),
            KbModule.Create(tenant.Id, "chat-history", "Chat History", "Mau chat thanh cong tu sale"),
        };
        _db.KbModules.AddRange(modules);
        await _db.SaveChangesAsync(ct);

        // 5. KB Content — San pham
        var sanPhamContent = @"# San pham Huyen Song Khoe

## Boganic Premium (Traphaco)

**Phan loai:** TPCN (Thuc pham bo sung)

**Thanh phan:**
- Cao Gan (Silymarin): 80mg
- Cao Nga Tru Bo: 50mg
- Vitamin B1: 5mg
- Vitamin B6: 5mg
- Vitamin B12: 5mcg

**Cong dung:**
- Ho tro men gan, giam AST/ALT
- Tang cuong chuc nang giai doc gan
- Bao ve te bao gan khoi doc hai

**Lieu dung:**
- Nguoi lon: 1-2 vien/ngay, uong sau an
- Tre em tren 12 tuoi: 1 vien/ngay

**Gia:** 210.000d/hop (30 vien)

**Luu y:** Tham khao y kien bac si truoc khi dung.

---

## San pham 2

**Phan loai:** TPCN

**Cong dung:** Ho tro suc khoe tong the

**Gia:** 180.000d/hop

**Luu y:** Tham khao y kien bac si truoc khi dung.";

        var sanPhamModule = modules.First(m => m.Code == "san-pham");
        var sanPhamVersion = KbVersion.Create(sanPhamModule.Id, 1, sanPhamContent, adminUser.Id);
        sanPhamVersion.Deploy();
        _db.KbVersions.Add(sanPhamVersion);
        await _db.SaveChangesAsync(ct);
        sanPhamModule.ActivateVersion(sanPhamVersion.Id);
        await _db.SaveChangesAsync(ct);

        // 6. KB Content — FAQ
        var faqContent = @"# Cau hoi pho bien

## Cach dung Boganic Premium
Uong 1-2 vien/ngay, sau an. Nen uong lien tuc tu 1-3 thang de thay ro hieu qua.

## Bao quan
Nhu tai thoi mat, tranh anh sang truc tiep. Dat o noi kho mat, 25-30 do C.

## Han su dung
24 thang tu ngay san xuat. Xem tren hop.

## Van chuyen
Giao hang toan quoc. Phi van chuyen 30.000d. Mien phi van chuyen cho don tren 500.000d.

## Co khuyen mai khong?
Co, giam 10% khi mua 2 hop tro len. Lien he hotline de biet them chuong trinh khuyen mai hien tai.

## Co the mua o dau?
Mua truc tiep tai nha thuoc, hoac dat hang qua Messenger de duoc giao hang tan noi.

## Thoi gian giao hang
Noi thanh: 1-2 ngay. Ngoai thanh: 3-5 ngay lam viec.

## Doi tra nhu the nao?
Doi tra trong 7 ngay neu san pham bi loi hoac khong dung mo ta. Lien he hotline de duoc huong dan.";

        var faqModule = modules.First(m => m.Code == "faq");
        var faqVersion = KbVersion.Create(faqModule.Id, 1, faqContent, adminUser.Id);
        faqVersion.Deploy();
        _db.KbVersions.Add(faqVersion);
        await _db.SaveChangesAsync(ct);
        faqModule.ActivateVersion(faqVersion.Id);
        await _db.SaveChangesAsync(ct);

        // 7. KB Content — Chinh sach
        var chinhSachContent = @"# Chinh sach Huyen Song Khoe

## Chinh sach doi tra
- Doi tra trong vong 7 ngay ke tu ngay nhan hang
- San pham phai con nguyen voi, chua su dung
- Hoan tien 100% neu san pham bi loi

## Phi van chuyen
- Noi thanh: 30.000d
- Ngoai thanh: 30.000d
- Mien phi cho don tren 500.000d

## Phuong thuc thanh toan
- COD (thu tien khi nhan hang)
- Chuyen kho ngan hang
- Vi dien tu (Momo, ZaloPay)

## Bao mat thong tin
- Thong tin khach hang duoc bao mat tuyet doi
- Khong chia se cho ba pham thu ba
- Chi su dung de tu van va giao hang";

        var chinhSachModule = modules.First(m => m.Code == "chinh-sach");
        var chinhSachVersion = KbVersion.Create(chinhSachModule.Id, 1, chinhSachContent, adminUser.Id);
        chinhSachVersion.Deploy();
        _db.KbVersions.Add(chinhSachVersion);
        await _db.SaveChangesAsync(ct);
        chinhSachModule.ActivateVersion(chinhSachVersion.Id);
        await _db.SaveChangesAsync(ct);

        // 8. KB Content — Compliance
        var complianceContent = @"# Quy tac Compliance

## Bat buoc disclaimer
Moi phan hoi goi den san pham PHAI co disclaimer: 'Tham khao y kien bac si truoc khi dung'

## Block thuoc ke don
AI KHONG duoc tu van ve thuoc ke don (can don thuoc). Chi tu van san pham chuc nang/TPCN.

## Khong dam bao chua benh
AI KHONG duoc hua hanh 'chua benh', 'dam bao co hieu qua'. Chi noi 'ho tro', 'giup cai thien'.

## Trieu chung nang
Neu khach mo ta: dau nguc, kho tho nghiem trong, mat tinh than, dau dau cuc do -> ESCALATE ngay: 'Vui long lien he bac si ngay lap tuc'

## Phan loai san pham
- OTC: Khong can ke don (Boganic Premium)
- TPCN: Thuc pham bo sung (khong phai thuoc)

## Tu choi tu van
- Neu khach hoi ve thuoc ke don -> 'Chung toi chi tu van san pham chuc nang/TPCN. Vui long lien he bac si de duoc tu van ve thuoc ke don.'
- Neu khach mo ta trieu chung nang -> 'Vui long lien he bac si ngay lap tuc de duoc kham va tu van.'";

        var complianceModule = modules.First(m => m.Code == "compliance");
        var complianceVersion = KbVersion.Create(complianceModule.Id, 1, complianceContent, adminUser.Id);
        complianceVersion.Deploy();
        _db.KbVersions.Add(complianceVersion);
        await _db.SaveChangesAsync(ct);
        complianceModule.ActivateVersion(complianceVersion.Id);
        await _db.SaveChangesAsync(ct);

        if (transaction is not null) await transaction.CommitAsync(ct);
        _logger.LogInformation("Database seeded successfully: tenant={TenantId}, admin={AdminEmail}", tenant.Id, adminUser.Email);
    }

    private static string CreateAdminHash(string password)
    {
        const int saltSize = 16;
        const int hashSize = 32;
        const int iterations = 100_000;
        const string prefix = "v2.";
        var salt = RandomNumberGenerator.GetBytes(saltSize);
        using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, iterations, HashAlgorithmName.SHA256);
        var hash = pbkdf2.GetBytes(hashSize);
        return $"{prefix}{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }
}

