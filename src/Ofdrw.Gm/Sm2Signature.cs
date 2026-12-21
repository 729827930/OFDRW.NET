using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace Ofdrw.Tool;

/// <summary>Bounded managed SM2 digital-signature primitive (GB/T 32918, curve sm2p256v1) with
/// SM3 (GB/T 32905). Independently implemented from the specification; no native provider.
/// This is a raw public-key signature/verification primitive over caller-supplied synthetic keys:
/// it is NOT OFD document signature verification, certificate-chain/trust validation, ASN.1/SES
/// container parsing, SM2 encryption (C1C3C2) or key exchange. Signatures are raw 64-byte r||s
/// (32 bytes each, big-endian); public keys are 65-byte uncompressed 0x04||X||Y. Nothing here
/// reads real private keys or certificates. Curve arithmetic lives in <see cref="Sm2Curve"/>.</summary>
public static class Sm2Signature
{
    public const int FieldSize = Sm2Curve.FieldSize;
    public const int PrivateKeySize = 32;
    public const int PublicKeySize = 65;
    public const int SignatureSize = 64;

    /// <summary>GB/T 32918 default distinguisher ID "1234567812345678" (ENTL = 0x0080).</summary>
    public static ReadOnlySpan<byte> DefaultUserId => "1234567812345678"u8;

    /// <summary>Generate a synthetic key pair: random private scalar in [1, n-2] and its public point.</summary>
    public static Sm2KeyPair GenerateKeyPair()
    {
        var d = Sm2Curve.RandomScalar(Sm2Curve.N - 1);
        var priv = new byte[PrivateKeySize];
        Sm2Curve.Write32(d, priv);
        return new Sm2KeyPair(priv, DerivePublicKey(priv));
    }

    /// <summary>Derive the 65-byte uncompressed public key 0x04||X||Y from a 32-byte private scalar.</summary>
    public static byte[] DerivePublicKey(ReadOnlySpan<byte> privateKey)
    {
        var d = Sm2Curve.ParsePrivateScalar(privateKey);
        var (x, y) = Sm2Curve.ToAffine(Sm2Curve.MulConstantTime(d, Sm2Curve.G));
        var pub = new byte[PublicKeySize];
        pub[0] = 0x04;
        Sm2Curve.Write32(x, pub.AsSpan(1, FieldSize));
        Sm2Curve.Write32(y, pub.AsSpan(1 + FieldSize, FieldSize));
        return pub;
    }

    /// <summary>ZA = SM3(ENTL || ID || a || b || Gx || Gy || Px || Py), the GB/T 32918 user digest.</summary>
    public static byte[] ComputeZA(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> userId)
    {
        ValidateUserId(userId);
        var (x, y) = Sm2Curve.ParsePublicPoint(publicKey);
        return ComputeZA(x, y, userId);
    }

    /// <summary>Sign a message with a fresh random nonce k (GB/T 32918.2). Returns raw 64-byte r||s.</summary>
    public static byte[] Sign(ReadOnlySpan<byte> privateKey, ReadOnlySpan<byte> message, ReadOnlySpan<byte> userId, Sm2Limits? limits = null)
    {
        var d = Sm2Curve.ParsePrivateScalar(privateKey);
        ValidateUserId(userId);
        ValidateMessage(message, limits);
        var (x, y) = Sm2Curve.ToAffine(Sm2Curve.MulConstantTime(d, Sm2Curve.G));
        var e = HashToScalar(ComputeZA(x, y, userId), message);
        while (true)
        {
            var k = Sm2Curve.RandomScalar(Sm2Curve.N);
            if (TrySign(d, e, k, out var r, out var s)) return Pack(r, s);
        }
    }

    /// <summary>Sign with a caller-fixed nonce k. For standard known-answer tests ONLY: a fixed or
    /// reused k leaks the private key, so never use this with real keys. Returns raw 64-byte r||s.</summary>
    public static byte[] SignWithFixedK(ReadOnlySpan<byte> privateKey, ReadOnlySpan<byte> message, ReadOnlySpan<byte> userId, ReadOnlySpan<byte> k, Sm2Limits? limits = null)
    {
        var d = Sm2Curve.ParsePrivateScalar(privateKey);
        ValidateUserId(userId);
        ValidateMessage(message, limits);
        var kk = Sm2Curve.ParseNonce(k);
        var (x, y) = Sm2Curve.ToAffine(Sm2Curve.MulConstantTime(d, Sm2Curve.G));
        var e = HashToScalar(ComputeZA(x, y, userId), message);
        if (!TrySign(d, e, kk, out var r, out var s))
            throw new InvalidDataException("SM2 fixed k yields a degenerate signature (r=0, r+k=n or s=0); choose another k.");
        return Pack(r, s);
    }

