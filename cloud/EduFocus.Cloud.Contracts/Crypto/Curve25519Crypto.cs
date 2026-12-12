using System.Numerics;
using System.Security.Cryptography;

namespace EduFocus.Cloud.Contracts.Crypto;

/// <summary>
/// Self-contained, cross-platform RFC 8032 (Ed25519) digital signatures and
/// RFC 7748 (X25519) Diffie-Hellman key agreement over Curve25519 (p = 2^255 - 19).
/// Keeps EduFocus.Cloud.Contracts dependency-free across Cloud (Linux), Desktop
/// (Windows Service + WPF), and Mobile (Android / iOS).
/// </summary>
public static class Curve25519Crypto
{
    public const int KeySizeBytes = 32;
    public const int SignatureSizeBytes = 64;

    private static readonly BigInteger P = (BigInteger.One << 255) - 19;
    private static readonly BigInteger L =
        (BigInteger.One << 252) + BigInteger.Parse("27742317777372353535851937790883648493");
    private static readonly BigInteger A24 = new(121665);
    private static readonly BigInteger PMinus2 = P - 2;
    private static readonly BigInteger PPlus3Div8 = (P + 3) >> 3;
    private static readonly BigInteger SqrtM1 = BigInteger.ModPow(new BigInteger(2), (P - 1) >> 2, P);
    private static readonly BigInteger D = Mod(-new BigInteger(121665) * ModInverse(new BigInteger(121666)));
    private static readonly BigInteger TwoD = Mod(D << 1);

    private static readonly EdwardsPoint BasePoint = CreateBasePoint();

    // =========================================================================
    // RFC 8032 — Ed25519 Digital Signatures
    // =========================================================================

    public static (byte[] PrivateKeySeed, byte[] PublicKey) GenerateEd25519KeyPair()
    {
        var seed = RandomNumberGenerator.GetBytes(KeySizeBytes);
        var pub = GetEd25519PublicKey(seed);
        return (seed, pub);
    }

    public static byte[] GetEd25519PublicKey(ReadOnlySpan<byte> privateKeySeed)
    {
        if (privateKeySeed.Length != KeySizeBytes)
        {
            throw new ArgumentException("Ed25519 private key seed must be 32 bytes.", nameof(privateKeySeed));
        }

        Span<byte> hash = stackalloc byte[64];
        SHA512.HashData(privateKeySeed, hash);
        try
        {
            var s = ClampAndLoadScalar(hash[..32]);
            var a = ScalarMultiply(BasePoint, s);
            return EncodePoint(a);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(hash);
        }
    }

    public static byte[] SignEd25519(ReadOnlySpan<byte> privateKeySeed, ReadOnlySpan<byte> message)
    {
        if (privateKeySeed.Length != KeySizeBytes)
        {
            throw new ArgumentException("Ed25519 private key seed must be 32 bytes.", nameof(privateKeySeed));
        }

        Span<byte> hash = stackalloc byte[64];
        SHA512.HashData(privateKeySeed, hash);
        try
        {
            var s = ClampAndLoadScalar(hash[..32]);
            var aBytes = EncodePoint(ScalarMultiply(BasePoint, s));

            byte[] rDigest;
            using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512))
            {
                sha.AppendData(hash[32..64]);
                sha.AppendData(message);
                rDigest = sha.GetHashAndReset();
            }

            BigInteger r;
            try
            {
                r = LoadUnsignedLittleEndian(rDigest) % L;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(rDigest);
            }

            var rBytes = EncodePoint(ScalarMultiply(BasePoint, r));

