using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Domain.Agents;
using PharmaChat.Domain.Auth;
using PharmaChat.Domain.Common;
using PharmaChat.Domain.Compliance;
using PharmaChat.Domain.Contacts;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Integrations;
using PharmaChat.Domain.KnowledgeBase;
using PharmaChat.Domain.LlmConfig;
using PharmaChat.Domain.Tenants;
using PharmaChat.Domain.Jobs;
using PharmaChat.Domain.Notifications;
using PharmaChat.Domain.Audit;
using PharmaChat.Domain.Orders;

namespace PharmaChat.Api.Persistence;

public sealed class AppDbContext : DbContext
{
    private readonly Guid _tenantId;

    /// <summary>
    /// Exposed for TenantModelCacheKeyFactory so each tenant gets its own cached model.
    /// </summary>
    internal Guid ModelTenantId => _tenantId;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantAccessor tenantAccessor)
        : base(options)
    {
        _tenantId = tenantAccessor.TenantId;
    }

    // Tenants & Auth
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    // Contacts
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<ContactMemory> ContactMemories => Set<ContactMemory>();

    // Conversations
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<InboundEvent> InboundEvents => Set<InboundEvent>();
    public DbSet<ChatEvent> ChatEvents => Set<ChatEvent>();

    // Knowledge Base
    public DbSet<KbModule> KbModules => Set<KbModule>();
    public DbSet<KbVersion> KbVersions => Set<KbVersion>();
    public DbSet<KbPublishOperation> KbPublishOperations => Set<KbPublishOperation>();
    public DbSet<KbDocument> KbDocuments => Set<KbDocument>();
    public DbSet<KbTestCase> KbTestCases => Set<KbTestCase>();
    public DbSet<KbSuggestion> KbSuggestions => Set<KbSuggestion>();

    // Compliance
    public DbSet<ComplianceLog> ComplianceLogs => Set<ComplianceLog>();

    // Agents
    public DbSet<AgentSession> AgentSessions => Set<AgentSession>();
    public DbSet<AgentTrace> AgentTraces => Set<AgentTrace>();
    public DbSet<AiProviderTestRecord> AiProviderTests => Set<AiProviderTestRecord>();

    // Integrations
    public DbSet<MetaConfig> MetaConfigs => Set<MetaConfig>();
    public DbSet<MetaConnection> MetaConnections => Set<MetaConnection>();
    public DbSet<MetaAsset> MetaAssets => Set<MetaAsset>();
    public DbSet<MetaOAuthState> MetaOAuthStates => Set<MetaOAuthState>();

    // LLM Config
    public DbSet<LlmConfig> LlmConfigs => Set<LlmConfig>();
    public DbSet<EmbeddingConfig> EmbeddingConfigs => Set<EmbeddingConfig>();
    public DbSet<BackgroundJob> BackgroundJobs => Set<BackgroundJob>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationRead> NotificationReads => Set<NotificationRead>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ConversationCart> ConversationCarts => Set<ConversationCart>();
    public DbSet<ConversationCartItem> ConversationCartItems => Set<ConversationCartItem>();
    public DbSet<SalesActionReceipt> SalesActionReceipts => Set<SalesActionReceipt>();
    public DbSet<BankSettings> BankSettings => Set<BankSettings>();
    public DbSet<PaymentImageAsset> PaymentImageAssets => Set<PaymentImageAsset>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderEvent> OrderEvents => Set<OrderEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Order>(e => {
            e.ToTable("orders", t => t.UseSqlOutputClause(false)); e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasAlternateKey(x => new { x.TenantId, x.ConversationId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.ConversationId, x.CheckoutCartRevision }).IsUnique();
            e.Property(x => x.Code).HasMaxLength(28).IsUnicode(false);
            e.Property(x => x.PaymentStatus).HasMaxLength(32).IsUnicode(false);
        });
        modelBuilder.Entity<OrderItem>(e => {
            e.ToTable("order_items", t => t.UseSqlOutputClause(false)); e.HasKey(x => x.Id);
            e.HasOne<Order>().WithMany().HasForeignKey(x => new { x.TenantId, x.OrderId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<OrderEvent>(e => {
            e.ToTable("order_events", t => t.UseSqlOutputClause(false)); e.HasKey(x => x.Id);
            e.Property(x => x.Kind).HasMaxLength(32).IsUnicode(false);
            e.Property(x => x.Sequence).ValueGeneratedOnAdd().HasDefaultValueSql("NEXT VALUE FOR message_sequence");
            e.HasOne<Order>().WithMany().HasForeignKey(x => new { x.TenantId, x.ConversationId, x.OrderId })
                .HasPrincipalKey(x => new { x.TenantId, x.ConversationId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<Conversation>().HasAlternateKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<PaymentImageAsset>(e =>
        {
            e.ToTable("payment_image_assets", table => table.UseSqlOutputClause(false));
            e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.ConversationId, x.Id });
            e.Property(x => x.Sha256).HasMaxLength(64).IsUnicode(false);
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => new { x.TenantId, x.ConversationId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<Message>().HasOne<PaymentImageAsset>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ConversationId, x.PaymentImageId })
            .HasPrincipalKey(x => new { x.TenantId, x.ConversationId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<BankSettings>(e =>
        {
            e.HasKey(x => x.TenantId);
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.NoAction);
            e.Property(x => x.BankBin).HasMaxLength(6).IsUnicode(false).UseCollation("Latin1_General_100_BIN2_UTF8");
            e.Property(x => x.BankName).HasMaxLength(128);
            e.Property(x => x.AccountNumber).HasMaxLength(34).IsUnicode(false).UseCollation("Latin1_General_100_BIN2_UTF8");
            e.Property(x => x.AccountName).HasMaxLength(128);
        });
        modelBuilder.Entity<SalesActionReceipt>(e => {
            e.HasKey(x => new { x.TenantId, x.ConversationId, x.SourceMessageId, x.ActionIndex });
            e.HasOne<Order>().WithMany().HasForeignKey(x => new { x.TenantId, x.ConversationId, x.OrderId })
                .HasPrincipalKey(x => new { x.TenantId, x.ConversationId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<ConversationCart>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.ConversationId }).IsUnique();
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.Property(x => x.RecipientName).HasMaxLength(256);
            e.Property(x => x.Phone).HasMaxLength(32);
            e.Property(x => x.Address).HasMaxLength(1024);
            e.Property(x => x.CheckState).HasMaxLength(32).IsUnicode(false);
            e.Property(x => x.CheckReason).HasMaxLength(64).IsUnicode(false);
            e.Property(x => x.QuoteFingerprint).HasMaxLength(64).IsUnicode(false);
            e.HasMany(x => x.Items).WithOne().HasForeignKey(x => new { x.TenantId, x.CartId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<ConversationCartItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.CartId, x.NormalizedCode }).IsUnique();
            e.Property(x => x.ProductCode).HasMaxLength(128);
            e.Property(x => x.NormalizedCode).HasMaxLength(128).UseCollation("Latin1_General_100_BIN2");
            e.Property(x => x.Name).HasMaxLength(512);
            e.Property(x => x.Unit).HasMaxLength(128);
            e.Property(x => x.ModuleCode).HasMaxLength(64);
            e.Property(x => x.ContentHash).HasMaxLength(64).IsUnicode(false);
            e.Property(x => x.ChunkHash).HasMaxLength(64).IsUnicode(false);
            e.Property(x => x.RowHash).HasMaxLength(64).IsUnicode(false);
        });

        modelBuilder.Entity<KbPublishOperation>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Action).HasMaxLength(16);
            e.HasIndex(x => new { x.TenantId, x.RequestId }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.JobId }).IsUnique();
            e.Property(x => x.ContentChecksum).HasMaxLength(64);
            e.Property(x => x.ModuleCode).HasMaxLength(64);
            e.HasOne<BackgroundJob>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<KbDocument>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.RequestId }).IsUnique();
            e.HasIndex(x => x.VersionId).IsUnique();
            e.Property(x => x.StorageKey).HasMaxLength(32);
            e.Property(x => x.OriginalName).HasMaxLength(255);
            e.Property(x => x.ContentType).HasMaxLength(128);
            e.Property(x => x.Extension).HasMaxLength(8);
            e.Property(x => x.Sha256).HasMaxLength(64);
            e.HasOne<KbVersion>().WithMany().HasForeignKey(x => x.VersionId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<BackgroundJob>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<InboundEvent>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.PageId).HasMaxLength(128);
            e.Property(x => x.ProviderMessageId).HasMaxLength(256);
            e.HasIndex(x => new { x.TenantId, x.PageId, x.ProviderMessageId }).IsUnique();
        });
        modelBuilder.Entity<ChatEvent>().HasKey(x => x.Id);

        modelBuilder.Entity<BackgroundJob>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasOne<BackgroundJob>().WithMany().HasForeignKey(x => new { x.TenantId, x.DependsOnJobId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.TenantId, x.Kind, x.DedupeKey }).IsUnique();
            e.Property(x => x.Kind).HasMaxLength(64);
            e.Property(x => x.DedupeKey).HasMaxLength(128);
            e.Property(x => x.Status).HasMaxLength(32);
            e.Property(x => x.LeaseOwner).HasMaxLength(128);
            e.Property(x => x.ProgressPhase).HasMaxLength(64);
            e.Property(x => x.ErrorCode).HasMaxLength(64);
        });
        modelBuilder.Entity<Notification>(e =>
        {
            e.HasOne<Order>().WithMany().HasForeignKey(x => new { x.TenantId, x.ConversationId, x.OrderId })
                .HasPrincipalKey(x => new { x.TenantId, x.ConversationId, x.Id }).OnDelete(DeleteBehavior.NoAction);
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.EventKey }).IsUnique();
            e.Property(x => x.EventKey).HasMaxLength(160);
            e.Property(x => x.Title).HasMaxLength(256);
            e.Property(x => x.Body).HasMaxLength(1024);
        });
        modelBuilder.Entity<NotificationRead>().HasKey(x => new { x.TenantId, x.NotificationId, x.UserId });
        modelBuilder.Entity<AuditLog>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.ActorType).HasMaxLength(16);
            e.Property(x => x.Action).HasMaxLength(64);
        });

        // Apply snake_case naming convention
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            entity.SetTableName(entity.GetTableName()?.ToSnakeCase());

            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(property.GetColumnName()?.ToSnakeCase());
            }
        }

        // Configure Tenant
        modelBuilder.Entity<Tenant>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Slug).HasMaxLength(64);
            entity.Property(e => e.DisplayName).HasMaxLength(256);
            entity.Property(e => e.PlanName).HasMaxLength(32);
            entity.Ignore(e => e.IsDeleted);
        });

        // Configure User
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.DisplayName).HasMaxLength(256);
            entity.Property(e => e.Email).HasMaxLength(256);
            entity.Property(e => e.PhoneNumber).HasMaxLength(32);
            entity.HasIndex(e => new { e.TenantId, e.Email }).IsUnique();
            entity.Ignore(e => e.IsDeleted);
        });

        // Configure Role
        modelBuilder.Entity<Role>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(64);
            entity.Property(e => e.Description).HasMaxLength(256);
            entity.HasIndex(e => new { e.TenantId, e.Name }).IsUnique();
            entity.Ignore(e => e.IsDeleted);
        });

        // Configure Permission
        modelBuilder.Entity<Permission>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Code).HasMaxLength(128);
            entity.Property(e => e.Description).HasMaxLength(256);
            entity.Ignore(e => e.IsDeleted);
        });

            // Configure KbSuggestion
    modelBuilder.Entity<KbSuggestion>(entity =>
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.ModuleCode).HasMaxLength(64);
        entity.Property(e => e.Status).HasMaxLength(16);
        entity.Ignore(e => e.IsDeleted);
    });

    // Decimal precision — avoid EF Core truncation warnings
    modelBuilder.Entity<AgentTrace>(entity =>
    {
        entity.Property(e => e.CostUsd).HasPrecision(18, 6);
    });
    modelBuilder.Entity<ContactMemory>(entity =>
    {
        entity.Property(e => e.Confidence).HasPrecision(5, 4);
    });
    modelBuilder.Entity<KbVersion>(entity =>
    {
        entity.ToTable("kb_versions", table => table.UseSqlOutputClause(false));
        entity.Property(e => e.AccuracyScore).HasPrecision(5, 4);
        entity.HasIndex(e => new { e.KbModuleId, e.Version }).IsUnique();
        entity.Ignore(e => e.CanEdit);
        entity.Property(e => e.SourceChecksum).HasMaxLength(64).IsUnicode(false);
        entity.HasAlternateKey(e => new { e.KbModuleId, e.Id });
        entity.HasOne<KbVersion>().WithMany().HasForeignKey(e => new { e.KbModuleId, e.SourceVersionId })
            .HasPrincipalKey(e => new { e.KbModuleId, e.Id }).OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<KbVersion>().WithMany().HasForeignKey(e => new { e.KbModuleId, e.BaseVersionId })
            .HasPrincipalKey(e => new { e.KbModuleId, e.Id }).OnDelete(DeleteBehavior.NoAction);
        entity.Property(e => e.PublishJobId).IsConcurrencyToken();
        entity.HasOne<BackgroundJob>().WithMany().HasForeignKey(e => e.PublishJobId).OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<BackgroundJob>().WithMany().HasForeignKey(e => e.IngestionJobId).OnDelete(DeleteBehavior.NoAction);
        entity.Property(e => e.ContentChecksum).HasMaxLength(64).HasComputedColumnSql(
            "CONVERT(VARCHAR(64),HASHBYTES('SHA2_256',CONVERT(VARCHAR(MAX),content_md COLLATE Latin1_General_100_BIN2_UTF8)),2)", stored: true);
        entity.Property(e => e.IngestionStatus).HasMaxLength(16);
        entity.Property(e => e.IngestionErrorCode).HasMaxLength(64);
    });
    modelBuilder.Entity<LlmConfig>(entity =>
    {
        entity.Property(e => e.Temperature).HasPrecision(5, 2);
    });

    // Configure RefreshToken
    modelBuilder.Entity<RefreshToken>(entity =>
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.TokenHash).HasMaxLength(256);
        entity.HasIndex(e => new { e.UserId, e.TokenHash }).IsUnique();
        entity.Ignore(e => e.IsDeleted);
    });

    // Configure UserRole (composite key)
        modelBuilder.Entity<UserRole>(entity =>
        {
            entity.HasKey(e => new { e.UserId, e.RoleId });
        });

        // Configure RolePermission (composite key)
        modelBuilder.Entity<RolePermission>(entity =>
        {
            entity.HasKey(e => new { e.RoleId, e.PermissionId });
        });

        // Configure Contact
        modelBuilder.Entity<Contact>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.DisplayName).HasMaxLength(256);
            entity.Property(e => e.ExternalId).HasMaxLength(256);
            entity.Property(e => e.Phone).HasMaxLength(32);
            entity.Property(e => e.Email).HasMaxLength(256);
            entity.Property(e => e.Locale).HasMaxLength(16);
            entity.Ignore(e => e.IsDeleted);
            // Unique per tenant: only enforced when ExternalId is not null.
            // PSID is globally unique per page, so (TenantId, ExternalId) is safe
            // without a platform qualifier.
            entity.HasIndex(e => new { e.TenantId, e.ExternalId }).IsUnique()
                .HasFilter("[external_id] IS NOT NULL");
        });

        // Configure Conversation
        modelBuilder.Entity<Conversation>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Platform).HasMaxLength(32);
            entity.Property(e => e.ExternalThreadId).HasMaxLength(256);
            entity.Property(e => e.Status).HasMaxLength(32);
            entity.Property(e => e.PageId).HasMaxLength(128);
            entity.Property(e => e.RecipientPsid).HasMaxLength(128);
            entity.Property(e => e.ReplyMode).HasMaxLength(8);
            entity.Property(e => e.ModeRevision).IsConcurrencyToken();
            entity.HasIndex(e => new { e.TenantId, e.Platform, e.ExternalThreadId }).IsUnique();
            entity.Ignore(e => e.IsDeleted);
        });

        // Configure Message
        modelBuilder.Entity<Message>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Direction).HasMaxLength(8);
            entity.Property(e => e.SenderType).HasMaxLength(16);
            entity.Property(e => e.ContentType).HasMaxLength(32);
            entity.Property(e => e.Sequence).ValueGeneratedOnAdd().HasDefaultValueSql("NEXT VALUE FOR message_sequence");
            entity.Property(e => e.DeliveryStatus).HasMaxLength(32);
            entity.Property(e => e.ProviderMessageId).HasMaxLength(256);
            entity.HasIndex(e => new { e.TenantId, e.ConversationId, e.ClientRequestId }).IsUnique()
                .HasFilter("[client_request_id] IS NOT NULL");
        });

        modelBuilder.Entity<AiProviderTestRecord>(entity => {
            entity.ToTable("ai_provider_tests"); entity.HasKey(e=>new { e.TenantId,e.AttemptId });
        });

        // Configure KbModule
        modelBuilder.Entity<KbModule>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Code).HasMaxLength(64);
            entity.Property(e => e.Name).HasMaxLength(256);
            entity.HasIndex(e => new { e.TenantId, e.Code }).IsUnique();
            entity.Ignore(e => e.IsDeleted);
        });

        // Configure LlmConfig
        modelBuilder.Entity<LlmConfig>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Provider).HasMaxLength(32);
            entity.Property(e => e.ModelId).HasMaxLength(128);
            entity.Ignore(e => e.IsDeleted);
        });

        // Configure EmbeddingConfig
        modelBuilder.Entity<EmbeddingConfig>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Provider).HasMaxLength(32);
            entity.Property(e => e.ModelId).HasMaxLength(128);
            entity.Ignore(e => e.IsDeleted);
        });

        // Tenant isolation — global query filter on every ITenantOwned entity.
        // TenantModelCacheKeyFactory keys the model cache by tenant, so _tenantId
        // below is evaluated against the current tenant's own model, never another's.
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (entityType.BaseType is not null || !typeof(ITenantOwned).IsAssignableFrom(entityType.ClrType))
                continue;

            var parameter = Expression.Parameter(entityType.ClrType, "e");
            var body = Expression.Equal(
                Expression.Property(parameter, nameof(ITenantOwned.TenantId)),
                Expression.Field(Expression.Constant(this), nameof(_tenantId)));
            entityType.SetQueryFilter(Expression.Lambda(body, parameter));
        }
    }
}

public static class StringExtensions
{
    // 0001_init.sql names the table meta_oauth_states. The naive rule would emit
    // meta_o_auth_states: in "OAuthStates" the capitals "OA" followed by a lower-
    // case "u" are indistinguishable from a word boundary.
    private static readonly (string From, string To)[] Prenarrowings = { ("OAuth", "Oauth") };

    public static string ToSnakeCase(this string str)
    {
        if (string.IsNullOrEmpty(str)) return str;
        foreach (var (from, to) in Prenarrowings)
            str = str.Replace(from, to);

        return string.Concat(
            str.Select((x, i) =>
                i > 0 && char.IsUpper(x) ? "_" + x.ToString().ToLower() : x.ToString().ToLower()));
    }
}
