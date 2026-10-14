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

    // Knowledge Base
    public DbSet<KbModule> KbModules => Set<KbModule>();
    public DbSet<KbVersion> KbVersions => Set<KbVersion>();
    public DbSet<KbTestCase> KbTestCases => Set<KbTestCase>();
    public DbSet<KbSuggestion> KbSuggestions => Set<KbSuggestion>();

    // Compliance
    public DbSet<ComplianceLog> ComplianceLogs => Set<ComplianceLog>();

    // Agents
    public DbSet<AgentSession> AgentSessions => Set<AgentSession>();
    public DbSet<AgentTrace> AgentTraces => Set<AgentTrace>();

    // Integrations
    public DbSet<MetaConfig> MetaConfigs => Set<MetaConfig>();
    public DbSet<MetaConnection> MetaConnections => Set<MetaConnection>();
    public DbSet<MetaAsset> MetaAssets => Set<MetaAsset>();
    public DbSet<MetaOAuthState> MetaOAuthStates => Set<MetaOAuthState>();

    // LLM Config
    public DbSet<LlmConfig> LlmConfigs => Set<LlmConfig>();
    public DbSet<EmbeddingConfig> EmbeddingConfigs => Set<EmbeddingConfig>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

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
        entity.Property(e => e.AccuracyScore).HasPrecision(5, 4);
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
