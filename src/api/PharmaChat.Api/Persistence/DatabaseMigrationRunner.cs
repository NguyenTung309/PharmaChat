using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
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
        // SqlClient strips the password from ConnectionString after opening a connection.
        var originalConnectionString = conn.ConnectionString;
        var wasClosed = conn.State == System.Data.ConnectionState.Closed;

        // Ensure database exists — connect to master briefly if needed
        try
        {
            if (wasClosed)
                await conn.OpenAsync(ct);
            if (conn.State != System.Data.ConnectionState.Open)
                throw new InvalidOperationException("Cannot open DB connection");
        }
        catch (SqlException missingDatabase) when (missingDatabase.Number == 4060)
        {
            // Connection to target DB failed — likely DB doesn't exist yet.
            // Connect to master and create it.
            try
            {
                var connStrBuilder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(originalConnectionString) { InitialCatalog = "master" };
                using var masterConn = new Microsoft.Data.SqlClient.SqlConnection(connStrBuilder.ConnectionString);
                await masterConn.OpenAsync(ct);
                var dbName = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(originalConnectionString).InitialCatalog;
                using var cmd = masterConn.CreateCommand();
                cmd.CommandText = "IF DB_ID(@database) IS NULL CREATE DATABASE " +
                    new SqlCommandBuilder().QuoteIdentifier(dbName);
                cmd.Parameters.AddWithValue("@database", dbName);
                await cmd.ExecuteNonQueryAsync(ct);
                Console.WriteLine($"[API] Database '{dbName}' created.");
                await masterConn.CloseAsync();
                // Now open the real connection
                if (wasClosed && conn.State != System.Data.ConnectionState.Open)
                {
                    // Discard the cached login failure for the previously missing database.
                    SqlConnection.ClearPool((SqlConnection)conn);
                    await conn.OpenAsync(ct);
                }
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

            // Only known, verified baseline scripts may be adopted from legacy databases.
            var historyCount = Convert.ToInt32(await ScalarAsync(conn, "SELECT COUNT(*) FROM __applied_migrations", ct));
            if (historyCount == 0)
            {
                var hasTenants = await ScalarAsync(conn,
                    "SELECT 1 FROM sys.tables WHERE name = 'tenants'", ct);
                if (hasTenants is not null)
                {
                    var baseline = Path.Combine(migrationsDir, "0001_init.sql");
                    var sql = await File.ReadAllTextAsync(baseline, ct);
                    var tables = Regex.Matches(sql, @"^CREATE TABLE\s+(\w+)\s*\((.*?)^\);",
                        RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.IgnoreCase);
                    if (tables.Count == 0) throw new InvalidOperationException("Cannot verify legacy baseline schema.");
                    foreach (Match table in tables)
                    {
                        foreach (Match column in Regex.Matches(table.Groups[2].Value,
                            @"^\s*(\w+)\s+(?:UNIQUEIDENTIFIER|NVARCHAR|VARCHAR|BIT|INT|BIGINT|DECIMAL|DATETIMEOFFSET|FLOAT|VARBINARY)\b",
                            RegexOptions.Multiline | RegexOptions.IgnoreCase))
                        {
                            var exists = await ScalarAsync(conn, "SELECT COL_LENGTH(@table, @column)", ct,
                                ("@table", (object)("dbo." + table.Groups[1].Value)),
                                ("@column", (object)column.Groups[1].Value));
                            if (exists is null or DBNull)
                                throw new InvalidOperationException($"Incomplete legacy schema: {table.Groups[1].Value}.{column.Groups[1].Value}. Restore or repair the baseline before upgrading.");
                        }
                    }
                    await ExecAsync(conn, "INSERT INTO __applied_migrations (script_name) VALUES (@name)",
                        ct, ("@name", (object)"0001_init.sql"));

                    var contactColumn = await ScalarAsync(conn, "SELECT COL_LENGTH('dbo.contacts','external_id')", ct);
                    if (contactColumn is not null and not DBNull)
                    {
                        var indexExists = await ScalarAsync(conn,
                            "SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.contacts') AND name='ix_contacts_tenant_external_id' AND is_unique=1", ct);
                        if (indexExists is null)
                            throw new InvalidOperationException("Incomplete legacy contacts migration: external_id unique index is missing.");
                        await ExecAsync(conn, "INSERT INTO __applied_migrations (script_name) VALUES (@name)",
                            ct, ("@name", (object)"0002_contact_external_id.sql"));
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
                await using var transaction = await conn.BeginTransactionAsync(ct);
                foreach (var batch in SplitBatches(sql))
                {
                    if (string.IsNullOrWhiteSpace(batch)) continue;
                    await ExecTransactionalAsync(conn, batch, ct, [], transaction);
                }

                await ExecTransactionalAsync(conn, "INSERT INTO __applied_migrations (script_name) VALUES (@name)",
                    ct, [("@name", (object)fileName)], transaction);
                await transaction.CommitAsync(ct);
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

    private static Task ExecAsync(DbConnection conn, string sql, CancellationToken ct, params (string Name, object Value)[] pars)
        => ExecTransactionalAsync(conn, sql, ct, pars, null);

    private static async Task ExecTransactionalAsync(DbConnection conn, string sql, CancellationToken ct,
        (string Name, object Value)[]? pars = null, DbTransaction? transaction = null)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = transaction;
        foreach (var (name, value) in pars ?? [])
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
