using System.Text.Json;
using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Api.RateLimiting;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Contracts.Snapshots;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace EduFocus.Cloud.Api.Snapshots;

public static class SnapshotEndpoints
{
    public static readonly TimeSpan SnapshotCiphertextTtl = TimeSpan.FromMinutes(5);

    public static IEndpointRouteBuilder MapSnapshotEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPut("/devices/me/snapshot-key", RegisterSnapshotKeyAsync)
            .RequireAuthorization(AuthorizationPolicies.Control)
            .RequireRateLimiting(RateLimitPolicies.Token);

        endpoints.MapGet("/devices/snapshot-keys", ListFamilySnapshotKeysAsync)
            .RequireAuthorization(AuthorizationPolicies.Control)
            .RequireRateLimiting(RateLimitPolicies.Token);

        endpoints.MapPut("/snapshots/{commandId:guid}/blob", UploadEncryptedSnapshotAsync)
            .RequireAuthorization(AuthorizationPolicies.Control)
            .RequireRateLimiting(RateLimitPolicies.Token);

        endpoints.MapGet("/snapshots/{commandId:guid}/blob", DownloadAndBurnSnapshotAsync)
            .RequireAuthorization(AuthorizationPolicies.Control)
            .RequireRateLimiting(RateLimitPolicies.Token);

