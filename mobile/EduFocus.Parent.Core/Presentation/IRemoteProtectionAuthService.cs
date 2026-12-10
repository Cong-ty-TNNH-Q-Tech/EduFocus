namespace EduFocus.Parent.Core.Presentation;

/// <summary>
/// Confirms parent intent before sending a remote protection command (#149).
/// Enabling protection asks for a short confirmation; disabling protection
/// explains the consequences and requires OS biometric / device-credential
/// authentication (or typing <see cref="DisableTypedConfirmation"/> when no
/// device lock / biometric is enrolled).
/// </summary>
public interface IRemoteProtectionAuthService
{
    public const string DisableTypedConfirmation = "TẮT";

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
