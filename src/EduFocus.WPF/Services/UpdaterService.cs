using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Ports.Outbound.Services;
using EduFocus.SqliteDataAccess.Persistence;

namespace EduFocus.WPF.Services;

/// <summary>
/// Checks the configured release feed for updates and applies verified MSI packages (#55, #144, #155, #211).
/// Enforces HTTPS host allowlisting, mandatory SHA-256 manifest verification, WinVerifyTrust
/// certificate chain + revocation checking, and publisher/signer pinning before msiexec runs.
/// </summary>
public class UpdaterService : IDisposable
{
    private const string Owner = "Cong-ty-TNNH-Q-Tech";
    private const string Repo = "EduFocus";
    private const string DefaultApiUrl = $"https://api.github.com/repos/{Owner}/{Repo}/releases";
    private const long MaxDownloadBytes = 250L * 1024 * 1024;
    private const long MaxChecksumBytes = 1024L * 1024;
    private const int MaxRedirects = 5;

    public static readonly TimeSpan DefaultStagingRetention = TimeSpan.FromHours(24);

    private static readonly HashSet<string> DefaultAllowedDownloadHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "github.com",
        "api.github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com",
    };

    private readonly HttpClient _http;
    private readonly AppExitState? _exitState;
    private readonly IAppLogger? _logger;
    private readonly UpdaterTrustOptions _trustOptions;
    private readonly Uri _feedUri;
    private readonly HashSet<string> _allowedDownloadHosts;
    private readonly IUpdatePackageVerifier _verifier;
    private readonly Func<string, bool> _installerLauncher;
    private readonly Action _requestApplicationShutdown;
    private readonly string _stagingRootDirectory;
    private readonly TimeProvider _timeProvider;

    public UpdaterService(
        AppExitState? exitState = null,
        IAppLogger? logger = null,
        UpdaterTrustOptions? trustOptions = null,
        IUpdatePackageVerifier? verifier = null,
        string? stagingRootDirectory = null,
        HttpMessageHandler? messageHandler = null,
        Func<string, bool>? installerLauncher = null,
        Action? requestApplicationShutdown = null,
        TimeProvider? timeProvider = null)
    {
        _exitState = exitState;
        _logger = logger;
        _trustOptions = trustOptions ?? UpdaterTrustOptions.FromAssemblyMetadata();
        _allowedDownloadHosts = new HashSet<string>(DefaultAllowedDownloadHosts, StringComparer.OrdinalIgnoreCase);
        foreach (var extraHost in _trustOptions.AdditionalAllowedDownloadHosts)
        {
            if (!string.IsNullOrWhiteSpace(extraHost))
                _allowedDownloadHosts.Add(extraHost.Trim());
        }

        _feedUri = ResolveFeedUri(_trustOptions.UpdateFeedUrl, _allowedDownloadHosts);
        _verifier = verifier ?? new WindowsAuthenticodePackageVerifier();
        _installerLauncher = installerLauncher ?? LaunchMsiExec;
        _requestApplicationShutdown = requestApplicationShutdown
            ?? (() => System.Windows.Application.Current?.Shutdown());
        _stagingRootDirectory = string.IsNullOrWhiteSpace(stagingRootDirectory)
            ? Path.Combine(EduFocusDatabaseOptions.DefaultDirectory, "updates")
            : Path.GetFullPath(stagingRootDirectory);
        _timeProvider = timeProvider ?? TimeProvider.System;

        var handler = messageHandler ?? new SocketsHttpHandler { AllowAutoRedirect = false };
        _http = new HttpClient(handler, disposeHandler: messageHandler is null)
        {
            Timeout = TimeSpan.FromMinutes(30),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"EduFocus/{CurrentVersion}");
    }

    public void Dispose()
    {
        _http.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Current EduFocus assembly version (e.g. "1.0.0" or "2.7.0-rc.1").</summary>
    public static string CurrentVersion =>
        AppVersionInfo.GetDisplayVersion(typeof(UpdaterService).Assembly).TrimStart('v');

    private static string StripPreRelease(string tag, out string preRelease)
    {
        tag = tag.Trim().TrimStart('v');
        var plus = tag.IndexOf('+');
        if (plus >= 0)
            tag = tag[..plus];

        var dash = tag.IndexOf('-');
        if (dash >= 0)
        {
            preRelease = tag[(dash + 1)..];
            return tag[..dash];
        }

        preRelease = string.Empty;
        return tag;
    }

    public static bool IsNewerVersion(string candidateTag, string currentVersionText, bool candidateIsPreRelease = false)
    {
        var candidateNumericText = StripPreRelease(candidateTag, out var candidatePre);
        var currentNumericText = StripPreRelease(currentVersionText, out var currentPre);

        if (!Version.TryParse(candidateNumericText, out var candidate)
            || !Version.TryParse(currentNumericText, out var current))
        {
            return false;
        }

        var candidateHasPre = candidateIsPreRelease || candidatePre.Length > 0;
        var currentHasPre = currentPre.Length > 0;

        if (!currentHasPre && candidateHasPre)
            return false;

        var cmp = candidate.CompareTo(current);
        if (cmp != 0)
            return cmp > 0;

        if (currentHasPre && !candidateHasPre)
            return true;

        if (currentHasPre && candidateHasPre)
            return CompareSemVerPreRelease(candidatePre, currentPre) > 0;

        return false;
    }

    private static int CompareSemVerPreRelease(string left, string right)
    {
        var leftParts = left.Split('.', StringSplitOptions.None);
        var rightParts = right.Split('.', StringSplitOptions.None);
        var minLength = Math.Min(leftParts.Length, rightParts.Length);

        for (var i = 0; i < minLength; i++)
        {
            var l = leftParts[i];
            var r = rightParts[i];
            var lNum = IsAsciiDigitsOnly(l);
            var rNum = IsAsciiDigitsOnly(r);

            if (lNum && rNum)
            {
                var lTrimmed = l.TrimStart('0');
                var rTrimmed = r.TrimStart('0');
                var lenCmp = lTrimmed.Length.CompareTo(rTrimmed.Length);
                if (lenCmp != 0)
                    return lenCmp;

                var numCmp = string.CompareOrdinal(lTrimmed, rTrimmed);
                if (numCmp != 0)
                    return numCmp;

                continue;
            }

            if (lNum != rNum)
            {
                // SemVer 2.0.0 §11.4.3: numeric identifiers always have lower precedence than non-numeric identifiers.
                return lNum ? -1 : 1;
            }

            var strCmp = string.Compare(l, r, StringComparison.OrdinalIgnoreCase);
            if (strCmp == 0)
                strCmp = string.CompareOrdinal(l, r);
            if (strCmp != 0)
                return strCmp;
        }

        return leftParts.Length.CompareTo(rightParts.Length);
    }

    private static bool IsAsciiDigitsOnly(string value)
    {
        if (string.IsNullOrEmpty(value))
            return false;

        foreach (var ch in value)
        {
            if (ch is < '0' or > '9')
                return false;
        }

        return true;
    }

    /// <summary>
    /// Checks the configured release feed for a newer version. Returns <c>null</c> only when
    /// the release list was successfully retrieved and no newer version exists;
    /// network, HTTP or payload failures are logged and thrown so the UI never
    /// falsely claims the app is up to date (#155, #211).
    /// </summary>
    public async Task<ReleaseInfo?> CheckForUpdateAsync(CancellationToken cancellationToken = default) =>
        await CheckForUpdateCoreAsync(CurrentVersion, cancellationToken);

    internal async Task<ReleaseInfo?> CheckForUpdateCoreAsync(
        string currentVersionText,
        CancellationToken cancellationToken = default)
    {
        CleanupStaleStagingDirectories();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(15));

        try
        {
            using var response = await GetWithValidatedRedirectsAsync(_feedUri, cts.Token);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                throw new InvalidOperationException(
                    "Máy chủ cập nhật tạm thời giới hạn số lần kiểm tra. Vui lòng thử lại sau ít phút.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"Máy chủ phát hành trả về mã lỗi HTTP {(int)response.StatusCode}.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cts.Token);
            var releases = await JsonSerializer.DeserializeAsync<GitHubRelease[]>(
                stream,
                cancellationToken: cts.Token);

            if (releases is null || releases.Length == 0)
                return null;

            var release = releases.FirstOrDefault(r =>
                !r.Draft && IsNewerVersion(r.TagName, currentVersionText, r.Prerelease));
            if (release is null)
                return null;

            var latestDisplay = release.TagName.TrimStart('v');
            var asset = Array.Find(
                release.Assets ?? [],
                a => a.Name.Contains("win-x64", StringComparison.OrdinalIgnoreCase)
                    && a.Name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase));
            if (asset is null)
            {
                throw new InvalidOperationException(
                    $"Bản phát hành v{latestDisplay} chưa có gói cài đặt MSI cho Windows x64.");
            }

            var checksumAsset = Array.Find(
                release.Assets ?? [],
                a => a.Name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase));

            return new ReleaseInfo(
                latestDisplay,
                release.TagName,
                release.Body ?? string.Empty,
                asset.BrowserDownloadUrl,
                asset.Size,
                checksumAsset?.BrowserDownloadUrl);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            _logger?.Warning(LogCategories.App, "Update check timed out after 15 seconds.");
            throw new InvalidOperationException(
                "Hết thời gian chờ khi kết nối tới máy chủ cập nhật. Kiểm tra mạng và thử lại.",
                ex);
        }
        catch (HttpRequestException ex)
        {
            _logger?.Warning(LogCategories.App, $"Update check network error ({ex.GetType().Name}).");
            throw new InvalidOperationException(
                "Không kết nối được máy chủ cập nhật. Kiểm tra kết nối mạng và thử lại.",
                ex);
        }
        catch (JsonException ex)
        {
            _logger?.Warning(LogCategories.App, "Update check received malformed JSON from update feed.");
            throw new InvalidOperationException(
                "Phản hồi từ máy chủ cập nhật không đúng định dạng.",
                ex);
        }
        catch (InvalidOperationException ex)
        {
            _logger?.Warning(LogCategories.App, $"Update check failed: {ex.Message}");
            throw;
        }
    }

    /// <summary>
    /// Downloads the verified MSI package, verifies SHA-256 manifest, Authenticode
    /// revocation status and pinned publisher identity, closes protection cleanly,
    /// and launches <c>msiexec</c>.
    /// </summary>
    public async Task DownloadAndApplyAsync(
        ReleaseInfo release,
        IProgress<int>? progress = null,
        Func<Task>? beforeRestartAsync = null,
        Action? beforeRestart = null)
    {
        ArgumentNullException.ThrowIfNull(release);

        var downloadUri = ValidateAllowedUri(release.DownloadUrl);
        var assetFileName = Path.GetFileName(downloadUri.LocalPath);
        if (!assetFileName.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Chỉ hỗ trợ cài đặt tự động bằng gói MSI đã ký.");

        if (_trustOptions.RequireSha256Manifest && string.IsNullOrWhiteSpace(release.Sha256SumsUrl))
        {
            throw new InvalidOperationException(
                "Bản phát hành thiếu tệp kiểm tra toàn vẹn SHA256SUMS.txt. Đã chặn cài đặt.");
        }

        if (Environment.IsPrivilegedProcess)
            DataDirectorySecurity.EnsureSecure(_stagingRootDirectory);
        else
            Directory.CreateDirectory(_stagingRootDirectory);

        var safeVersion = string.Concat(release.Version.Split(Path.GetInvalidFileNameChars()));
        var workDir = Path.Combine(_stagingRootDirectory, $"EduFocus-update-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDir);
        var tempFile = Path.Combine(workDir, $"EduFocus-{safeVersion}.msi");

        var installerLaunched = false;
        try
        {
            using (var response = await GetWithValidatedRedirectsAsync(downloadUri, CancellationToken.None))
            {
                response.EnsureSuccessStatusCode();

                if (response.Content.Headers.ContentLength is > MaxDownloadBytes)
                    throw new InvalidOperationException("Tệp cài đặt vượt quá giới hạn dung lượng cho phép.");

                var total = release.SizeBytes > 0 ? release.SizeBytes : response.Content.Headers.ContentLength;
                await using var downloadStream = await response.Content.ReadAsStreamAsync();
                await using var fileStream = File.Create(tempFile);

                var buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await downloadStream.ReadAsync(buffer)) > 0)
                {
                    received += read;
                    if (received > MaxDownloadBytes)
                        throw new InvalidOperationException("Tệp cài đặt vượt quá giới hạn dung lượng cho phép.");

                    await fileStream.WriteAsync(buffer.AsMemory(0, read));
                    if (total.HasValue && total.Value > 0)
                        progress?.Report((int)Math.Min(100, received * 100 / total.Value));
                }
            }

            progress?.Report(100);

            if (!string.IsNullOrWhiteSpace(release.Sha256SumsUrl))
                await VerifySha256FromManifestAsync(tempFile, assetFileName, release.Sha256SumsUrl, CancellationToken.None);

            if (_trustOptions.EnforceAuthenticode)
                VerifyAuthenticodeAndPublisher(tempFile);

            // Launch msiexec BEFORE disabling protection or approving PIN-free exit (#144).
            // If Process.Start fails or UAC is cancelled, protection stays ON and exit remains guarded.
            if (!_installerLauncher(tempFile))
                throw new InvalidOperationException("Không thể khởi chạy trình cài đặt MSI.");

            installerLaunched = true;

            await PrepareForRestartAsync(beforeRestartAsync, beforeRestart);
            _exitState?.ApproveExit();
            _requestApplicationShutdown();
        }
        catch (Exception ex)
        {
            _exitState?.RevokeExitApproval();
            _logger?.Error(LogCategories.App, $"Update package verification or apply failed: {ex.Message}", ex);
            if (!installerLaunched)
                TryDeleteDirectory(workDir);
            throw;
        }
    }

    internal void VerifyAuthenticodeAndPublisher(string msiFilePath)
    {
        var result = _verifier.VerifyFile(msiFilePath, _trustOptions.AllowCachedRevocationFallback);

        if (result.UsedCachedRevocationFallback)
        {
            _logger?.Warning(
                LogCategories.App,
                "Online CRL/OCSP endpoint was unreachable (0x80092013); verified MSI revocation against OS revocation cache.");
        }

        switch (result.Status)
        {
            case AuthenticodeTrustStatus.Valid:
                break;

            case AuthenticodeTrustStatus.Revoked:
                throw new InvalidOperationException(
                    "Chứng chỉ ký số của gói cài đặt đã bị thu hồi (revoked). Đã chặn cài đặt để bảo vệ máy tính.");

            case AuthenticodeTrustStatus.Expired:
                throw new InvalidOperationException(
                    "Chứng chỉ ký số của gói cài đặt đã hết hạn và không có dấu thời gian hợp lệ.");

            case AuthenticodeTrustStatus.RevocationOffline:
                throw new InvalidOperationException(
                    "Không thể xác minh trạng thái thu hồi chứng chỉ ký số (CRL/OCSP không phản hồi). Vui lòng kiểm tra mạng và thử lại.");

            case AuthenticodeTrustStatus.Unsigned:
                throw new InvalidOperationException(
                    "Gói cài đặt chưa được ký số Authenticode. Đã chặn cài đặt.");

            default:
                throw new InvalidOperationException(
                    "Chữ ký số của gói cài đặt không hợp lệ hoặc không được tin cậy.");
        }

        if (result.Signer is not { } msiSigner)
        {
            throw new InvalidOperationException(
                "Không đọc được thông tin nhà phát hành từ chữ ký số của gói cài đặt.");
        }

        var hasExplicitPins = _trustOptions.PinnedThumbprints.Count > 0
            || _trustOptions.PinnedPublicKeySpkiSha256.Count > 0;
        var matchesExplicitPin =
            _trustOptions.PinnedThumbprints.Contains(msiSigner.CertificateThumbprintSha256)
            || _trustOptions.PinnedThumbprints.Contains(msiSigner.CertificateThumbprintSha1)
            || _trustOptions.PinnedPublicKeySpkiSha256.Contains(msiSigner.PublicKeySpkiSha256);

        if (hasExplicitPins && !matchesExplicitPin)
        {
            throw new InvalidOperationException(
                "Gói cập nhật không được ký bởi chứng chỉ nhà phát hành EduFocus đã ghim (sai publisher).");
        }

        AuthenticodeSignerIdentity? installedPublisher = null;
        if (_trustOptions.RequireSamePublisherAsInstalledBinaries)
        {
            var appSigner = !string.IsNullOrWhiteSpace(_trustOptions.InstalledAppExecutablePath)
                && File.Exists(_trustOptions.InstalledAppExecutablePath)
                ? _verifier.TryReadSigner(_trustOptions.InstalledAppExecutablePath)
                : null;
            var serviceSigner = !string.IsNullOrWhiteSpace(_trustOptions.InstalledServiceExecutablePath)
                && File.Exists(_trustOptions.InstalledServiceExecutablePath)
                ? _verifier.TryReadSigner(_trustOptions.InstalledServiceExecutablePath)
                : null;

            if (appSigner is not null
                && serviceSigner is not null
                && !appSigner.MatchesSamePublisher(serviceSigner))
            {
                throw new InvalidOperationException(
                    "Chữ ký số giữa EduFocus.exe và EduFocus.Service.exe trên máy không đồng nhất nhà phát hành.");
            }

            installedPublisher = serviceSigner ?? appSigner;
            if (installedPublisher is not null
                && !msiSigner.MatchesSamePublisher(installedPublisher)
                && !(hasExplicitPins && matchesExplicitPin))
            {
                throw new InvalidOperationException(
                    "Nhà phát hành ký gói MSI không khớp với nhà phát hành của bản EduFocus đang cài đặt.");
            }
        }

        if (!hasExplicitPins && installedPublisher is null)
        {
            throw new InvalidOperationException(
                "Chưa xác định được nhà phát hành tin cậy (publisher pin) cho trình cập nhật tự động. Vui lòng tải bản cài đặt từ trang phát hành chính thức.");
        }
    }

    private static Uri ResolveFeedUri(string? configuredFeedUrl, HashSet<string> allowedHosts)
    {
        if (string.IsNullOrWhiteSpace(configuredFeedUrl))
            return new Uri(DefaultApiUrl);

        if (!Uri.TryCreate(configuredFeedUrl.Trim(), UriKind.Absolute, out var customUri)
            || customUri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(customUri.UserInfo))
        {
            throw new InvalidOperationException("Địa chỉ máy chủ kiểm tra cập nhật phải sử dụng HTTPS hợp lệ.");
        }

        allowedHosts.Add(customUri.DnsSafeHost);
        return customUri;
    }

    private Uri ValidateAllowedUri(string url) =>
        ValidateDownloadUri(url, _allowedDownloadHosts);

    internal static Uri ValidateDownloadUri(string url) =>
        ValidateDownloadUri(url, DefaultAllowedDownloadHosts);

    internal static Uri ValidateDownloadUri(string url, IReadOnlySet<string> allowedHosts)
    {
        if (string.IsNullOrWhiteSpace(url)
            || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !allowedHosts.Contains(uri.DnsSafeHost))
        {
            throw new InvalidOperationException("Nguồn tải bản cập nhật không hợp lệ hoặc không được tin cậy.");
        }

        return uri;
    }

    private async Task<HttpResponseMessage> GetWithValidatedRedirectsAsync(
        Uri initialUri,
        CancellationToken cancellationToken)
    {
        var currentUri = initialUri;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            var response = await _http.GetAsync(currentUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!IsRedirectStatus(response.StatusCode))
                return response;

            var location = response.Headers.Location;
            response.Dispose();
            if (location is null)
                throw new InvalidOperationException("Chuyển hướng tải bản cập nhật thiếu địa chỉ đích.");

            var nextUri = location.IsAbsoluteUri ? location : new Uri(currentUri, location);
            currentUri = ValidateAllowedUri(nextUri.ToString());
        }

        throw new InvalidOperationException("Quá nhiều chuyển hướng khi tải bản cập nhật.");
    }

    private static bool IsRedirectStatus(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Redirect
            or HttpStatusCode.RedirectMethod
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    private async Task VerifySha256FromManifestAsync(
        string filePath,
        string assetFileName,
        string sha256SumsUrl,
        CancellationToken cancellationToken)
    {
        var sumsUri = ValidateAllowedUri(sha256SumsUrl);
        using var response = await GetWithValidatedRedirectsAsync(sumsUri, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is > MaxChecksumBytes)
            throw new InvalidOperationException("Tệp kiểm tra SHA256SUMS.txt vượt quá giới hạn.");

        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        string? expectedHash = null;

        foreach (var rawLine in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = rawLine.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2)
                continue;

            var name = Path.GetFileName(parts[1].Trim().TrimStart('*'));
            if (string.Equals(name, assetFileName, StringComparison.OrdinalIgnoreCase))
            {
                expectedHash = parts[0].Trim();
                break;
            }
        }

        if (string.IsNullOrEmpty(expectedHash) || expectedHash.Length != 64 || !expectedHash.All(Uri.IsHexDigit))
            throw new InvalidOperationException("Không tìm thấy mã kiểm tra SHA-256 hợp lệ cho gói cài đặt.");

        await using var stream = File.OpenRead(filePath);
        var actualBytes = await SHA256.HashDataAsync(stream, cancellationToken);
        var actualHex = Convert.ToHexString(actualBytes);

        if (!string.Equals(actualHex, expectedHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Mã kiểm tra SHA-256 của gói cài đặt không khớp.");
    }

    public static ProcessStartInfo BuildInstallerAndRelaunchStartInfo(
        string msiFilePath,
        string? relaunchExecutablePath)
    {
        var powershellPath = Path.Combine(
            Environment.SystemDirectory,
            "WindowsPowerShell",
            "v1.0",
            "powershell.exe");

        if (!string.IsNullOrWhiteSpace(relaunchExecutablePath) && File.Exists(powershellPath))
        {
            const string script =
                "try { " +
                "$msi = Join-Path $env:SystemRoot 'System32\\msiexec.exe'; " +
                "Start-Process -FilePath $msi -ArgumentList @('/i', $env:EDUFOCUS_MSI_PATH, '/qb!', 'REBOOT=ReallySuppress') -Wait | Out-Null " +
                "} finally { " +
                "if ($env:EDUFOCUS_RELAUNCH_EXE -and (Test-Path -LiteralPath $env:EDUFOCUS_RELAUNCH_EXE)) { " +
                "Start-Process -FilePath $env:EDUFOCUS_RELAUNCH_EXE } }";

            var psInfo = new ProcessStartInfo(powershellPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            psInfo.ArgumentList.Add("-NoProfile");
            psInfo.ArgumentList.Add("-NonInteractive");
            psInfo.ArgumentList.Add("-WindowStyle");
            psInfo.ArgumentList.Add("Hidden");
            psInfo.ArgumentList.Add("-Command");
            psInfo.ArgumentList.Add(script);
            psInfo.Environment["EDUFOCUS_MSI_PATH"] = msiFilePath;
            psInfo.Environment["EDUFOCUS_RELAUNCH_EXE"] = relaunchExecutablePath;
            return psInfo;
        }

        var msiexecPath = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
        var startInfo = new ProcessStartInfo(msiexecPath)
        {
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("/i");
        startInfo.ArgumentList.Add(msiFilePath);
        startInfo.ArgumentList.Add("/qb!");
        startInfo.ArgumentList.Add("REBOOT=ReallySuppress");
        return startInfo;
    }

    private static bool LaunchMsiExec(string msiFilePath)
    {
        var relaunchExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(relaunchExe)
            || !relaunchExe.EndsWith("EduFocus.exe", StringComparison.OrdinalIgnoreCase))
        {
            relaunchExe = Path.Combine(AppContext.BaseDirectory, "EduFocus.exe");
            if (!File.Exists(relaunchExe))
            {
                relaunchExe = null;
            }
        }

        var startInfo = BuildInstallerAndRelaunchStartInfo(msiFilePath, relaunchExe);
        using var process = Process.Start(startInfo);
        return process is not null && (!process.HasExited || process.ExitCode == 0);
    }

    /// <summary>
    /// Removes stale <c>EduFocus-update-*</c> staging directories left behind after
    /// completed MSI upgrades once they are older than <paramref name="maxAge"/> (#166).
    /// </summary>
    public int CleanupStaleStagingDirectories(TimeSpan? maxAge = null, DateTimeOffset? nowUtc = null)
    {
        var retention = maxAge ?? DefaultStagingRetention;
        if (retention < TimeSpan.Zero)
            retention = TimeSpan.Zero;

        var cutoffUtc = (nowUtc ?? _timeProvider.GetUtcNow()).UtcDateTime - retention;
        var deleted = 0;

        try
        {
            if (!Directory.Exists(_stagingRootDirectory))
                return 0;

            foreach (var dirPath in Directory.EnumerateDirectories(_stagingRootDirectory, "EduFocus-update-*"))
            {
                try
                {
                    var dirInfo = new DirectoryInfo(dirPath);
                    if ((dirInfo.Attributes & FileAttributes.ReparsePoint) != 0)
                        continue;

                    var newestUtc = dirInfo.LastWriteTimeUtc > dirInfo.CreationTimeUtc
                        ? dirInfo.LastWriteTimeUtc
                        : dirInfo.CreationTimeUtc;

                    foreach (var file in dirInfo.EnumerateFiles("*", SearchOption.TopDirectoryOnly))
                    {
                        if (file.LastWriteTimeUtc > newestUtc)
                            newestUtc = file.LastWriteTimeUtc;
                    }

                    if (newestUtc <= cutoffUtc || ContainsOnlyAlreadyAppliedPackages(dirInfo))
                    {
                        Directory.Delete(dirPath, recursive: true);
                        deleted++;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Active msiexec lock or concurrent access; next check will retry.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        if (deleted > 0)
        {
            _logger?.Info(LogCategories.App, $"Cleaned up {deleted} stale update staging folder(s).");
        }

        return deleted;
    }

    private static bool ContainsOnlyAlreadyAppliedPackages(DirectoryInfo dirInfo)
    {
        var msiFiles = dirInfo.GetFiles("EduFocus-*.msi", SearchOption.TopDirectoryOnly);
        if (msiFiles.Length == 0)
            return false;

        var currentVersion = CurrentVersion;
        foreach (var msi in msiFiles)
        {
            var baseName = Path.GetFileNameWithoutExtension(msi.Name);
            if (!baseName.StartsWith("EduFocus-", StringComparison.OrdinalIgnoreCase))
                return false;

            var candidateVersion = baseName["EduFocus-".Length..];
            if (string.IsNullOrWhiteSpace(candidateVersion)
                || IsNewerVersion(candidateVersion, currentVersion))
            {
                return false;
            }
        }

        return true;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static async Task PrepareForRestartAsync(Func<Task>? beforeRestartAsync, Action? beforeRestart)
    {
        if (beforeRestartAsync != null)
            await beforeRestartAsync();
        beforeRestart?.Invoke();
    }

    private sealed record GitHubRelease(
        [property: JsonPropertyName("tag_name")] string TagName,
        [property: JsonPropertyName("body")] string? Body,
        [property: JsonPropertyName("draft")] bool Draft,
        [property: JsonPropertyName("prerelease")] bool Prerelease,
        [property: JsonPropertyName("assets")] GitHubAsset[]? Assets);

    private sealed record GitHubAsset(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("browser_download_url")] string BrowserDownloadUrl,
        [property: JsonPropertyName("size")] long Size);
}

/// <summary>Information about an available update.</summary>
public record ReleaseInfo(
    string Version,
    string TagName,
    string ReleaseNotes,
    string DownloadUrl,
    long SizeBytes,
    string? Sha256SumsUrl = null);
