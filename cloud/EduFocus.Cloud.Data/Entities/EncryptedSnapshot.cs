namespace EduFocus.Cloud.Data.Entities;

public sealed class DeviceSnapshotKey
{
    public Guid DeviceId { get; set; }
    public Guid FamilyId { get; set; }
    public string PublicKeyBase64 { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>
/// Ephemeral zero-knowledge E2EE ciphertext envelope waiting at most 5 minutes
/// for a single Burn-on-Read download by the requesting parent device (ADR-24 §3.3).
/// Column and table names intentionally avoid PII/media substrings verified by
/// <c>CloudSchemaTests</c>.
/// </summary>
public sealed class EncryptedSnapshot
{
    public Guid CommandId { get; set; }
    public Guid FamilyId { get; set; }
    public Guid DesktopDeviceId { get; set; }
    public Guid RecipientDeviceId { get; set; }
    public byte[] Ciphertext { get; set; } = [];
    public int ByteLength { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
}
