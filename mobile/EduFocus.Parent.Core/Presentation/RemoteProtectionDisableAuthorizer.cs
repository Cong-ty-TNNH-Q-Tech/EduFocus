namespace EduFocus.Parent.Core.Presentation;

/// <summary>
/// Outcome of an OS-level biometric or device lock-screen credential prompt (#168).
/// </summary>
public enum SystemAuthPromptOutcome
{
    Authorized,
    UserCancelled,
    NoDeviceCredential,
    Lockout,
    PromptUnsupported,
    PromptError,
}

/// <summary>
/// Pure, platform-agnostic fail-closed coordinator for remote protection disable (#168, ADR-22, UC20).
/// Guarantees that disabling protection NEVER falls back to a typed confirmation bypass when
/// biometrics or a secure lock screen are missing, cancelled, locked out, or unavailable.
/// </summary>
public static class RemoteProtectionDisableAuthorizer
{
    // Standard AndroidX BiometricPrompt error constants (androidx.biometric.BiometricPrompt)
    public const int BiometricErrorHwUnavailable = 1;
    public const int BiometricErrorUnableToProcess = 2;
    public const int BiometricErrorTimeout = 3;
    public const int BiometricErrorNoSpace = 4;
    public const int BiometricErrorCanceled = 5;
    public const int BiometricErrorLockout = 7;
    public const int BiometricErrorVendor = 8;
    public const int BiometricErrorLockoutPermanent = 9;
    public const int BiometricErrorUserCanceled = 10;
    public const int BiometricErrorNoBiometrics = 11;
    public const int BiometricErrorHwNotPresent = 12;
    public const int BiometricErrorNegativeButton = 13;
    public const int BiometricErrorNoDeviceCredential = 14;

    public const string ConsequenceTitle = "Tắt bảo vệ từ xa?";
    public const string NoScreenLockTitle = "Chưa thiết lập khóa màn hình";
    public const string NoScreenLockMessage =
        "Để bảo đảm chỉ phụ huynh mới có thể tắt bảo vệ từ xa, vui lòng bật khóa màn hình " +
        "(mã PIN, mẫu hình, mật khẩu, vân tay hoặc khuôn mặt) trong Cài đặt Android rồi thử lại.";

    public const string LockoutTitle = "Tạm khóa xác thực sinh trắc học";
    public const string LockoutMessage =
        "Thiết bị đã tạm khóa sinh trắc học do nhập sai nhiều lần. Vui lòng mở khóa lại điện thoại bằng mã khóa màn hình rồi thử lại.";

    public const string PromptErrorTitle = "Không thể xác thực phụ huynh";
    public const string PromptErrorMessage =
        "Không thể hoàn tất xác thực hệ thống trên thiết bị lúc này. Chế độ bảo vệ vẫn được giữ nguyên để an toàn.";

    public static string BuildConsequenceMessage(string desktopName) =>
        $"Tắt bảo vệ trên \"{desktopName}\" sẽ dừng chặn trang web/ứng dụng gây xao nhãng và tạm dừng khung lịch học hiện tại (nếu đang trong giờ học). " +
        "Học sinh cũng sẽ thấy thông báo phụ huynh đã tắt bảo vệ từ xa.\n\n" +
        "Tiếp tục để xác thực danh tính phụ huynh bằng sinh trắc học hoặc khóa màn hình.";

    public static SystemAuthPromptOutcome ClassifyAndroidBiometricError(int errorCode, bool isDeviceSecure) =>
        errorCode switch
        {
            BiometricErrorUserCanceled or BiometricErrorNegativeButton or BiometricErrorCanceled =>
                SystemAuthPromptOutcome.UserCancelled,
            BiometricErrorNoDeviceCredential =>
                SystemAuthPromptOutcome.NoDeviceCredential,
            BiometricErrorNoBiometrics when !isDeviceSecure =>
                SystemAuthPromptOutcome.NoDeviceCredential,
            BiometricErrorNoBiometrics or BiometricErrorHwNotPresent =>
                SystemAuthPromptOutcome.PromptUnsupported,
            BiometricErrorLockout or BiometricErrorLockoutPermanent =>
                SystemAuthPromptOutcome.Lockout,
            _ =>
                SystemAuthPromptOutcome.PromptError,
        };

    public static async Task<bool> AuthorizeAsync(
        string desktopName,
        Func<string, string, Task<bool>> confirmConsequencesAsync,
        Func<bool> isDeviceSecure,
        Func<CancellationToken, Task<SystemAuthPromptOutcome>> runPrimarySystemPromptAsync,
        Func<CancellationToken, Task<SystemAuthPromptOutcome>>? runFallbackDeviceCredentialPromptAsync,
        Func<string, string, Task> showBlockingAlertAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(confirmConsequencesAsync);
        ArgumentNullException.ThrowIfNull(isDeviceSecure);
        ArgumentNullException.ThrowIfNull(runPrimarySystemPromptAsync);
        ArgumentNullException.ThrowIfNull(showBlockingAlertAsync);

        if (cancellationToken.IsCancellationRequested)
            return false;

        var proceed = await confirmConsequencesAsync(
            ConsequenceTitle,
            BuildConsequenceMessage(desktopName));
        if (!proceed || cancellationToken.IsCancellationRequested)
            return false;

        if (!isDeviceSecure())
        {
            await showBlockingAlertAsync(NoScreenLockTitle, NoScreenLockMessage);
            return false;
        }

        var outcome = await runPrimarySystemPromptAsync(cancellationToken);
        if (outcome == SystemAuthPromptOutcome.PromptUnsupported
            && runFallbackDeviceCredentialPromptAsync is not null
            && !cancellationToken.IsCancellationRequested)
        {
            outcome = await runFallbackDeviceCredentialPromptAsync(cancellationToken);
        }

        if (cancellationToken.IsCancellationRequested)
            return false;

        switch (outcome)
        {
            case SystemAuthPromptOutcome.Authorized:
                return true;

            case SystemAuthPromptOutcome.UserCancelled:
                return false;

            case SystemAuthPromptOutcome.NoDeviceCredential:
                await showBlockingAlertAsync(NoScreenLockTitle, NoScreenLockMessage);
                return false;

            case SystemAuthPromptOutcome.Lockout:
                await showBlockingAlertAsync(LockoutTitle, LockoutMessage);
                return false;

            default:
                await showBlockingAlertAsync(PromptErrorTitle, PromptErrorMessage);
                return false;
        }
    }
}
