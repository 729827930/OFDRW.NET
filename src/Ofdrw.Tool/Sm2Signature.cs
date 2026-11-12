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
/// reads real private keys or certificates.</summary>
public static class Sm2Signature
{
    public const int FieldSize = 32;
    public const int PrivateKeySize = 32;
    public const int PublicKeySize = 65;
    public const int SignatureSize = 64;

    /// <summary>GB/T 32918 default distinguisher ID "1234567812345678" (ENTL = 0x0080).</summary>
    public static ReadOnlySpan<byte> DefaultUserId => "1234567812345678"u8;

    private static readonly BigInteger P = FromHex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFF");
    private static readonly BigInteger A = FromHex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFC");
    private static readonly BigInteger B = FromHex("28E9FA9E9D9F5E344D5A9E4BCF6509A7F39789F515AB8F92DDBCBD414D940E93");
    private static readonly BigInteger N = FromHex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFF7203DF6B21C6052B53BBF40939D54123");
    private static readonly BigInteger GX = FromHex("32C4AE2C1F1981195F9904466A39C9948FE30BBFF2660BE1715A4589334C74C7");
    private static readonly BigInteger GY = FromHex("BC3736A2F4F6779C59BDCEE36B692153D0A9877CC62A474002DF32E52139F0A0");
    private static readonly Jac G = new(GX, GY, BigInteger.One);

    /// <summary>Generate a synthetic key pair: random private scalar in [1, n-2] and its public point.</summary>
    public static Sm2KeyPair GenerateKeyPair()
    {
        var d = RandomScalar(N - 1);
        var priv = new byte[PrivateKeySize];
        Write32(d, priv);
        return new Sm2KeyPair(priv, DerivePublicKey(priv));
    }

    /// <summary>Derive the 65-byte uncompressed public key 0x04||X||Y from a 32-byte private scalar.</summary>
    public static byte[] DerivePublicKey(ReadOnlySpan<byte> privateKey)
    {
        var d = ParsePrivateScalar(privateKey);
        var (x, y) = ToAffine(Mul(d, G));
        var pub = new byte[PublicKeySize];
        pub[0] = 0x04;
        Write32(x, pub.AsSpan(1, FieldSize));
        Write32(y, pub.AsSpan(1 + FieldSize, FieldSize));
        return pub;
    }

    /// <summary>ZA = SM3(ENTL || ID || a || b || Gx || Gy || Px || Py), the GB/T 32918 user digest.</summary>
    public static byte[] ComputeZA(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> userId)
    {
        ValidateUserId(userId);
        var (x, y) = ParsePublicPoint(publicKey);
        return ComputeZA(x, y, userId);
    }

    /// <summary>Sign a message with a fresh random nonce k (GB/T 32918.2). Returns raw 64-byte r||s.</summary>
    public static byte[] Sign(ReadOnlySpan<byte> privateKey, ReadOnlySpan<byte> message, ReadOnlySpan<byte> userId, Sm2Limits? limits = null)
    {
        var d = ParsePrivateScalar(privateKey);
        ValidateUserId(userId);
        ValidateMessage(message, limits);
        var (x, y) = ToAffine(Mul(d, G));
        var e = HashToScalar(ComputeZA(x, y, userId), message);
        while (true)
        {
            var k = RandomScalar(N);
            if (TrySign(d, e, k, out var r, out var s)) return Pack(r, s);
        }
    }

    /// <summary>Sign with a caller-fixed nonce k. For standard known-answer tests ONLY: a fixed or
    /// reused k leaks the private key, so never use this with real keys. Returns raw 64-byte r||s.</summary>
    public static byte[] SignWithFixedK(ReadOnlySpan<byte> privateKey, ReadOnlySpan<byte> message, ReadOnlySpan<byte> userId, ReadOnlySpan<byte> k, Sm2Limits? limits = null)
    {
        var d = ParsePrivateScalar(privateKey);
        ValidateUserId(userId);
        ValidateMessage(message, limits);
        var kk = ParseFixedK(k);
        var (x, y) = ToAffine(Mul(d, G));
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
        var (px, py) = ParsePublicPoint(publicKey);
        var r = new BigInteger(signature[..FieldSize], isUnsigned: true, isBigEndian: true);
        var s = new BigInteger(signature[FieldSize..], isUnsigned: true, isBigEndian: true);
        if (r < 1 || r >= N || s < 1 || s >= N) return false;
        var t = Mod(r + s, N);
        if (t.IsZero) return false;
        var e = HashToScalar(ComputeZA(px, py, userId), message);
        var point = Add(Mul(s, G), Mul(t, new Jac(px, py, BigInteger.One)));
        if (point.IsInfinity) return false;
        var (x1, _) = ToAffine(point);
        return Mod(e + x1, N) == r;
    }