    /// <summary>Verify a raw 64-byte r||s signature (GB/T 32918.2). Returns false for an invalid
    /// signature; throws only on malformed key/ID/signature-length or budget violations.</summary>
    public static bool Verify(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> message, ReadOnlySpan<byte> signature, ReadOnlySpan<byte> userId, Sm2Limits? limits = null)
    {
        ValidateUserId(userId);
        ValidateMessage(message, limits);
        if (signature.Length != SignatureSize) throw new ArgumentException("SM2 signature must be 64 bytes (r||s).", nameof(signature));
        var (px, py) = Sm2Curve.ParsePublicPoint(publicKey);
        var r = new BigInteger(signature[..FieldSize], isUnsigned: true, isBigEndian: true);
        var s = new BigInteger(signature[FieldSize..], isUnsigned: true, isBigEndian: true);
        if (r < 1 || r >= Sm2Curve.N || s < 1 || s >= Sm2Curve.N) return false;
        var t = Sm2Curve.Mod(r + s, Sm2Curve.N);
        if (t.IsZero) return false;
        var e = HashToScalar(ComputeZA(px, py, userId), message);
        var point = Sm2Curve.Add(Sm2Curve.Mul(s, Sm2Curve.G), Sm2Curve.Mul(t, new Sm2Curve.Jac(px, py, BigInteger.One)));
        if (point.IsInfinity) return false;
        var (x1, _) = Sm2Curve.ToAffine(point);
        return Sm2Curve.Mod(e + x1, Sm2Curve.N) == r;
    }

    private static bool TrySign(BigInteger d, BigInteger e, BigInteger k, out BigInteger r, out BigInteger s)
    {
        r = s = BigInteger.Zero;
        var (x1, _) = Sm2Curve.ToAffine(Sm2Curve.MulConstantTime(k, Sm2Curve.G));
        var rr = Sm2Curve.Mod(e + x1, Sm2Curve.N);
        if (rr.IsZero || Sm2Curve.Mod(rr + k, Sm2Curve.N).IsZero) return false;
        var ss = Sm2Curve.Mod(BigInteger.ModPow(1 + d, Sm2Curve.N - 2, Sm2Curve.N) * (k - rr * d), Sm2Curve.N);
        if (ss.IsZero) return false;
        r = rr; s = ss;
        return true;
    }

    private static byte[] ComputeZA(BigInteger px, BigInteger py, ReadOnlySpan<byte> userId)
    {
        var data = new byte[2 + userId.Length + 6 * FieldSize];
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(0, 2), (ushort)(userId.Length * 8));
        userId.CopyTo(data.AsSpan(2));
        var off = 2 + userId.Length;
        Sm2Curve.Write32(Sm2Curve.A, data.AsSpan(off, FieldSize)); off += FieldSize;
        Sm2Curve.Write32(Sm2Curve.B, data.AsSpan(off, FieldSize)); off += FieldSize;
        Sm2Curve.Write32(Sm2Curve.GX, data.AsSpan(off, FieldSize)); off += FieldSize;
        Sm2Curve.Write32(Sm2Curve.GY, data.AsSpan(off, FieldSize)); off += FieldSize;
        Sm2Curve.Write32(px, data.AsSpan(off, FieldSize)); off += FieldSize;
        Sm2Curve.Write32(py, data.AsSpan(off, FieldSize));
        return Sm3ReferenceDigest.HashData(data);
    }

    private static BigInteger HashToScalar(byte[] za, ReadOnlySpan<byte> message)
    {
        var data = new byte[za.Length + message.Length];
        try
        {
            za.CopyTo(data, 0);
            message.CopyTo(data.AsSpan(za.Length));
            return new BigInteger(Sm3ReferenceDigest.HashData(data), isUnsigned: true, isBigEndian: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(data);
        }
    }

    private static void ValidateUserId(ReadOnlySpan<byte> userId)
    {
        if (userId.Length > 8191) throw new ArgumentException("SM2 user ID must be <= 8191 bytes (ENTL is 16-bit).", nameof(userId));
    }

    private static void ValidateMessage(ReadOnlySpan<byte> message, Sm2Limits? limits)
    {
        var max = (limits ?? new Sm2Limits()).MaxMessageBytes;
        if (max is < 1 or > 64 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "SM2 message budget must be 1..64MiB.");
        if (message.Length > max) throw new InvalidDataException("SM2 message budget exceeded.");
    }

    private static byte[] Pack(BigInteger r, BigInteger s)
    {
        var sig = new byte[SignatureSize];
        Sm2Curve.Write32(r, sig.AsSpan(0, FieldSize));
        Sm2Curve.Write32(s, sig.AsSpan(FieldSize, FieldSize));
        return sig;
    }
}

/// <summary>A synthetic SM2 key pair: 32-byte private scalar and 65-byte uncompressed public key.</summary>
public readonly record struct Sm2KeyPair(byte[] PrivateKey, byte[] PublicKey);

/// <summary>Resource budget for SM2 signing/verification. <see cref="MaxMessageBytes"/> caps the
/// message length (1..64MiB); the default is 1MiB.</summary>
public sealed record Sm2Limits(long MaxMessageBytes = 1024 * 1024);