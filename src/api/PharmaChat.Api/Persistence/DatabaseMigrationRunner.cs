using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace PharmaChat.Api.Persistence;

/// <summary>
/// Applies SQL migration scripts from deploy/migrations/ in order.
/// Each script runs once (tracked in __applied_migrations table).
/// Replaces EnsureCreated for production SQL Server — the DDL file is source of truth.
/// </summary>
public static class DatabaseMigrationRunner
{
    public static async Task MigrateAsync(AppDbContext db, CancellationToken ct = default)
    {
        var conn = db.Database.GetDbConnection();
        var wasClosed = conn.State == System.Data.ConnectionState.Closed;

        // Ensure database exists — connect to master briefly if needed
        try
        {
            if (wasClosed)
                await conn.OpenAsync(ct);
            if (conn.State != System.Data.ConnectionState.Open)
                throw new InvalidOperationException("Cannot open DB connection");
        }
        catch
        {
            // Connection to target DB failed — likely DB doesn't exist yet.
            // Connect to master and create it.
            try
            {
                var connStrBuilder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(conn.ConnectionString) { InitialCatalog = "master" };
                using var masterConn = new Microsoft.Data.SqlClient.SqlConnection(connStrBuilder.ConnectionString);
                await masterConn.OpenAsync(ct);
                var dbName = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(conn.ConnectionString).InitialCatalog;
                using var cmd = masterConn.CreateCommand();
                cmd.CommandText = $"IF NOT EXISTS (SELECT name FROM sys.databases WHERE name = N'{dbName}') CREATE DATABASE [{dbName}]";
                await cmd.ExecuteNonQueryAsync(ct);
                Console.WriteLine($"[API] Database '{dbName}' created.");
                await masterConn.CloseAsync();
                // Now open the real connection
                if (wasClosed && conn.State != System.Data.ConnectionState.Open)
                    await conn.OpenAsync(ct);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[API] Failed to create database: {ex.Message}");
                throw;
            }
        }

        try
        {
            await ExecAsync(conn, @"
                IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = '__applied_migrations')
                CREATE TABLE __applied_migrations (
                    id          INT IDENTITY(1,1) PRIMARY KEY,
                    script_name NVARCHAR(256) NOT NULL UNIQUE,
                    applied_at  DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET()
                )", ct);

            var migrationsDir = Path.Combine(AppContext.BaseDirectory, "deploy", "migrations");
            if (!Directory.Exists(migrationsDir))
            {
                Console.WriteLine("[API] No deploy/migrations/ directory found — skipping SQL migration runner.");
                return;
            }

            var scripts = Directory.GetFiles(migrationsDir, "*.sql")
                .OrderBy(f => f)
                .ToList();

            // Bootstrap: databases previously created by EnsureCreated already have the
            // schema but no history table rows — stamp scripts as applied instead of
            // failing on CREATE TABLE for tables that already exist.
            var historyCount = Convert.ToInt32(await ScalarAsync(conn, "SELECT COUNT(*) FROM __applied_migrations", ct));
            if (historyCount == 0)
            {
                var hasTenants = await ScalarAsync(conn,
                    "SELECT 1 FROM sys.tables WHERE name = 'tenants'", ct);
                if (hasTenants is not null)
                {
                    Console.WriteLine("[API] Existing schema detected (pre-migration DB) — stamping migration history.");
                    foreach (var file in scripts)
                    {
                        var name = Path.GetFileName(file);
                        // 0002 adds contacts.external_id — only stamp if the column already exists.
                        if (name.StartsWith("0002", StringComparison.Ordinal))
                        {
                            var col = await ScalarAsync(conn,
                                "SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('contacts') AND name = 'external_id'", ct);
                            if (col is null) continue;
                        }
                        await ExecAsync(conn, "INSERT INTO __applied_migrations (script_name) VALUES (@name)",
                            ct, ("@name", (object)name));
                    }
                }
            }

            foreach (var file in scripts)
            {
                var fileName = Path.GetFileName(file);
                var exists = await ScalarAsync(conn,
                    "SELECT 1 FROM __applied_migrations WHERE script_name = @name", ct, ("@name", (object)fileName));
                if (exists is not null)
                    continue;

                Console.WriteLine($"[API] Applying migration: {fileName}");
                var sql = await File.ReadAllTextAsync(file, ct);
                foreach (var batch in SplitBatches(sql))
                {
                    if (string.IsNullOrWhiteSpace(batch)) continue;
                    await ExecAsync(conn, batch, ct);
                }

                await ExecAsync(conn, "INSERT INTO __applied_migrations (script_name) VALUES (@name)",
                    ct, ("@name", (object)fileName));
            }
        }
        finally
        {
            if (wasClosed && conn.State != System.Data.ConnectionState.Closed)
                await conn.CloseAsync();
        }
    }

    // Split on lines that are exactly "GO" (case-insensitive) — the sqlcmd batch
    // separator is not understood by SqlClient.
    internal static IEnumerable<string> SplitBatches(string sql)
    {
        var batches = new List<string>();
        var current = new System.Text.StringBuilder();
        using var reader = new StringReader(sql);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Trim().Equals("GO", StringComparison.OrdinalIgnoreCase))
            {
                batches.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.AppendLine(line);
            }
        }
        if (current.Length > 0) batches.Add(current.ToString());
        return batches;
    }

    private static async Task ExecAsync(DbConnection conn, string sql, CancellationToken ct, params (string Name, object Value)[] pars)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in pars)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = name;
            p.Value = value;
            cmd.Parameters.Add(p);
        }
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<object?> ScalarAsync(DbConnection conn, string sql, CancellationToken ct, params (string Name, object Value)[] pars)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in pars)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = name;
            p.Value = value;
            cmd.Parameters.Add(p);
        }
        return await cmd.ExecuteScalarAsync(ct);
    }
}
