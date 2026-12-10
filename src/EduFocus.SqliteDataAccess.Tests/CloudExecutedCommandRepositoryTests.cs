using EduFocus.Domain.Entities;
using EduFocus.SqliteDataAccess.Repositories;
using EduFocus.SqliteDataAccess.Tests.TestSupport;
using FluentAssertions;

namespace EduFocus.SqliteDataAccess.Tests;

public sealed class CloudExecutedCommandRepositoryTests
{
    [Fact]
    public async Task Round_trips_records_ignores_duplicates_trims_and_clears()
    {
        await using var db = new TempDatabase();
        await db.CreateInitializer().InitializeAsync();
        var repository = new SqliteCloudExecutedCommandRepository(db.ContextFactory);

        var baseTime = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var cmd1 = Guid.NewGuid();
        var cmd2 = Guid.NewGuid();

        await repository.AddAsync(CloudExecutedCommand.Create(
            cmd1,
            "enable_protection",
            "succeeded",
            "ok",
            baseTime.AddDays(-35)));

        // Duplicate insert for the same CommandId keeps the original outcome.
        await repository.AddAsync(CloudExecutedCommand.Create(
            cmd1,
            "enable_protection",
            "failed",
            "protection_engine_error",
            baseTime));

        var loaded = await repository.GetAsync(cmd1);
        loaded.Should().NotBeNull();
        loaded!.ResultStatus.Should().Be("succeeded");
        loaded.ResultCode.Should().Be("ok");

        await repository.AddAsync(CloudExecutedCommand.Create(
            cmd2,
            "disable_protection",
            "succeeded",
            "ok",
            baseTime));

        var deleted = await repository.DeleteOlderThanAsync(baseTime.AddDays(-30));
        deleted.Should().Be(1);
        (await repository.GetAsync(cmd1)).Should().BeNull();
        (await repository.GetAsync(cmd2)).Should().NotBeNull();

        await repository.ClearAsync();
        (await repository.GetAsync(cmd2)).Should().BeNull();
    }
}
