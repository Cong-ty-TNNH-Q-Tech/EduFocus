using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Contracts.Snapshots;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using RemoteCommandKind = EduFocus.Cloud.Contracts.Commands.RemoteCommandKind;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EduFocus.Cloud.Tests.Snapshots;

[Collection("CloudDatabase")]
public sealed class SnapshotApiAndBurnOnReadTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Enforces_license_gate_cooldown_recipient_isolation_512kb_cap_and_atomic_burn_on_read()
    {
        await TestDatabase.ResetAsync();

        // First test: 0-day trial -> unlicensed family gets 402 Payment Required on capture_snapshot
        await using (var unlicensedFactory = new CloudApiFactory(
                         TestDatabase.ConnectionString,
                         new Dictionary<string, string>
                         {
                             ["Billing:TrialDays"] = "0",
                             ["Billing:GracePeriodHours"] = "0",
                         }))
        {
            using var anon = unlicensedFactory.CreateClient();
            var createPair = await anon.PostAsJsonAsync(
                "/v1/pairing/sessions",
                new CreatePairingSessionRequest("PC Học sinh", "windows", "2.1.0", "Asia/Ho_Chi_Minh"),
                Json);
            var pairSession = (await createPair.Content.ReadFromJsonAsync<PairingSessionResponse>(Json))!;

            var claimResp = await anon.PostAsJsonAsync(
                "/v1/pairing/claim",
                new ClaimPairingRequest(pairSession.Code, "Điện thoại Mẹ", "android", "2.1.0"),
                Json);
            var claimed = (await claimResp.Content.ReadFromJsonAsync<ClaimPairingResponse>(Json))!;

            using var unlicensedDesktop = unlicensedFactory.CreateClient();
            unlicensedDesktop.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", pairSession.DesktopToken);
            var unlicensedLink = (await (await unlicensedDesktop.GetAsync("/v1/link/status"))
                .Content.ReadFromJsonAsync<LinkStatusResponse>(Json))!;
            var unlicensedDesktopId = unlicensedLink.DeviceId!.Value;

            using var unlicensedPhone = unlicensedFactory.CreateClient();
            unlicensedPhone.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", claimed.MobileToken);

            var snap402 = await unlicensedPhone.PostAsJsonAsync(
                "/v1/commands",
                new CreateCommandRequest(
                    RemoteCommandKind.CaptureSnapshot,
                    unlicensedDesktopId,
                    SnapshotMode: SnapshotCaptureMode.Both),
                Json);
            Assert.Equal(HttpStatusCode.PaymentRequired, snap402.StatusCode);
        }

        // Second test: entitled family -> X25519 key registration, E2EE upload, recipient isolation, Burn-on-Read!
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(TestDatabase.ConnectionString);
        using var publicClient = factory.CreateClient();

        // Pair desktop + Phone A (Mom) + Phone B (Dad) in the same family
        var pair1 = await (await publicClient.PostAsJsonAsync(
                "/v1/pairing/sessions",
                new CreatePairingSessionRequest("PC An", "windows", "2.1.0", "Asia/Ho_Chi_Minh"),
                Json))
            .Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        Assert.NotNull(pair1);

        var claimA = await (await publicClient.PostAsJsonAsync(
                "/v1/pairing/claim",
                new ClaimPairingRequest(pair1!.Code, "Điện thoại Mẹ", "android", "2.1.0"),
                Json))
            .Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);
        Assert.NotNull(claimA);

        using var desktopClient = factory.CreateClient();
        desktopClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", pair1.DesktopToken);

        var desktopLink = (await (await desktopClient.GetAsync("/v1/link/status"))
            .Content.ReadFromJsonAsync<LinkStatusResponse>(Json))!;
        var desktopDeviceId = desktopLink.DeviceId!.Value;

        // Seed a second parent mobile device (Phone B - Dad) inside the SAME family
        string phoneBToken;
        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<CloudDbContext>();
            var phoneBDeviceId = Guid.NewGuid();
            var (rawToken, tokenHash) = DeviceTokenService.Create(DeviceKind.Mobile);
            phoneBToken = rawToken;
            var now = DateTimeOffset.UtcNow;

            seedDb.Devices.Add(new Device
            {
                Id = phoneBDeviceId,
                FamilyId = claimA!.FamilyId,
                Kind = DeviceKind.Mobile,
                DisplayName = "Điện thoại Bố",
                Platform = "android",
                AppVersion = "2.1.0",
                CreatedAtUtc = now,
            });
            seedDb.DeviceTokens.Add(new DeviceToken
            {
                Id = Guid.NewGuid(),
                DeviceId = phoneBDeviceId,
                TokenHash = tokenHash,
                Scopes = DeviceScopes.Mobile,
                CreatedAtUtc = now,
            });
            await seedDb.SaveChangesAsync();
        }

        using var phoneA = factory.CreateClient();
        phoneA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", claimA!.MobileToken);

        using var phoneB = factory.CreateClient();
        phoneB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", phoneBToken);

        // 1. Phone A registers its 32-byte X25519 public key
        var (phoneAPrivate, phoneAPublic) = SnapshotEnvelopeCrypto.GenerateX25519KeyPair();
        var putKeyResp = await phoneA.PutAsJsonAsync(
            "/v1/devices/me/snapshot-key",
            new RegisterSnapshotKeyRequest(Convert.ToBase64String(phoneAPublic)),
            Json);
        Assert.Equal(HttpStatusCode.OK, putKeyResp.StatusCode);

        // Desktop fetches family snapshot keys and verifies Phone A's key fingerprint
        var listKeysResp = await desktopClient.GetAsync("/v1/devices/snapshot-keys");
        Assert.Equal(HttpStatusCode.OK, listKeysResp.StatusCode);
        var keyList = await listKeysResp.Content.ReadFromJsonAsync<DeviceSnapshotKeysResponse>(Json);
        var phoneAKeyDto = Assert.Single(keyList!.Devices, d => d.DeviceId == claimA.DeviceId);
        Assert.Equal(
            SnapshotEnvelopeCrypto.ComputeKeyFingerprintSha256(phoneAPublic),
            phoneAKeyDto.KeyFingerprintSha256);

        // 2. Phone A requests capture_snapshot (TTL = 60s)
        var createCmdResp = await phoneA.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(
                RemoteCommandKind.CaptureSnapshot,
                desktopDeviceId,
                SnapshotMode: SnapshotCaptureMode.Both),
            Json);
        Assert.Equal(HttpStatusCode.Created, createCmdResp.StatusCode);
        var createdCmd = (await createCmdResp.Content.ReadFromJsonAsync<CommandDto>(Json))!;
        Assert.Equal(RemoteCommandKind.CaptureSnapshot, createdCmd.Kind);
        Assert.Equal(SnapshotCaptureMode.Both, createdCmd.SnapshotMode);
        Assert.True((createdCmd.ExpiresAtUtc - createdCmd.CreatedAtUtc).TotalSeconds <= 61);

        // Immediate second snapshot command within 60s -> 429 Too Many Requests with Retry-After!
        var cooldownResp = await phoneA.PostAsJsonAsync(
            "/v1/commands",
            new CreateCommandRequest(
                RemoteCommandKind.CaptureSnapshot,
                desktopDeviceId,
                SnapshotMode: SnapshotCaptureMode.Screen),
            Json);
        Assert.Equal(HttpStatusCode.TooManyRequests, cooldownResp.StatusCode);
        Assert.NotNull(cooldownResp.Headers.RetryAfter);

        // 3. Desktop polls pending command -> Delivered
        var pollResp = await desktopClient.GetAsync("/v1/commands/pending?wait=0");
        Assert.Equal(HttpStatusCode.OK, pollResp.StatusCode);
        var deliveredCmd = (await pollResp.Content.ReadFromJsonAsync<CommandDto>(Json))!;
        Assert.Equal(createdCmd.Id, deliveredCmd.Id);

        // 4. Oversized upload (> 512 KB) -> 413 Payload Too Large
        var oversized = new byte[SnapshotEnvelopeCrypto.MaxEnvelopeBytes + 1024];
        oversized[0] = SnapshotEnvelopeCrypto.CurrentEnvelopeVersion;
        using (var oversizedContent = new ByteArrayContent(oversized))
        {
            oversizedContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            var put413 = await desktopClient.PutAsync($"/v1/snapshots/{createdCmd.Id:D}/blob", oversizedContent);
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, put413.StatusCode);
        }

        // 5. Desktop encrypts real E2EE snapshot envelope and uploads <= 512 KB
        var screenJpegBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(4096));
        var manifest = new SnapshotPayloadManifestDto(
            CommandId: deliveredCmd.Id,
            CapturedAtUtc: DateTimeOffset.UtcNow,
            CaptureMode: SnapshotCaptureMode.Both,
            ScreenStatus: SnapshotPartStatuses.Ok,
            ScreenJpegBase64: screenJpegBase64,
            ScreenWidth: 1280,
            ScreenHeight: 720,
            WebcamStatus: SnapshotPartStatuses.CameraBusyOnlineClass,
            WebcamJpegBase64: null,
            WebcamWidth: null,
            WebcamHeight: null);

        var envelope = SnapshotEnvelopeCrypto.EncryptManifest(
            manifest,
            Convert.FromBase64String(phoneAKeyDto.PublicKeyBase64),
            claimA.FamilyId,
            desktopDeviceId,
            claimA.DeviceId,
            deliveredCmd.ExpiresAtUtc.ToUnixTimeSeconds());

        using (var validContent = new ByteArrayContent(envelope))
        {
            validContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            var put200 = await desktopClient.PutAsync($"/v1/snapshots/{createdCmd.Id:D}/blob", validContent);
            Assert.Equal(HttpStatusCode.OK, put200.StatusCode);
        }

        // Simulate boundary race at 59.9s -> 60.5s: ExpiresAtUtc has just passed AFTER PUT /blob stored PayloadReadyAtUtc,
        // BEFORE Desktop's POST /result arrives. Concurrent phone poll / service poll / TryExpireCommandAtomicallyAsync
        // MUST preserve the uploaded ciphertext during the 15s PayloadReadyAtUtc grace window without mutating ExpiresAtUtc AAD (#233)!
        await using (var boundaryScope = factory.Services.CreateAsyncScope())
        {
            var boundaryDb = boundaryScope.ServiceProvider.GetRequiredService<CloudDbContext>();
            var pastExpiry = DateTimeOffset.UtcNow.AddSeconds(-2);
            await boundaryDb.Commands
                .Where(c => c.Id == createdCmd.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpiresAtUtc, pastExpiry));
        }

        // Re-encrypt using the command's immutable ExpiresAtUtc AAD so AAD verification remains exact:
        CommandDto midPollCmd = (await (await phoneA.GetAsync($"/v1/commands/{createdCmd.Id:D}")).Content.ReadFromJsonAsync<CommandDto>(Json))!;
        Assert.Equal(EduFocus.Cloud.Contracts.Commands.RemoteCommandStatus.Delivered, midPollCmd.Status);

        var protPoll = await desktopClient.GetAsync("/v1/commands/pending?wait=0&kind=protection");
        Assert.Equal(HttpStatusCode.NoContent, protPoll.StatusCode);

        await using (var checkScope = factory.Services.CreateAsyncScope())
        {
            var checkDb = checkScope.ServiceProvider.GetRequiredService<CloudDbContext>();
            Assert.True(await checkDb.EncryptedSnapshots.AnyAsync(s => s.CommandId == createdCmd.Id));
            // Update ciphertext to match the backdated ExpiresAtUtc AAD for step 7 decryption check:
            envelope = SnapshotEnvelopeCrypto.EncryptManifest(
                manifest,
                Convert.FromBase64String(phoneAKeyDto.PublicKeyBase64),
                claimA.FamilyId,
                desktopDeviceId,
                claimA.DeviceId,
                midPollCmd.ExpiresAtUtc.ToUnixTimeSeconds());
            await checkDb.EncryptedSnapshots
                .Where(s => s.CommandId == createdCmd.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Ciphertext, envelope)
                    .SetProperty(x => x.ByteLength, envelope.Length));
            deliveredCmd = midPollCmd;
        }

        var reportResp = await desktopClient.PostAsJsonAsync(
            $"/v1/commands/{createdCmd.Id:D}/result",
            new ReportCommandResultRequest(RemoteCommandOutcome.Succeeded, SnapshotCommandResultCodes.Ok),
            Json);
        Assert.Equal(HttpStatusCode.OK, reportResp.StatusCode);

        // 6. Phone B (even in the same family!) is forbidden (403) from downloading Phone A's snapshot
        var phoneBGet = await phoneB.GetAsync($"/v1/snapshots/{createdCmd.Id:D}/blob");
        Assert.Equal(HttpStatusCode.Forbidden, phoneBGet.StatusCode);

        // 7. Phone A downloads once -> 200 OK + decrypts cleanly + immediate Burn-on-Read!
        var firstGet = await phoneA.GetAsync($"/v1/snapshots/{createdCmd.Id:D}/blob");
        Assert.Equal(HttpStatusCode.OK, firstGet.StatusCode);
        var downloadedBytes = await firstGet.Content.ReadAsByteArrayAsync();
        Assert.Equal(envelope, downloadedBytes);

        var decrypted = SnapshotEnvelopeCrypto.DecryptManifest(
            downloadedBytes,
            phoneAPrivate,
            deliveredCmd.Id,
            claimA.FamilyId,
            desktopDeviceId,
            claimA.DeviceId,
            deliveredCmd.ExpiresAtUtc.ToUnixTimeSeconds());
        Assert.Equal(screenJpegBase64, decrypted.ScreenJpegBase64);
        Assert.Equal(SnapshotPartStatuses.CameraBusyOnlineClass, decrypted.WebcamStatus);

        // Immediate 2nd GET returns 404 Not Found and 0 rows remain in EncryptedSnapshots table!
        var secondGet = await phoneA.GetAsync($"/v1/snapshots/{createdCmd.Id:D}/blob");
        Assert.Equal(HttpStatusCode.NotFound, secondGet.StatusCode);

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<CloudDbContext>();
        Assert.False(await db.EncryptedSnapshots.AnyAsync(s => s.CommandId == createdCmd.Id));
    }
}
