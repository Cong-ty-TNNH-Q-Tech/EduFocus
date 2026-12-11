namespace EduFocus.Parent.Core.Presentation;

/// <summary>
/// Confirms parent intent before sending a remote protection command (#149, #168).
/// Enabling protection asks for a short confirmation; disabling protection
/// explains the consequences and enforces OS biometric or lock-screen device
/// credential authentication in strict fail-closed mode (ADR-22, UC20).
/// </summary>
public interface IRemoteProtectionAuthService
{
    Task<bool> ConfirmEnableAsync(
        string desktopName,
        CancellationToken cancellationToken = default);

    Task<bool> AuthorizeDisableAsync(
        string desktopName,
        CancellationToken cancellationToken = default);

    Task NotifySuccessAsync(
        string message,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
