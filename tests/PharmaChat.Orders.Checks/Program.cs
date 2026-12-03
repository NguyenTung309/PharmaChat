using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;

internal static partial class OrdersChecks
{
    private static int passed;
    private static readonly Guid Tenant = Guid.Parse("11000000-0000-0000-0000-000000000001");
    private static readonly Guid Foreign = Guid.Parse("11000000-0000-0000-0000-000000000002");
    private static string connection = "";
    private static AppDbContext Db(Guid? tenant = null)
    {
        var accessor = new TenantAccessor(); accessor.Set(tenant ?? Tenant);
        return new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection, sql => sql.EnableRetryOnFailure()).Options, accessor);
    }
    public static async Task Main(string[] args)
    {
        var supplied = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("PHARMACHAT_T11A_CONNECTION"));
        if (supplied.DataSource != "127.0.0.1,14439" || !supplied.InitialCatalog.StartsWith("pharmachat_t11a_")) throw new Exception("Refusing non-fixture SQL.");
        supplied.InitialCatalog = "pharmachat_t11a_" + Guid.NewGuid().ToString("N"); connection = supplied.ConnectionString;
        await using (var db = Db()) { await DatabaseMigrationRunner.MigrateAsync(db); await DatabaseMigrationRunner.MigrateAsync(db); }
        await Seed();
        await using var app = Host(); await app.StartAsync();
        try {
            using var client = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5000") };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "orders-admin");
            var response = await client.GetAsync("/api/orders");
            Check(response.StatusCode == HttpStatusCode.OK, "Orders list GET is mounted and returns actual SQL results");
            Check(response.Headers.CacheControl?.NoStore == true, "Orders list PII response is not cached");
            await ApiChecks(client);
            Console.WriteLine($"PASS {passed} Orders SQL/API checks");
            if (args.Contains("--serve")) { Console.WriteLine("Orders fixture ready; SQL only, no live providers."); await app.WaitForShutdownAsync(); }
        } finally { await app.StopAsync(); }
    }
    private static void Check(bool value, string name) { if (!value) throw new Exception("FAIL " + name); passed++; }
    private static async Task<JsonDocument> Get(HttpClient client, string query = "")
    {
        var response = await client.GetAsync("/api/orders" + query);
        Check(response.StatusCode == HttpStatusCode.OK, "Valid query returns200: " + query);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }
}