    private static bool TrySign(BigInteger d, BigInteger e, BigInteger k, out BigInteger r, out BigInteger s)
    {
        r = s = BigInteger.Zero;
        var (x1, _) = ToAffine(Mul(k, G));
        var rr = Mod(e + x1, N);
        if (rr.IsZero || Mod(rr + k, N).IsZero) return false;
        var ss = Mod(BigInteger.ModPow(1 + d, N - 2, N) * (k - rr * d), N);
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
        Write32(A, data.AsSpan(off, FieldSize)); off += FieldSize;
        Write32(B, data.AsSpan(off, FieldSize)); off += FieldSize;
        Write32(GX, data.AsSpan(off, FieldSize)); off += FieldSize;
        Write32(GY, data.AsSpan(off, FieldSize)); off += FieldSize;
        Write32(px, data.AsSpan(off, FieldSize)); off += FieldSize;
        Write32(py, data.AsSpan(off, FieldSize));
        return Sm3ReferenceDigest.HashData(data);
    }

    private static BigInteger HashToScalar(byte[] za, ReadOnlySpan<byte> message)
    {
        var data = new byte[za.Length + message.Length];
        za.CopyTo(data, 0);
        message.CopyTo(data.AsSpan(za.Length));
        return new BigInteger(Sm3ReferenceDigest.HashData(data), isUnsigned: true, isBigEndian: true);
    }

    private static BigInteger ParsePrivateScalar(ReadOnlySpan<byte> privateKey)
    {
        if (privateKey.Length != PrivateKeySize) throw new ArgumentException("SM2 private key must be 32 bytes.", nameof(privateKey));
        var d = new BigInteger(privateKey, isUnsigned: true, isBigEndian: true);
        if (d < 1 || d > N - 2) throw new ArgumentException("SM2 private key scalar must be in [1, n-2].", nameof(privateKey));
        return d;
    }

    private static BigInteger ParseFixedK(ReadOnlySpan<byte> k)
    {
        if (k.Length != FieldSize) throw new ArgumentException("SM2 fixed k must be 32 bytes.", nameof(k));
        var v = new BigInteger(k, isUnsigned: true, isBigEndian: true);
        if (v < 1 || v >= N) throw new ArgumentException("SM2 fixed k must be in [1, n-1].", nameof(k));
        return v;
    }