            byte[] kDigest;
            using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512))
            {
                sha.AppendData(rBytes);
                sha.AppendData(aBytes);
                sha.AppendData(message);
                kDigest = sha.GetHashAndReset();
            }

            var k = LoadUnsignedLittleEndian(kDigest) % L;
            var sScalar = (r + (k * s)) % L;

            var signature = new byte[SignatureSizeBytes];
            Buffer.BlockCopy(rBytes, 0, signature, 0, 32);
            StoreUnsignedLittleEndian32(sScalar, signature.AsSpan(32, 32));
            return signature;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(hash);
        }
    }

    public static bool VerifyEd25519(
        ReadOnlySpan<byte> publicKey,
        ReadOnlySpan<byte> message,
        ReadOnlySpan<byte> signature)
    {
        if (publicKey.Length != KeySizeBytes || signature.Length != SignatureSizeBytes)
        {
            return false;
        }

        var sScalar = LoadUnsignedLittleEndian(signature[32..64]);
        if (sScalar >= L)
        {
            return false;
        }

        if (!TryDecodePoint(publicKey, out var aPoint) || !TryDecodePoint(signature[..32], out var rPoint))
        {
            return false;
        }

        byte[] kDigest;
        using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512))
        {
            sha.AppendData(signature[..32]);
            sha.AppendData(publicKey);
            sha.AppendData(message);
            kDigest = sha.GetHashAndReset();
        }

        var k = LoadUnsignedLittleEndian(kDigest) % L;

        // Cofactorless check [S]B == R + [k]A (and canonical encoding prevents malleability);
        // multiply both sides by 8 per RFC 8032 §5.1.7 to reject small-order torsion differences.
        var lhs = DoublePoint(DoublePoint(DoublePoint(ScalarMultiply(BasePoint, sScalar))));
        var rhsRaw = AddPoints(rPoint, ScalarMultiply(aPoint, k));
        var rhs = DoublePoint(DoublePoint(DoublePoint(rhsRaw)));

        var lhsEncoded = EncodePoint(lhs);
        var rhsEncoded = EncodePoint(rhs);
        return CryptographicOperations.FixedTimeEquals(lhsEncoded, rhsEncoded);
    }

    // =========================================================================
    // RFC 7748 — X25519 Elliptic Curve Diffie-Hellman
    // =========================================================================

    public static (byte[] PrivateKey, byte[] PublicKey) GenerateX25519KeyPair()
    {
        var priv = RandomNumberGenerator.GetBytes(KeySizeBytes);
        ClampX25519ScalarInPlace(priv);
        var pub = GetX25519PublicKey(priv);
        return (priv, pub);
    }

    public static byte[] GetX25519PublicKey(ReadOnlySpan<byte> privateKey)
    {
        if (privateKey.Length != KeySizeBytes)
        {
            throw new ArgumentException("X25519 private key must be 32 bytes.", nameof(privateKey));
        }

        Span<byte> baseU = stackalloc byte[KeySizeBytes];
        baseU[0] = 9;
        return X25519Ladder(privateKey, baseU, rejectLowOrder: false);
    }

    public static byte[] ComputeX25519SharedSecret(
        ReadOnlySpan<byte> privateKey,
        ReadOnlySpan<byte> peerPublicKey)
    {
        if (privateKey.Length != KeySizeBytes)
        {
            throw new ArgumentException("X25519 private key must be 32 bytes.", nameof(privateKey));
        }

        if (peerPublicKey.Length != KeySizeBytes)
        {
            throw new ArgumentException("X25519 public key must be 32 bytes.", nameof(peerPublicKey));
        }

        return X25519Ladder(privateKey, peerPublicKey, rejectLowOrder: true);
    }

    /// <summary>
    /// Verifies that <paramref name="publicKey"/> is 32 bytes and is NOT a low-order
    /// torsion point on Curve25519 or its quadratic twist (RFC 7748 §6.1).
    /// Multiplying by the fixed clamped cofactor-multiple scalar <c>2^254 + 8 = 8 * (2^251 + 1)</c>
    /// (where <c>1 &lt; 2^251 + 1 &lt; L, L'</c>) yields <c>0</c> if and only if <c>[8]P == O</c>.
    /// </summary>
    public static bool IsValidX25519PublicKey(ReadOnlySpan<byte> publicKey)
    {
        if (publicKey.Length != KeySizeBytes)
        {
            return false;
        }

        Span<byte> validationScalar = stackalloc byte[KeySizeBytes];
        validationScalar[0] = 8;
        validationScalar[31] = 64;

        var probe = X25519Ladder(validationScalar, publicKey, rejectLowOrder: false);
        try
        {
            Span<byte> zeros = stackalloc byte[KeySizeBytes];
            return !CryptographicOperations.FixedTimeEquals(probe, zeros);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(probe);
        }
    }

    private static byte[] X25519Ladder(
        ReadOnlySpan<byte> scalarBytes,
        ReadOnlySpan<byte> uBytes,
        bool rejectLowOrder)
    {
        Span<byte> kBytes = stackalloc byte[KeySizeBytes];
        scalarBytes.CopyTo(kBytes);
        ClampX25519ScalarInPlace(kBytes);

        Span<byte> uMasked = stackalloc byte[KeySizeBytes];
        uBytes.CopyTo(uMasked);
        uMasked[31] &= 0x7F; // RFC 7748 §5: mask most significant bit of final byte.

        try
        {
            var k = LoadUnsignedLittleEndian(kBytes);
            var x1 = Mod(LoadUnsignedLittleEndian(uMasked));
            var x2 = BigInteger.One;
            var z2 = BigInteger.Zero;
            var x3 = x1;
            var z3 = BigInteger.One;
            var swap = 0;

            for (var t = 254; t >= 0; t--)
            {
                var kt = (int)((k >> t) & BigInteger.One);
                swap ^= kt;
                ConditionalSwap(swap != 0, ref x2, ref x3);
                ConditionalSwap(swap != 0, ref z2, ref z3);
                swap = kt;

                var a = Mod(x2 + z2);
                var aa = Mod(a * a);
                var b = Mod(x2 - z2);
                var bb = Mod(b * b);
                var e = Mod(aa - bb);
                var c = Mod(x3 + z3);
                var d = Mod(x3 - z3);
                var da = Mod(d * a);
                var cb = Mod(c * b);
                var sum = Mod(da + cb);
                var diff = Mod(da - cb);
                x3 = Mod(sum * sum);
                z3 = Mod(x1 * Mod(diff * diff));
                x2 = Mod(aa * bb);
                z2 = Mod(e * Mod(aa + Mod(A24 * e)));
            }

            ConditionalSwap(swap != 0, ref x2, ref x3);
            ConditionalSwap(swap != 0, ref z2, ref z3);

            var shared = Mod(x2 * ModInverse(z2));
            var result = new byte[KeySizeBytes];
            StoreUnsignedLittleEndian32(shared, result);

            if (rejectLowOrder)
            {
                Span<byte> zeros = stackalloc byte[KeySizeBytes];
                if (CryptographicOperations.FixedTimeEquals(result, zeros))
                {
                    CryptographicOperations.ZeroMemory(result);
                    throw new CryptographicException("Peer X25519 public key produced an all-zero low-order shared secret.");
                }
            }

            return result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kBytes);
        }
    }

    private static void ClampX25519ScalarInPlace(Span<byte> scalar)
    {
        scalar[0] &= 248;
        scalar[31] &= 127;
        scalar[31] |= 64;
    }

    private static BigInteger ClampAndLoadScalar(ReadOnlySpan<byte> firstHalfHash)
    {
        Span<byte> clamped = stackalloc byte[32];
        firstHalfHash.CopyTo(clamped);
        ClampX25519ScalarInPlace(clamped);
        try
        {
            return LoadUnsignedLittleEndian(clamped);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clamped);
        }
    }

    private static void ConditionalSwap(bool swap, ref BigInteger a, ref BigInteger b)
    {
        if (swap)
        {
            (a, b) = (b, a);
        }
    }

    // =========================================================================
    // Twisted Edwards Extended Coordinates (X : Y : Z : T) where x=X/Z, y=Y/Z, x*y=T/Z
    // =========================================================================

    private readonly record struct EdwardsPoint(BigInteger X, BigInteger Y, BigInteger Z, BigInteger T)
    {
        public static EdwardsPoint Neutral => new(BigInteger.Zero, BigInteger.One, BigInteger.One, BigInteger.Zero);
    }

    private static EdwardsPoint CreateBasePoint()
    {
        // RFC 8032 §5.1: B_y = 4/5 mod p, B_x > 0 (even)
        var by = Mod(new BigInteger(4) * ModInverse(new BigInteger(5)));
        if (!TryRecoverX(by, signBit: 0, out var bx))
        {
            throw new InvalidOperationException("Failed to initialize Ed25519 base point.");
        }

        return new EdwardsPoint(bx, by, BigInteger.One, Mod(bx * by));
    }

    private static EdwardsPoint AddPoints(EdwardsPoint p1, EdwardsPoint p2)
    {
        var a = Mod(Mod(p1.Y - p1.X) * Mod(p2.Y - p2.X));
        var b = Mod(Mod(p1.Y + p1.X) * Mod(p2.Y + p2.X));
        var c = Mod(p1.T * Mod(TwoD * p2.T));
        var d = Mod((p1.Z * p2.Z) << 1);
        var e = Mod(b - a);
        var f = Mod(d - c);
        var g = Mod(d + c);
        var h = Mod(b + a);
        return new EdwardsPoint(
            Mod(e * f),
            Mod(g * h),
            Mod(f * g),
            Mod(e * h));
    }

    private static EdwardsPoint DoublePoint(EdwardsPoint p)
    {
        var a = Mod(p.X * p.X);
        var b = Mod(p.Y * p.Y);
        var c = Mod(Mod(p.Z * p.Z) << 1);
        var h = Mod(a + b);
        var xPlusY = Mod(p.X + p.Y);
        var e = Mod(h - Mod(xPlusY * xPlusY));
        var g = Mod(a - b);
        var f = Mod(c + g);
        return new EdwardsPoint(
            Mod(e * f),
            Mod(g * h),
            Mod(f * g),
            Mod(e * h));
    }

    private static EdwardsPoint ScalarMultiply(EdwardsPoint point, BigInteger scalar)
    {
        var result = EdwardsPoint.Neutral;
        var addend = point;
        var k = scalar;
        while (k > BigInteger.Zero)
        {
            if (!k.IsEven)
            {
                result = AddPoints(result, addend);
            }

            addend = DoublePoint(addend);
            k >>= 1;
        }

        return result;
    }

    private static byte[] EncodePoint(EdwardsPoint point)
    {
        var zInv = ModInverse(point.Z);
        var x = Mod(point.X * zInv);
        var y = Mod(point.Y * zInv);

        var encoded = new byte[32];
        StoreUnsignedLittleEndian32(y, encoded);
        if (!x.IsEven)
        {
            encoded[31] |= 0x80;
        }

        return encoded;
    }

    private static bool TryDecodePoint(ReadOnlySpan<byte> encoded, out EdwardsPoint point)
    {
        point = EdwardsPoint.Neutral;
        if (encoded.Length != 32)
        {
            return false;
        }

        var signBit = (encoded[31] >> 7) & 1;
        Span<byte> yBytes = stackalloc byte[32];
        encoded.CopyTo(yBytes);
        yBytes[31] &= 0x7F;

        var y = LoadUnsignedLittleEndian(yBytes);
        if (y >= P)
        {
            return false;
        }

        if (!TryRecoverX(y, signBit, out var x))
        {
            return false;
        }

        point = new EdwardsPoint(x, y, BigInteger.One, Mod(x * y));
        return true;
    }

    private static bool TryRecoverX(BigInteger y, int signBit, out BigInteger x)
    {
        x = BigInteger.Zero;
        var y2 = Mod(y * y);
        var u = Mod(y2 - BigInteger.One);
        var v = Mod(Mod(D * y2) + BigInteger.One);
        var x2 = Mod(u * ModInverse(v));

        if (x2.IsZero)
        {
            if (signBit != 0)
            {
                return false;
            }

            x = BigInteger.Zero;
            return true;
        }

        var candidate = BigInteger.ModPow(x2, PPlus3Div8, P);
        if (Mod(candidate * candidate) != x2)
        {
            candidate = Mod(candidate * SqrtM1);
        }

        if (Mod(candidate * candidate) != x2)
        {
            return false;
        }

        var candidateBit = candidate.IsEven ? 0 : 1;
        if (candidateBit != signBit)
        {
            candidate = P - candidate;
        }

        x = candidate;
        return true;
    }

    private static BigInteger Mod(BigInteger value)
    {
        var rem = value % P;
        return rem.Sign < 0 ? rem + P : rem;
    }

    private static BigInteger ModInverse(BigInteger value) =>
        BigInteger.ModPow(Mod(value), PMinus2, P);

    private static BigInteger LoadUnsignedLittleEndian(ReadOnlySpan<byte> bytes) =>
        new(bytes, isUnsigned: true, isBigEndian: false);

    private static void StoreUnsignedLittleEndian32(BigInteger value, Span<byte> destination)
    {
        destination.Clear();
        if (value.IsZero)
        {
            return;
        }

        if (!value.TryWriteBytes(destination, out _, isUnsigned: true, isBigEndian: false))
        {
            throw new CryptographicException("Field element exceeded 32 bytes.");
        }
    }
}