        return endpoints;
    }

    private static async Task<IResult> RegisterSnapshotKeyAsync(
        HttpContext httpContext,
        CloudDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Mobile)
        {
            return ApiResults.Forbidden("Chỉ ứng dụng điện thoại phụ huynh mới được đăng ký khóa công khai nhận ảnh nhanh.");
        }

        if (!httpContext.Request.HasJsonContentType())
        {
            return ApiResults.Error(
                StatusCodes.Status415UnsupportedMediaType,
                "unsupported_media_type",
                "Định dạng nội dung không được hỗ trợ.");
        }

        RegisterSnapshotKeyRequest? request;
        try
        {
            request = await httpContext.Request.ReadFromJsonAsync<RegisterSnapshotKeyRequest>(
                ApiJson.Options,
                cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or BadHttpRequestException)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        if (request is null
            || !SnapshotEnvelopeCrypto.TryValidateX25519PublicKeyBase64(request.PublicKeyBase64, out var pubKeyBytes))
        {
            return ApiResults.InvalidRequest("Khóa công khai X25519 phải đúng 32 byte dạng Base64 hợp lệ.");
        }

        if (!string.IsNullOrWhiteSpace(request.Algorithm)
            && !string.Equals(request.Algorithm.Trim(), SnapshotEnvelopeCrypto.AlgorithmId, StringComparison.Ordinal))
        {
            return ApiResults.InvalidRequest("Thuật toán mã hóa đầu-cuối không được hỗ trợ.");
        }

        var familyId = httpContext.User.FamilyId();
        var deviceId = httpContext.User.DeviceId();
        var device = await db.Devices
            .AsNoTracking()
            .FirstOrDefaultAsync(
                d => d.Id == deviceId && d.FamilyId == familyId && d.RevokedAtUtc == null,
                cancellationToken);
        if (device is null)
        {
            return ApiResults.NotFound();
        }

        var now = timeProvider.GetUtcNow();
        var canonicalBase64 = Convert.ToBase64String(pubKeyBytes);
        var fingerprint = SnapshotEnvelopeCrypto.ComputeKeyFingerprintSha256(pubKeyBytes);

        var existingKey = await db.DeviceSnapshotKeys
            .FirstOrDefaultAsync(k => k.DeviceId == deviceId, cancellationToken);
        if (existingKey is null)
        {
            db.DeviceSnapshotKeys.Add(new DeviceSnapshotKey
            {
                DeviceId = deviceId,
                FamilyId = familyId,
                PublicKeyBase64 = canonicalBase64,
                UpdatedAtUtc = now,
            });
        }
        else
        {
            existingKey.PublicKeyBase64 = canonicalBase64;
            existingKey.UpdatedAtUtc = now;
        }

        db.CloudAuditLogs.Add(CloudAudit.Create(
            familyId,
            deviceId,
            "SnapshotKeyRegistered",
            now,
            new { deviceId, keyFingerprint = fingerprint[..16] }));

        await db.SaveChangesAsync(cancellationToken);

        return Results.Ok(new DeviceSnapshotKeyDto(
            device.Id,
            device.DisplayName,
            device.Platform,
            canonicalBase64,
            fingerprint,
            now));
    }

    private static async Task<IResult> ListFamilySnapshotKeysAsync(
        HttpContext httpContext,
        CloudDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Desktop)
        {
            return ApiResults.Forbidden("Chỉ máy tính đã ghép nối mới được truy vấn khóa công khai mã hóa ảnh nhanh.");
        }

        var familyId = httpContext.User.FamilyId();
        var family = await db.Families
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == familyId && f.DeletedAtUtc == null, cancellationToken);
        if (family is null)
        {
            return ApiResults.NotFound();
        }

        var mobileDevices = await (
                from d in db.Devices.AsNoTracking()
                join k in db.DeviceSnapshotKeys.AsNoTracking()
                    on d.Id equals k.DeviceId
                where d.FamilyId == familyId
                    && d.Kind == DeviceKind.Mobile
                    && d.RevokedAtUtc == null
                orderby d.CreatedAtUtc
                select new
                {
                    d.Id,
                    d.DisplayName,
                    d.Platform,
                    k.PublicKeyBase64,
                    k.UpdatedAtUtc,
                })
            .ToListAsync(cancellationToken);

        var items = new List<DeviceSnapshotKeyDto>(mobileDevices.Count);
        foreach (var mobile in mobileDevices)
        {
            if (SnapshotEnvelopeCrypto.TryValidateX25519PublicKeyBase64(mobile.PublicKeyBase64, out var pubBytes))
            {
                items.Add(new DeviceSnapshotKeyDto(
                    mobile.Id,
                    mobile.DisplayName,
                    mobile.Platform,
                    Convert.ToBase64String(pubBytes),
                    SnapshotEnvelopeCrypto.ComputeKeyFingerprintSha256(pubBytes),
                    mobile.UpdatedAtUtc));
            }
        }

        return Results.Ok(new DeviceSnapshotKeysResponse(items, timeProvider.GetUtcNow()));
    }

    private static async Task<IResult> UploadEncryptedSnapshotAsync(
        Guid commandId,
        HttpContext httpContext,
        CloudDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Desktop)
        {
            return ApiResults.Forbidden("Chỉ máy tính học sinh đã nhận lệnh mới được tải gói ảnh mã hóa lên.");
        }

        if (httpContext.Request.ContentLength is { } contentLength
            && contentLength > SnapshotEnvelopeCrypto.MaxEnvelopeBytes)
        {
            return ApiResults.Error(
                StatusCodes.Status413PayloadTooLarge,
                "payload_too_large",
                "Gói mã hóa E2EE vượt quá giới hạn cứng 512 KB.");
        }

        var buffer = await ReadBoundedBodyAsync(
            httpContext.Request.Body,
            SnapshotEnvelopeCrypto.MaxEnvelopeBytes,
            cancellationToken);
        if (buffer is null)
        {
            return ApiResults.Error(
                StatusCodes.Status413PayloadTooLarge,
                "payload_too_large",
                "Gói mã hóa E2EE vượt quá giới hạn cứng 512 KB.");
        }

        if (buffer.Length < SnapshotEnvelopeCrypto.MinEnvelopeBytes
            || buffer[0] != SnapshotEnvelopeCrypto.CurrentEnvelopeVersion)
        {
            return ApiResults.Error(
                StatusCodes.Status400BadRequest,
                "invalid_snapshot_envelope",
                "Gói mã hóa E2EE không đúng định dạng phiên bản v1.");
        }

        var familyId = httpContext.User.FamilyId();
        var desktopDeviceId = httpContext.User.DeviceId();
        var now = timeProvider.GetUtcNow();

        var command = await db.Commands
            .FirstOrDefaultAsync(
                c => c.Id == commandId
                    && c.FamilyId == familyId
                    && c.DesktopDeviceId == desktopDeviceId,
                cancellationToken);
        if (command is null)
        {
            return ApiResults.NotFound();
        }

        if (command.Kind != RemoteCommandKind.CaptureSnapshot
            || command.Status != RemoteCommandStatus.Delivered
            || command.ExpiresAtUtc <= now)
        {
            return ApiResults.Error(
                StatusCodes.Status409Conflict,
                "command_not_accepting_payload",
                "Lệnh chụp không còn ở trạng thái đang thực thi hoặc đã hết hạn 60 giây.");
        }

        var expiresAt = now.Add(SnapshotCiphertextTtl);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Re-verify inside the transaction that the command is still Delivered & unexpired AND recipient device is not revoked.
        var activeCommand = await db.Commands
            .FirstOrDefaultAsync(
                c => c.Id == commandId
                    && c.FamilyId == familyId
                    && c.DesktopDeviceId == desktopDeviceId,
                cancellationToken);
        if (activeCommand is null
            || activeCommand.Kind != RemoteCommandKind.CaptureSnapshot
            || activeCommand.Status != RemoteCommandStatus.Delivered
            || activeCommand.ExpiresAtUtc <= now)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ApiResults.Error(
                StatusCodes.Status409Conflict,
                "command_not_accepting_payload",
                "Lệnh chụp không còn ở trạng thái đang thực thi hoặc đã hết hạn 60 giây.");
        }

        var recipientActive = await db.Devices
            .AsNoTracking()
            .AnyAsync(
                d => d.Id == activeCommand.RequestedByDeviceId
                    && d.FamilyId == familyId
                    && d.RevokedAtUtc == null,
                cancellationToken);
        if (!recipientActive)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ApiResults.Error(
                StatusCodes.Status409Conflict,
                "command_not_accepting_payload",
                "Thiết bị phụ huynh yêu cầu lệnh chụp đã bị thu hồi.");
        }

        await db.EncryptedSnapshots
            .Where(s => s.CommandId == commandId || s.ExpiresAtUtc <= now)
            .ExecuteDeleteAsync(cancellationToken);

        db.EncryptedSnapshots.Add(new EncryptedSnapshot
        {
            CommandId = commandId,
            FamilyId = familyId,
            DesktopDeviceId = desktopDeviceId,
            RecipientDeviceId = activeCommand.RequestedByDeviceId,
            Ciphertext = buffer,
            ByteLength = buffer.Length,
            CreatedAtUtc = now,
            ExpiresAtUtc = expiresAt,
        });

        activeCommand.PayloadReadyAtUtc = now;

        db.CloudAuditLogs.Add(CloudAudit.Create(
            familyId,
            desktopDeviceId,
            "SnapshotCiphertextStored",
            now,
            new { commandId, byteLength = buffer.Length, expiresAtUtc = expiresAt }));

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Results.Ok(new SnapshotUploadResponseDto(commandId, buffer.Length, expiresAt));
    }

    private static async Task<IResult> DownloadAndBurnSnapshotAsync(
        Guid commandId,
        HttpContext httpContext,
        CloudDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.DeviceKind() != DeviceKind.Mobile)
        {
            return ApiResults.Forbidden("Chỉ thiết bị phụ huynh đã yêu cầu lệnh chụp mới có quyền tải gói mã hóa.");
        }

        var familyId = httpContext.User.FamilyId();
        var callerDeviceId = httpContext.User.DeviceId();
        var now = timeProvider.GetUtcNow();

        var command = await db.Commands
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == commandId && c.FamilyId == familyId, cancellationToken);
        if (command is null)
        {
            return ApiResults.NotFound();
        }

        if (command.RequestedByDeviceId != callerDeviceId)
        {
            return ApiResults.Error(
                StatusCodes.Status403Forbidden,
                "forbidden_recipient",
                "Chỉ đúng thiết bị điện thoại đã yêu cầu lệnh chụp mới có quyền tải gói mã hóa này.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var snapshot = await db.EncryptedSnapshots
            .AsNoTracking()
            .FirstOrDefaultAsync(
                s => s.CommandId == commandId
                    && s.FamilyId == familyId
                    && s.RecipientDeviceId == callerDeviceId,
                cancellationToken);

        if (snapshot is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ApiResults.NotFound();
        }

        if (snapshot.ExpiresAtUtc <= now)
        {
            await db.EncryptedSnapshots
                .Where(s => s.CommandId == commandId)
                .ExecuteDeleteAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ApiResults.NotFound();
        }

        // Atomic Burn-on-Read: hard-delete inside the transaction and verify affected row count == 1
        var deletedCount = await db.EncryptedSnapshots
            .Where(s => s.CommandId == commandId && s.ExpiresAtUtc > now)
            .ExecuteDeleteAsync(cancellationToken);

        if (deletedCount != 1)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ApiResults.NotFound();
        }

        db.CloudAuditLogs.Add(CloudAudit.Create(
            familyId,
            callerDeviceId,
            "SnapshotBurnedOnRead",
            now,
            new { commandId, byteLength = snapshot.ByteLength }));

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        httpContext.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
        return Results.Bytes(snapshot.Ciphertext, "application/octet-stream");
    }

    private static async Task<byte[]?> ReadBoundedBodyAsync(
        Stream stream,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        using var ms = new MemoryStream(capacity: Math.Min(maxBytes, 65_536));
        var chunk = new byte[16_384];
        var total = 0;

        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
                return ms.ToArray();

            total += read;
            if (total > maxBytes)
                return null;

            ms.Write(chunk, 0, read);
        }
    }
}
