using EduFocus.Domain.Common;

namespace EduFocus.Domain.Entities;

/// <summary>
/// Local idempotency record for cloud-dispatched remote protection commands (#148).
/// Persisted before acknowledging the result to the cloud so retries or crashes
/// between execution and acknowledgement never re-apply the same command.
/// </summary>
public sealed class CloudExecutedCommand
{
    public const int MaxKindLength = 32;
    public const int MaxStatusLength = 16;
    public const int MaxCodeLength = 64;

    private CloudExecutedCommand()
    {
        Kind = string.Empty;
        ResultStatus = string.Empty;
        ResultCode = string.Empty;
    }

    private CloudExecutedCommand(
        Guid commandId,
        string kind,
        string resultStatus,
        string resultCode,
        DateTime appliedAtUtc)
    {
        CommandId = commandId;
        Kind = kind;
        ResultStatus = resultStatus;
        ResultCode = resultCode;
        AppliedAtUtc = appliedAtUtc;
    }

    public Guid CommandId { get; private set; }

    public string Kind { get; private set; }

    public string ResultStatus { get; private set; }

    public string ResultCode { get; private set; }

    public DateTime AppliedAtUtc { get; private set; }

    public static CloudExecutedCommand Create(
        Guid commandId,
        string kind,
        string resultStatus,
        string resultCode,
        DateTime appliedAtUtc)
    {
        if (commandId == Guid.Empty)
            throw new ArgumentException("CommandId cannot be empty.", nameof(commandId));
        if (string.IsNullOrWhiteSpace(kind) || kind.Trim().Length > MaxKindLength)
            throw new ArgumentException("Command kind is invalid.", nameof(kind));
        if (string.IsNullOrWhiteSpace(resultStatus) || resultStatus.Trim().Length > MaxStatusLength)
            throw new ArgumentException("Result status is invalid.", nameof(resultStatus));
        if (string.IsNullOrWhiteSpace(resultCode) || resultCode.Trim().Length > MaxCodeLength)
            throw new ArgumentException("Result code is invalid.", nameof(resultCode));

        Guard.Utc(appliedAtUtc, nameof(appliedAtUtc));

        return new CloudExecutedCommand(
            commandId,
            kind.Trim(),
            resultStatus.Trim(),
            resultCode.Trim(),
            appliedAtUtc);
    }
}
