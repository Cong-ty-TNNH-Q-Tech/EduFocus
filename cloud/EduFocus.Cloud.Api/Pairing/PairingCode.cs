using System.Security.Cryptography;
using System.Text;
using EduFocus.Cloud.Api.Options;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Api.Pairing;

public static class PairingCode
{
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    public const int Length = 8;
    public const int MaxLength = 12;

    public static string Create()
    {
        Span<char> chars = stackalloc char[Length];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return new string(chars);
    }

    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var builder = new StringBuilder(MaxLength);
        foreach (var character in value.Trim().ToUpperInvariant())
        {
            if (character is ' ' or '-')
            {
                continue;
            }

            var candidate = character switch
            {
                'I' or 'L' => '1',
                'O' => '0',
                _ => character,
            };

            if (!Alphabet.Contains(candidate))
            {
                return false;
            }

            builder.Append(candidate);
            if (builder.Length > MaxLength)
            {
                return false;
            }
        }

        if (builder.Length < Length || builder.Length > MaxLength)
        {
            return false;
        }

        normalized = builder.ToString();
        return true;
    }

    /// <summary>
    /// Legacy unsalted SHA-256 digest retained strictly for constant-time fallback
    /// when claiming pre-upgrade in-flight (&lt;10 minute) pairing sessions (#178).
    /// New sessions use <see cref="PairingCodeHasher.Hash"/> (HMAC-SHA256).
    /// </summary>
    public static string Hash(string normalizedCode) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedCode)));
}

/// <summary>
/// Keyed HMAC-SHA256 pairing code hasher (#178). Protects 8-character pairing codes
/// against offline dictionary / rainbow-table attacks if a database snapshot or WAL
/// file is ever leaked, while remaining a deterministic 64-char hex digest so manual
/// code entry (<c>SessionId == null</c>) still resolves in O(1) via SQLite index.
/// </summary>
public sealed class PairingCodeHasher
{
    private const string DomainPrefix = "edufocus-pairing-v1:";
    private readonly byte[] _hmacKey;

    public PairingCodeHasher(IOptions<CloudApiOptions> options)
        : this(options, sqliteConnectionString: null)
    {
    }

    public PairingCodeHasher(IOptions<CloudApiOptions> options, string? sqliteConnectionString)
    {
        var configured = options.Value.PairingCodeHmacKey?.Trim();
        if (!string.IsNullOrEmpty(configured))
        {
            _hmacKey = SHA256.HashData(Encoding.UTF8.GetBytes(configured));
            return;
        }

        if (TryResolveDurableKeyFilePath(sqliteConnectionString, out var keyFilePath))
        {
            _hmacKey = LoadOrCreateDurableKey(keyFilePath);
            return;
        }

        _hmacKey = RandomNumberGenerator.GetBytes(32);
    }

    private static bool TryResolveDurableKeyFilePath(string? sqliteConnectionString, out string keyFilePath)
    {
        keyFilePath = string.Empty;
        if (string.IsNullOrWhiteSpace(sqliteConnectionString))
        {
            return false;
        }

        try
        {
            var builder = new SqliteConnectionStringBuilder(sqliteConnectionString);
            var dataSource = builder.DataSource?.Trim();
            if (builder.Mode == SqliteOpenMode.Memory
                || string.IsNullOrWhiteSpace(dataSource)
                || string.Equals(dataSource, ":memory:", StringComparison.OrdinalIgnoreCase)
                || dataSource.StartsWith("file::memory:", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            keyFilePath = Path.GetFullPath(dataSource) + ".hmac.key";
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static byte[] LoadOrCreateDurableKey(string keyFilePath)
    {
        try
        {
            if (File.Exists(keyFilePath))
            {
                var existing = File.ReadAllBytes(keyFilePath);
                if (existing.Length == 32)
                {
                    return existing;
                }
            }

            var directory = Path.GetDirectoryName(keyFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var generated = RandomNumberGenerator.GetBytes(32);
            var tempPath = $"{keyFilePath}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllBytes(tempPath, generated);
                File.Move(tempPath, keyFilePath, overwrite: false);
                return generated;
            }
            catch (IOException)
            {
                TryDeleteQuietly(tempPath);
                if (File.Exists(keyFilePath))
                {
                    var winner = File.ReadAllBytes(keyFilePath);
                    if (winner.Length == 32)
                    {
                        return winner;
                    }
                }

                return generated;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return RandomNumberGenerator.GetBytes(32);
        }
    }

    private static void TryDeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    public string Hash(string normalizedCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedCode);
        var payload = Encoding.UTF8.GetBytes(DomainPrefix + normalizedCode);
        return Convert.ToHexStringLower(HMACSHA256.HashData(_hmacKey, payload));
    }

    public bool VerifyConstantTime(string storedCodeHash, string normalizedCode)
    {
        if (string.IsNullOrEmpty(storedCodeHash) || storedCodeHash.Length != 64)
        {
            return false;
        }

        var storedBytes = Encoding.ASCII.GetBytes(storedCodeHash);
        var keyedBytes = Encoding.ASCII.GetBytes(Hash(normalizedCode));
        var legacyBytes = Encoding.ASCII.GetBytes(PairingCode.Hash(normalizedCode));

        // Evaluate both branches unconditionally without short-circuiting.
        var keyedMatch = CryptographicOperations.FixedTimeEquals(storedBytes, keyedBytes);
        var legacyMatch = CryptographicOperations.FixedTimeEquals(storedBytes, legacyBytes);
        return keyedMatch | legacyMatch;
    }
}