    private static (BigInteger X, BigInteger Y) ParsePublicPoint(ReadOnlySpan<byte> publicKey)
    {
        if (publicKey.Length != PublicKeySize) throw new ArgumentException("SM2 public key must be 65 bytes (0x04||X||Y).", nameof(publicKey));
        if (publicKey[0] != 0x04) throw new ArgumentException("SM2 public key must be uncompressed (0x04 prefix).", nameof(publicKey));
        var x = new BigInteger(publicKey.Slice(1, FieldSize), isUnsigned: true, isBigEndian: true);
        var y = new BigInteger(publicKey.Slice(1 + FieldSize, FieldSize), isUnsigned: true, isBigEndian: true);
        if (x >= P || y >= P) throw new ArgumentException("SM2 public key coordinates must be < p.", nameof(publicKey));
        if (Mod(y * y, P) != Mod(x * x * x + A * x + B, P)) throw new ArgumentException("SM2 public key is not on the sm2p256v1 curve.", nameof(publicKey));
        return (x, y);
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

    private static BigInteger RandomScalar(BigInteger upperExclusive)
    {
        Span<byte> buf = stackalloc byte[FieldSize];
        while (true)
        {
            RandomNumberGenerator.Fill(buf);
            var v = new BigInteger(buf, isUnsigned: true, isBigEndian: true);
            if (v >= 1 && v < upperExclusive) return v;
        }
    }

    private static byte[] Pack(BigInteger r, BigInteger s)
    {
        var sig = new byte[SignatureSize];
        Write32(r, sig.AsSpan(0, FieldSize));
        Write32(s, sig.AsSpan(FieldSize, FieldSize));
        return sig;
    }

    private static void Write32(BigInteger v, Span<byte> dest)
    {
        dest.Clear();
        var bytes = v.ToByteArray(isUnsigned: true, isBigEndian: true);
        bytes.CopyTo(dest.Slice(FieldSize - bytes.Length));
    }

    private static BigInteger FromHex(string hex) => new(Convert.FromHexString(hex), isUnsigned: true, isBigEndian: true);

    private static BigInteger Mod(BigInteger a, BigInteger m)
    {
        var r = a % m;
        return r.Sign < 0 ? r + m : r;
    }

    // Jacobian coordinates (X : Y : Z) with affine x = X/Z^2, y = Y/Z^3; Z = 0 is the point at
    // infinity. A single final inversion per scalar multiplication keeps verification fast.
    private readonly record struct Jac(BigInteger X, BigInteger Y, BigInteger Z)
    {
        public static readonly Jac Infinity = new(BigInteger.Zero, BigInteger.One, BigInteger.Zero);
        public bool IsInfinity => Z.IsZero;
    }

    private static Jac Double(Jac p)
    {
        if (p.IsInfinity || p.Y.IsZero) return Jac.Infinity;
        var y2 = Mod(p.Y * p.Y, P);
        var s = Mod(4 * p.X * y2, P);
        var z2 = Mod(p.Z * p.Z, P);
        var m = Mod(3 * p.X * p.X + A * z2 * z2, P);
        var x3 = Mod(m * m - 2 * s, P);
        var y3 = Mod(m * (s - x3) - 8 * y2 * y2, P);
        var z3 = Mod(2 * p.Y * p.Z, P);
        return new Jac(x3, y3, z3);
    }

    private static Jac Add(Jac p, Jac q)
    {
        if (p.IsInfinity) return q;
        if (q.IsInfinity) return p;
        var z1z1 = Mod(p.Z * p.Z, P);
        var z2z2 = Mod(q.Z * q.Z, P);
        var u1 = Mod(p.X * z2z2, P);
        var u2 = Mod(q.X * z1z1, P);
        var s1 = Mod(p.Y * q.Z * z2z2, P);
        var s2 = Mod(q.Y * p.Z * z1z1, P);
        if (u1 == u2) return s1 != s2 ? Jac.Infinity : Double(p);
        var h = Mod(u2 - u1, P);
        var r = Mod(s2 - s1, P);
        var h2 = Mod(h * h, P);
        var h3 = Mod(h2 * h, P);
        var u1h2 = Mod(u1 * h2, P);
        var x3 = Mod(r * r - h3 - 2 * u1h2, P);
        var y3 = Mod(r * (u1h2 - x3) - s1 * h3, P);
        var z3 = Mod(h * p.Z * q.Z, P);
        return new Jac(x3, y3, z3);
    }

    private static Jac Mul(BigInteger k, Jac p)
    {
        k = Mod(k, N);
        var result = Jac.Infinity;
        var addend = p;
        while (k.Sign > 0)
        {
            if (!k.IsEven) result = Add(result, addend);
            addend = Double(addend);
            k >>= 1;
        }
        return result;
    }

    private static (BigInteger X, BigInteger Y) ToAffine(Jac p)
    {
        if (p.IsInfinity) throw new InvalidOperationException("SM2 point at infinity.");
        var zinv = BigInteger.ModPow(p.Z, P - 2, P);
        var zinv2 = Mod(zinv * zinv, P);
        var zinv3 = Mod(zinv2 * zinv, P);
        return (Mod(p.X * zinv2, P), Mod(p.Y * zinv3, P));
    }
}

/// <summary>A synthetic SM2 key pair: 32-byte private scalar and 65-byte uncompressed public key.</summary>
public readonly record struct Sm2KeyPair(byte[] PrivateKey, byte[] PublicKey);

/// <summary>Resource budget for SM2 signing/verification. <see cref="MaxMessageBytes"/> caps the
/// message length (1..64MiB); the default is 1MiB.</summary>
public sealed record Sm2Limits(long MaxMessageBytes = 1024 * 1024);