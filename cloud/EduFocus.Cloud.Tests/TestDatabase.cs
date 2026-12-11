using System.Runtime.CompilerServices;
using EduFocus.Cloud.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.Cloud.Tests;

internal static class TestDatabase
{
    public const string EnvironmentVariable = "EDUFOCUS_CLOUD_TEST_DB";
    private const int MaxDeleteAttempts = 8;
    private static readonly bool OwnsDatabaseFile;

    public static string ConnectionString { get; }

    static TestDatabase()
    {
        var existing = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(existing))
        {
            ConnectionString = EnsureNonPooled(existing);
            OwnsDatabaseFile = false;
        }
        else
        {
            ConnectionString = CreateConnectionString();
            OwnsDatabaseFile = true;
        }
    }

    [ModuleInitializer]
    public static void Initialize()
    {
        Environment.SetEnvironmentVariable(EnvironmentVariable, ConnectionString);
        if (OwnsDatabaseFile)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => DeleteFiles();
        }
    }

    public static CloudDbContext CreateContext(string? connectionString = null) =>
        new(new DbContextOptionsBuilder<CloudDbContext>()
            .UseSqlite(EnsureNonPooled(connectionString ?? ConnectionString))
            .Options);

    public static async Task ResetAsync(string? connectionString = null)
    {
        var effective = EnsureNonPooled(connectionString ?? ConnectionString);

        for (var attempt = 1; attempt <= MaxDeleteAttempts; attempt++)
        {
            SqliteConnection.ClearAllPools();
            try
            {
                await using var db = CreateContext(effective);
                await db.Database.EnsureDeletedAsync();
                await db.Database.MigrateAsync();
                return;
            }
            catch (Exception ex) when (
                attempt < MaxDeleteAttempts
                && (ex is IOException or UnauthorizedAccessException or SqliteException))
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                SqliteConnection.ClearAllPools();
                await Task.Delay(35 * attempt);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Fallback when Windows Defender / OS briefly holds a file lock on unlink:
                // migrate in place and wipe user tables transactionally so tests stay isolated.
                await WipeTablesInPlaceAsync(effective);
                return;
            }
        }
    }

    private static async Task WipeTablesInPlaceAsync(string connectionString)
    {
        await using var db = CreateContext(connectionString);
        await db.Database.MigrateAsync();

        var tables = await db.Database.SqlQueryRaw<string>(
            "SELECT name AS \"Value\" FROM sqlite_master " +
            "WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name <> '__EFMigrationsHistory'")
            .ToListAsync();

        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
        try
        {
            foreach (var table in tables)
            {
                var escaped = table.Replace("\"", "\"\"");
#pragma warning disable EF1002 // Table name comes from sqlite_master and identifier quotes are escaped.
                await db.Database.ExecuteSqlRawAsync($"DELETE FROM \"{escaped}\";");
#pragma warning restore EF1002
            }
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON;");
        }
    }

    private static string EnsureNonPooled(string connectionString)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString)
        {
            Pooling = false,
            ForeignKeys = true,
        };
        if (builder.DefaultTimeout < 30)
        {
            builder.DefaultTimeout = 30;
        }

        return builder.ToString();
    }

    private static string CreateConnectionString()
    {
        var directory = Path.Combine(Path.GetTempPath(), "edufocus-cloud-tests");
        Directory.CreateDirectory(directory);
        return $"Data Source={Path.Combine(directory, $"cloud-{Guid.NewGuid():N}.db")};" +
            "Foreign Keys=True;Default Timeout=30;Pooling=False";
    }

    private static void DeleteFiles()
    {
        SqliteConnection.ClearAllPools();
        var dataSource = new SqliteConnectionStringBuilder(ConnectionString)
            .DataSource;
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            try
            {
                File.Delete(dataSource + suffix);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
