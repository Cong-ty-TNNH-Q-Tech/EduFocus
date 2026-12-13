using EduFocus.Cloud.Data;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.Cloud.Api.Billing;

internal static class SchoolSeatReleaseHelper
{
    internal static readonly SemaphoreSlim SeatMutationGate = new(1, 1);

    public static Task<int> ReleaseForFamilyAsync(
        CloudDbContext db,
        Guid familyId,
        DateTimeOffset nowUtc,
        Guid? excludeSchoolOrganizationId = null,
        CancellationToken cancellationToken = default) =>
        ReleaseForFamiliesAsync(db, [familyId], nowUtc, excludeSchoolOrganizationId, cancellationToken);

    public static async Task<int> ReleaseForFamiliesAsync(
        CloudDbContext db,
        IReadOnlyCollection<Guid> familyIds,
        DateTimeOffset nowUtc,
        Guid? excludeSchoolOrganizationId = null,
        CancellationToken cancellationToken = default)
    {
        if (familyIds.Count == 0)
        {
            return 0;
        }

        var candidates = await db.SchoolSeatAllocations
            .AsNoTracking()
            .Where(a => familyIds.Contains(a.FamilyId)
                && (excludeSchoolOrganizationId == null || a.SchoolOrganizationId != excludeSchoolOrganizationId.Value))
            .Select(a => new ReleasedAllocationRow(
                a.Id,
                a.SchoolOrganizationId,
                a.SchoolVoucherId))
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
        {
            return 0;
        }

        // Delete each allocation row atomically first and ONLY decrement counters for rows
        // actually deleted by this caller, preventing double-decrements under concurrent callers.
        var actuallyReleased = new List<ReleasedAllocationRow>(candidates.Count);
        foreach (var candidate in candidates)
        {
            var deleted = await db.SchoolSeatAllocations
                .Where(a => a.Id == candidate.Id)
                .ExecuteDeleteAsync(cancellationToken);
            if (deleted > 0)
            {
                actuallyReleased.Add(candidate);
            }
        }

        if (actuallyReleased.Count == 0)
        {
            return 0;
        }

        var releasedIds = actuallyReleased.Select(a => a.Id).ToList();
        await db.FamilySubscriptions
            .Where(s => s.SchoolSeatAllocationId != null && releasedIds.Contains(s.SchoolSeatAllocationId.Value))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(s => s.SchoolSeatAllocationId, (Guid?)null),
                cancellationToken);

        foreach (var orgGroup in actuallyReleased.GroupBy(a => a.SchoolOrganizationId))
        {
            var releaseCount = orgGroup.Count();
            var orgId = orgGroup.Key;
            await db.SchoolOrganizations
                .Where(o => o.Id == orgId)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(
                            o => o.ActivatedSeatsCount,
                            o => o.ActivatedSeatsCount >= releaseCount ? o.ActivatedSeatsCount - releaseCount : 0)
                        .SetProperty(o => o.UpdatedAtUtc, nowUtc),
                    cancellationToken);
        }

        foreach (var voucherGroup in actuallyReleased
                     .Where(a => a.SchoolVoucherId != Guid.Empty)
                     .GroupBy(a => a.SchoolVoucherId))
        {
            var releaseCount = voucherGroup.Count();
            var voucherId = voucherGroup.Key;
            await db.SchoolVouchers
                .Where(v => v.Id == voucherId)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        v => v.RedeemedCount,
                        v => v.RedeemedCount >= releaseCount ? v.RedeemedCount - releaseCount : 0),
                    cancellationToken);
        }

        return actuallyReleased.Count;
    }

    private sealed record ReleasedAllocationRow(
        Guid Id,
        Guid SchoolOrganizationId,
        Guid SchoolVoucherId);
}
