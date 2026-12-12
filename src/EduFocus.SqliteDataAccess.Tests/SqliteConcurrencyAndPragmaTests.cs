using System.Security.Cryptography;
using EduFocus.Domain.Entities;
using EduFocus.SqliteDataAccess.Persistence;
using EduFocus.SqliteDataAccess.Repositories;
using EduFocus.SqliteDataAccess.Tests.TestSupport;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.SqliteDataAccess.Tests;

public sealed class SqliteConcurrencyAndPragmaTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task DbContext_connection_applies_foreign_keys_and_busy_timeout_pragmas()
    {
        await using var db = new TempDatabase();
        await db.CreateInitializer().InitializeAsync();

        await using var context = db.ContextFactory.CreateDbContext();
        await context.Database.OpenConnectionAsync();
        try
        {
            var connection = context.Database.GetDbConnection();
            await using var fkCmd = connection.CreateCommand();
            fkCmd.CommandText = "PRAGMA foreign_keys;";
            var foreignKeys = Convert.ToInt64(await fkCmd.ExecuteScalarAsync());

            await using var busyCmd = connection.CreateCommand();
            busyCmd.CommandText = "PRAGMA busy_timeout;";
            var busyTimeoutMs = Convert.ToInt64(await busyCmd.ExecuteScalarAsync());

            foreignKeys.Should().Be(1);
            busyTimeoutMs.Should().Be(SqlitePragmaInterceptor.DefaultBusyTimeoutMs);
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    [Fact]
    public async Task Immediate_write_transactions_wait_for_active_writer_instead_of_throwing_sqlite_busy()
    {
        await using var db = new TempDatabase();
        await db.CreateInitializer().InitializeAsync();

        var leaseRepo = new SqliteLicenseLeaseRepository(db.ContextFactory);
        var trustedDeviceRepo = new SqliteCloudTrustedDeviceRepository(db.ContextFactory);
        var outboxRepo = new SqliteCloudOutboxRepository(db.ContextFactory);

        var outboxEvent = CloudOutboxEvent.Create("evt-busy-1", "daily_summary", """{"date":"2026-12-12"}""", Now);
        await outboxRepo.AddAsync(outboxEvent);

        var x25519Basepoint = new byte[32];
        x25519Basepoint[0] = 9;
        var pubKeyBase64 = Convert.ToBase64String(x25519Basepoint);
        var fingerprint = Convert.ToHexString(SHA256.HashData(x25519Basepoint));

        var lease = LicenseLease.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "pro_monthly",
            null,
            ["live_snapshot", "cloud_sync"],
            "header.payload.signature",
            Now,
            Now.AddDays(30),
            Now.AddDays(3),
            Now.AddDays(5),
            1000,
            Now,
            Now);
        var trustedDevice = CloudTrustedDevice.PinNew(
            Guid.NewGuid(),
            "Parent Phone",
            "android",
            pubKeyBase64,
            fingerprint,
            Now,
            approvedByParent: true);

        using var lockAcquired = new ManualResetEventSlim(false);
        var writerTask = Task.Run(async () =>
        {
            using var writerConnection = db.OpenConnection();
            TempDatabase.ExecuteNonQuery(writerConnection, "BEGIN IMMEDIATE;");
            try
            {
                lockAcquired.Set();
                await Task.Delay(250);
                TempDatabase.ExecuteNonQuery(writerConnection, "COMMIT;");
            }
            catch
            {
                try
                {
                    TempDatabase.ExecuteNonQuery(writerConnection, "ROLLBACK;");
                }
                catch
                {
                }

                throw;
            }
        });

        lockAcquired.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        var secondFactory = new SqliteDbContextFactory(db.Options, db.KeyStore);
        var concurrentLeaseRepo = new SqliteLicenseLeaseRepository(secondFactory);
        var concurrentTrustedRepo = new SqliteCloudTrustedDeviceRepository(secondFactory);
        var concurrentOutboxRepo = new SqliteCloudOutboxRepository(secondFactory);

        await Task.WhenAll(
            writerTask,
            concurrentLeaseRepo.UpsertAsync(lease),
            concurrentTrustedRepo.UpsertAsync(trustedDevice),
            concurrentOutboxRepo.MarkSentAsync([outboxEvent.Id], Now.AddSeconds(5)));

        (await leaseRepo.GetAsync()).Should().NotBeNull();
        (await trustedDeviceRepo.GetByDeviceIdAsync(trustedDevice.DeviceId)).Should().NotBeNull();
        var status = await outboxRepo.GetStatusAsync();
        status.PendingCount.Should().Be(0);
        status.LastSentAtUtc.Should().Be(Now.AddSeconds(5));
    }

    [Fact]
    public async Task Singleton_add_waits_for_concurrent_writer_and_surfaces_domain_duplicate_cleanly()
    {
        await using var db = new TempDatabase();
        await db.CreateInitializer().InitializeAsync();

        using var lockAcquired = new ManualResetEventSlim(false);
        var firstWriterTask = Task.Run(async () =>
        {
            await using var context = db.ContextFactory.CreateDbContext();
            await using var tx = await context.BeginImmediateTransactionAsync();
            lockAcquired.Set();

            var firstLink = CloudLink.CreateDefault(Now);
            context.CloudLinks.Add(firstLink);
            await context.SaveChangesAsync();
            await Task.Delay(200);
            await tx.CommitAsync();
        });

        lockAcquired.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        var secondRepo = new SqliteCloudLinkRepository(new SqliteDbContextFactory(db.Options, db.KeyStore));
        var duplicateLink = CloudLink.CreateDefault(Now.AddSeconds(1));

        var act = () => secondRepo.AddAsync(duplicateLink);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*already exists*");
        await firstWriterTask;

        var stored = await secondRepo.GetAsync();
        stored.Should().NotBeNull();
    }
}
