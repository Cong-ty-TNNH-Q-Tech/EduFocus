using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace EduFocus.WPF.Services;

public enum AuthenticodeTrustStatus
{
    Valid,
    Unsigned,
    Revoked,
    Expired,
    RevocationOffline,
    UntrustedOrInvalid,
}

public sealed record AuthenticodeSignerIdentity(
    string CertificateThumbprintSha256,
    string CertificateThumbprintSha1,
    string PublicKeySpkiSha256,
    string Subject,
    string Issuer,
    DateTimeOffset NotBeforeUtc,
    DateTimeOffset NotAfterUtc)
{
    public static AuthenticodeSignerIdentity FromCertificate(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        var certSha256 = Convert.ToHexString(certificate.GetCertHash(HashAlgorithmName.SHA256));
        var certSha1 = Convert.ToHexString(certificate.GetCertHash(HashAlgorithmName.SHA1));
        var spkiBytes = certificate.PublicKey.ExportSubjectPublicKeyInfo();
        var spkiSha256 = Convert.ToHexString(SHA256.HashData(spkiBytes));

        return new AuthenticodeSignerIdentity(
            certSha256,
            certSha1,
            spkiSha256,
            certificate.Subject,
            certificate.Issuer,
            new DateTimeOffset(certificate.NotBefore.ToUniversalTime(), TimeSpan.Zero),
            new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero));
    }

    public bool MatchesSamePublisher(AuthenticodeSignerIdentity other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return string.Equals(
                   PublicKeySpkiSha256,
                   other.PublicKeySpkiSha256,
                   StringComparison.OrdinalIgnoreCase)
               || string.Equals(
                   CertificateThumbprintSha256,
                   other.CertificateThumbprintSha256,
                   StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record AuthenticodeVerificationResult(
    AuthenticodeTrustStatus Status,
    int Win32HResult,
    bool UsedCachedRevocationFallback,
    AuthenticodeSignerIdentity? Signer);

public sealed record UpdaterTrustOptions
{
    public IReadOnlySet<string> PinnedThumbprints { get; init; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlySet<string> PinnedPublicKeySpkiSha256 { get; init; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public bool RequireSamePublisherAsInstalledBinaries { get; init; } = true;

    public bool RequireSha256Manifest { get; init; } = true;

    public bool AllowCachedRevocationFallback { get; init; }

    public string? InstalledAppExecutablePath { get; init; } = Environment.ProcessPath;

    public string? InstalledServiceExecutablePath { get; init; } = ResolveDefaultServiceExePath();

    public string? UpdateFeedUrl { get; init; }

    public IReadOnlySet<string> AdditionalAllowedDownloadHosts { get; init; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public bool EnforceAuthenticode { get; init; } =
#if DEBUG
        false;
#else
        true;
#endif

    public static UpdaterTrustOptions FromAssemblyMetadata(Assembly? assembly = null)
    {
        var target = assembly ?? typeof(UpdaterTrustOptions).Assembly;
        var metadata = target.GetCustomAttributes<AssemblyMetadataAttribute>().ToList();

        var pinnedThumbs = ParseHexSet(
            metadata
                .Where(m => string.Equals(m.Key, "UpdaterPinnedThumbprints", StringComparison.Ordinal))
                .Select(m => m.Value));

        var pinnedSpki = ParseHexSet(
            metadata
                .Where(m => string.Equals(m.Key, "UpdaterPinnedSpkiSha256", StringComparison.Ordinal))
                .Select(m => m.Value));

        var feedUrl = metadata
            .Where(m => string.Equals(m.Key, "UpdaterFeedUrl", StringComparison.Ordinal))
            .Select(m => m.Value?.Trim())
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

        var extraHosts = ParseHostSet(
            metadata
                .Where(m => string.Equals(m.Key, "UpdaterAllowedDownloadHosts", StringComparison.Ordinal))
                .Select(m => m.Value));

        return new UpdaterTrustOptions
        {
            PinnedThumbprints = pinnedThumbs,
            PinnedPublicKeySpkiSha256 = pinnedSpki,
            UpdateFeedUrl = feedUrl,
            AdditionalAllowedDownloadHosts = extraHosts,
        };
    }

    public static HashSet<string> ParseHostSet(IEnumerable<string?> values)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in values)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            foreach (var token in raw.Split([',', ';', ' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries))
            {
                var trimmed = token.Trim();
                if (Uri.CheckHostName(trimmed) is UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6)
                {
                    set.Add(trimmed);
                }
            }
        }

        return set;
    }

    public static HashSet<string> ParseHexSet(IEnumerable<string?> values)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in values)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            foreach (var token in raw.Split([',', ';', ' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries))
            {
                var normalized = token.Replace(":", string.Empty, StringComparison.Ordinal)
                    .Replace("-", string.Empty, StringComparison.Ordinal)
                    .Trim()
                    .ToUpperInvariant();
                if (normalized.Length is 40 or 64 && normalized.All(Uri.IsHexDigit))
                    set.Add(normalized);
            }
        }

        return set;
    }

    private static string? ResolveDefaultServiceExePath()
    {
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath))
            return null;

        var dir = Path.GetDirectoryName(processPath);
        return string.IsNullOrWhiteSpace(dir)
            ? null
            : Path.Combine(dir, "EduFocus.Service.exe");
    }
}

public interface IUpdatePackageVerifier
{
    AuthenticodeVerificationResult VerifyFile(string filePath, bool allowCachedRevocationFallback);

    AuthenticodeSignerIdentity? TryReadSigner(string filePath);
}

public sealed class WindowsAuthenticodePackageVerifier : IUpdatePackageVerifier
{
    private static readonly Guid WinTrustActionGenericVerifyV2 =
        new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    private const uint WtdUiNone = 2;
    private const uint WtdRevokeWholeChain = 1;
    private const uint WtdChoiceFile = 1;
    private const uint WtdStateActionVerify = 1;
    private const uint WtdStateActionClose = 2;
    private const uint WtdRevocationCheckChainExcludeRoot = 0x00000080;
    private const uint WtdSaferFlag = 0x00000100;
    private const uint WtdCacheOnlyUrlRetrieval = 0x00001000;

    public const int HrTrustENoSignature = unchecked((int)0x800B0100);
    public const int HrCertEExpired = unchecked((int)0x800B0101);
    public const int HrCertERevoked = unchecked((int)0x800B010C);
    public const int HrCryptERevoked = unchecked((int)0x80092010);
    public const int HrCryptENoRevocationCheck = unchecked((int)0x80092012);
    public const int HrCryptERevocationOffline = unchecked((int)0x80092013);

    private const int CertQueryObjectFile = 1;
    private const int CertQueryContentFlagPkcs7SignedEmbed = 1 << 10;
    private const int CertQueryFormatFlagBinary = 1 << 1;
    private const int CmsgSignerCertInfoParam = 7;
    private const uint X509AsnEncoding = 0x00000001;
    private const uint Pkcs7AsnEncoding = 0x00010000;
    private const uint CertFindSubjectCert = 0x000B0000;

    public AuthenticodeVerificationResult VerifyFile(
        string filePath,
        bool allowCachedRevocationFallback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (!File.Exists(filePath))
            return new AuthenticodeVerificationResult(AuthenticodeTrustStatus.UntrustedOrInvalid, -1, false, null);

        var onlineFlags = WtdRevocationCheckChainExcludeRoot | WtdSaferFlag;
        var hr = RunWinVerifyTrust(filePath, onlineFlags);
        var usedFallback = false;

        if (hr == HrCryptERevocationOffline && allowCachedRevocationFallback)
        {
            var cachedFlags = onlineFlags | WtdCacheOnlyUrlRetrieval;
            var cachedHr = RunWinVerifyTrust(filePath, cachedFlags);
            if (cachedHr == 0)
            {
                hr = 0;
                usedFallback = true;
            }
            else
            {
                hr = cachedHr;
            }
        }

        var status = ClassifyHResult(hr);
        var signer = TryReadSigner(filePath);
        if (status == AuthenticodeTrustStatus.Valid && signer is null)
        {
            status = AuthenticodeTrustStatus.UntrustedOrInvalid;
        }

        return new AuthenticodeVerificationResult(status, hr, usedFallback, signer);
    }

    public AuthenticodeSignerIdentity? TryReadSigner(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        IntPtr certStore = IntPtr.Zero;
        IntPtr cryptMsg = IntPtr.Zero;
        IntPtr signerCertInfoBuffer = IntPtr.Zero;
        IntPtr certContext = IntPtr.Zero;

        try
        {
            if (!CryptQueryObject(
                    CertQueryObjectFile,
                    filePath,
                    CertQueryContentFlagPkcs7SignedEmbed,
                    CertQueryFormatFlagBinary,
                    0,
                    out _,
                    out _,
                    out _,
                    ref certStore,
                    ref cryptMsg,
                    IntPtr.Zero)
                || certStore == IntPtr.Zero
                || cryptMsg == IntPtr.Zero)
            {
                return null;
            }

            uint size = 0;
            if (!CryptMsgGetParam(cryptMsg, CmsgSignerCertInfoParam, 0, IntPtr.Zero, ref size) || size == 0)
                return null;

            signerCertInfoBuffer = Marshal.AllocHGlobal((int)size);
            if (!CryptMsgGetParam(cryptMsg, CmsgSignerCertInfoParam, 0, signerCertInfoBuffer, ref size))
                return null;

            certContext = CertFindCertificateInStore(
                certStore,
                X509AsnEncoding | Pkcs7AsnEncoding,
                0,
                CertFindSubjectCert,
                signerCertInfoBuffer,
                IntPtr.Zero);
            if (certContext == IntPtr.Zero)
                return null;

            using var certificate = new X509Certificate2(certContext);
            return AuthenticodeSignerIdentity.FromCertificate(certificate);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (certContext != IntPtr.Zero)
                CertFreeCertificateContext(certContext);
            if (signerCertInfoBuffer != IntPtr.Zero)
                Marshal.FreeHGlobal(signerCertInfoBuffer);
            if (cryptMsg != IntPtr.Zero)
                CryptMsgClose(cryptMsg);
            if (certStore != IntPtr.Zero)
                CertCloseStore(certStore, 0);
        }
    }

    public static AuthenticodeTrustStatus ClassifyHResult(int hr) => hr switch
    {
        0 => AuthenticodeTrustStatus.Valid,
        HrTrustENoSignature => AuthenticodeTrustStatus.Unsigned,
        HrCertERevoked or HrCryptERevoked => AuthenticodeTrustStatus.Revoked,
        HrCertEExpired => AuthenticodeTrustStatus.Expired,
        HrCryptERevocationOffline or HrCryptENoRevocationCheck => AuthenticodeTrustStatus.RevocationOffline,
        _ => AuthenticodeTrustStatus.UntrustedOrInvalid,
    };

    private static int RunWinVerifyTrust(string filePath, uint providerFlags)
    {
        var actionGuid = WinTrustActionGenericVerifyV2;
        var filePathPtr = Marshal.StringToCoTaskMemUni(filePath);
        var fileInfoPtr = Marshal.AllocCoTaskMem(Marshal.SizeOf<WinTrustFileInfo>());

        var data = new WinTrustData
        {
            cbStruct = (uint)Marshal.SizeOf<WinTrustData>(),
            dwUIChoice = WtdUiNone,
            fdwRevocationChecks = WtdRevokeWholeChain,
            dwUnionChoice = WtdChoiceFile,
            pFile = fileInfoPtr,
            dwStateAction = WtdStateActionVerify,
            dwProvFlags = providerFlags,
        };

        try
        {
            var fileInfo = new WinTrustFileInfo
            {
                cbStruct = (uint)Marshal.SizeOf<WinTrustFileInfo>(),
                pcwszFilePath = filePathPtr,
            };
            Marshal.StructureToPtr(fileInfo, fileInfoPtr, fDeleteOld: false);

            return WinVerifyTrust(IntPtr.Zero, ref actionGuid, ref data);
        }
        finally
        {
            if (data.hWVTStateData != IntPtr.Zero)
            {
                data.dwStateAction = WtdStateActionClose;
                _ = WinVerifyTrust(IntPtr.Zero, ref actionGuid, ref data);
            }

            Marshal.FreeCoTaskMem(fileInfoPtr);
            Marshal.FreeCoTaskMem(filePathPtr);
        }
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false)]
    private static extern int WinVerifyTrust(
        IntPtr hwnd,
        [MarshalAs(UnmanagedType.LPStruct)] ref Guid pgActionID,
        ref WinTrustData pWVTData);

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CryptQueryObject(
        int dwObjectType,
        [MarshalAs(UnmanagedType.LPWStr)] string pvObject,
        int dwExpectedContentTypeFlags,
        int dwExpectedFormatTypeFlags,
        int dwFlags,
        out int pdwMsgAndCertEncodingType,
        out int pdwContentType,
        out int pdwFormatType,
        ref IntPtr phCertStore,
        ref IntPtr phMsg,
        IntPtr ppvContext);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptMsgGetParam(
        IntPtr hCryptMsg,
        int dwParamType,
        int dwIndex,
        IntPtr pvData,
        ref uint pcbData);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern IntPtr CertFindCertificateInStore(
        IntPtr hCertStore,
        uint dwCertEncodingType,
        uint dwFindFlags,
        uint dwFindType,
        IntPtr pvFindPara,
        IntPtr pPrevCertContext);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CertFreeCertificateContext(IntPtr pCertContext);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptMsgClose(IntPtr hCryptMsg);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CertCloseStore(IntPtr hCertStore, uint dwFlags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustFileInfo
    {
        public uint cbStruct;
        public IntPtr pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustData
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }
}
