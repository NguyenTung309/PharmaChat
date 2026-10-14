using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PharmaChat.Api.Persistence;

/// <summary>
/// Design-time factory for AppDbContext — used by <c>dotnet ef migrations add</c>
/// without needing the full DI container.
/// </summary>
public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<AppDbContext>();

        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .Build();

        var connectionString = configuration.GetConnectionString("SqlServer")
            ?? "Server=localhost;Database=TEEFUCKINGZEE;Integrated Security=True;TrustServerCertificate=True";

        builder.UseSqlServer(connectionString, b => b.MigrationsAssembly("PharmaChat.Api"));

        var accessor = new TenantAccessor();
        accessor.Set(Guid.Empty);
               return new AppDbContext(builder.Options, accessor);
    }
}
