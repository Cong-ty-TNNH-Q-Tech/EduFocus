using EduFocus.Ports.DTOs;

namespace EduFocus.Ports.Outbound.Cloud;

public interface ILicenseTokenVerifierPort
{
    VerifiedLicenseTokenResult VerifyAndParse(
        string? signedToken,
        Guid expectedFamilyId,
        Guid expectedDesktopDeviceId,
        DateTimeOffset nowUtc,
        long? maxObservedIssuedAtUnixSeconds = null);
}
