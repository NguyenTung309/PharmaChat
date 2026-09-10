using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Tenants;

namespace PharmaChat.Api.Tests.Persistence;

public class RepositoryTests
{
    private AppDbContext CreateContext(Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        var tenantAccessor = new TenantAccessor();
        tenantAccessor.Set(tenantId);

        return new AppDbContext(options, tenantAccessor);
    }

    [Fact]
    public async Task AddAsync_ShouldAddEntityToDatabase()
    {
        var tenantId = Guid.NewGuid();
        using var context = CreateContext(tenantId);
        var repo = new Repository<Tenant>(context);
        var tenant = Tenant.Create("test-tenant", "Test Tenant");

        await repo.AddAsync(tenant);
        await repo.SaveChangesAsync();

        var result = await repo.GetByIdAsync(tenant.Id);
        result.Should().NotBeNull();
        result!.Slug.Should().Be("test-tenant");
        result.DisplayName.Should().Be("Test Tenant");
    }

    [Fact]
    public async Task GetAllAsync_ShouldReturnAllEntities()
    {
        var tenantId = Guid.NewGuid();
        using var context = CreateContext(tenantId);
        var repo = new Repository<Tenant>(context);
        var tenant1 = Tenant.Create("tenant-1", "Tenant 1");
        var tenant2 = Tenant.Create("tenant-2", "Tenant 2");

        await repo.AddAsync(tenant1);
        await repo.AddAsync(tenant2);
        await repo.SaveChangesAsync();

        var result = await repo.GetAllAsync();
        result.Should().HaveCount(2);
    }

    [Fact]
    public async Task Update_ShouldUpdateEntity()
    {
        var tenantId = Guid.NewGuid();
        using var context = CreateContext(tenantId);
        var repo = new Repository<Tenant>(context);
        var tenant = Tenant.Create("test-tenant", "Test Tenant");
        await repo.AddAsync(tenant);
        await repo.SaveChangesAsync();

        tenant.Update("Updated Tenant");
        repo.Update(tenant);
        await repo.SaveChangesAsync();

        var result = await repo.GetByIdAsync(tenant.Id);
        result.Should().NotBeNull();
        result!.DisplayName.Should().Be("Updated Tenant");
    }

    [Fact]
    public async Task Delete_ShouldRemoveEntity()
    {
        var tenantId = Guid.NewGuid();
        using var context = CreateContext(tenantId);
        var repo = new Repository<Tenant>(context);
        var tenant = Tenant.Create("test-tenant", "Test Tenant");
        await repo.AddAsync(tenant);
        await repo.SaveChangesAsync();

        repo.Delete(tenant);
        await repo.SaveChangesAsync();

        var result = await repo.GetByIdAsync(tenant.Id);
        result.Should().BeNull();
    }

    [Fact]
    public async Task TenantRepository_GetBySlugAsync_ShouldReturnTenant()
    {
        var tenantId = Guid.NewGuid();
        using var context = CreateContext(tenantId);
        var repo = new TenantRepository(context);
        var tenant = Tenant.Create("my-slug", "My Tenant");
        await repo.AddAsync(tenant);
        await repo.SaveChangesAsync();

        var result = await repo.GetBySlugAsync("my-slug");
        result.Should().NotBeNull();
        result!.Slug.Should().Be("my-slug");
    }

    [Fact]
    public async Task UserRepository_GetByEmailAsync_ShouldReturnUser()
    {
        var tenantId = Guid.NewGuid();
        using var context = CreateContext(tenantId);
        
        // Add tenant with specific ID
        var tenant = Tenant.Create(tenantId, "test-tenant", "Test Tenant");
        await context.Tenants.AddAsync(tenant);
        await context.SaveChangesAsync();

        // Create user with same tenantId
        var user = User.Create(tenantId, "Test User", "test@example.com", "hashed-password");
        await context.Users.AddAsync(user);
        await context.SaveChangesAsync();

        // Query
        var repo = new UserRepository(context);
        var result = await repo.GetByEmailAsync(tenantId, "test@example.com");
        result.Should().NotBeNull();
        result!.Email.Should().Be("test@example.com");
    }
}
