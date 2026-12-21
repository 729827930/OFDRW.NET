using System.Numerics;
using System.Security.Cryptography;

namespace Ofdrw.Tool;

/// <summary>Shared sm2p256v1 curve arithmetic (GB/T 32918) for the managed SM2 signature and
/// encryption primitives. Jacobian coordinates (X : Y : Z) with affine x = X/Z^2, y = Y/Z^3 and
/// Z = 0 the point at infinity; a single final inversion per scalar multiplication keeps it fast.
/// Independently implemented from the specification; no native provider. Internal helper — callers
/// supply synthetic keys only; nothing here reads real private keys or certificates.</summary>
internal static class Sm2Curve
{
    internal const int FieldSize = 32;

    internal static readonly BigInteger P = FromHex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFF");
    internal static readonly BigInteger A = FromHex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFC");
    internal static readonly BigInteger B = FromHex("28E9FA9E9D9F5E344D5A9E4BCF6509A7F39789F515AB8F92DDBCBD414D940E93");
    internal static readonly BigInteger N = FromHex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFF7203DF6B21C6052B53BBF40939D54123");
    internal static readonly BigInteger GX = FromHex("32C4AE2C1F1981195F9904466A39C9948FE30BBFF2660BE1715A4589334C74C7");
    internal static readonly BigInteger GY = FromHex("BC3736A2F4F6779C59BDCEE36B692153D0A9877CC62A474002DF32E52139F0A0");
    internal static readonly Jac G = new(GX, GY, BigInteger.One);

    internal readonly record struct Jac(BigInteger X, BigInteger Y, BigInteger Z)
    {
        internal static readonly Jac Infinity = new(BigInteger.Zero, BigInteger.One, BigInteger.Zero);
        internal bool IsInfinity => Z.IsZero;
    }

    internal static Jac Double(Jac p)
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

    internal static Jac Add(Jac p, Jac q)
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

    internal static Jac Mul(BigInteger k, Jac p)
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

    /// <summary>Fixed 256-iteration Montgomery ladder scalar multiplication avoiding bit-dependent
    /// operation skips for secret scalars (private keys and ephemeral nonces). Note: managed
    /// BigInteger arithmetic is still not hardware constant-time, so this eliminates the algorithmic
    /// double-and-add branch/skip leak and zeroes the scalar buffer before returning.</summary>
    internal static Jac MulConstantTime(BigInteger k, Jac p)
    {
        Span<byte> scalar = stackalloc byte[FieldSize];
        try
        {
            Write32(Mod(k, N), scalar);
            var r0 = Jac.Infinity;
            var r1 = p;
            for (var byteIdx = 0; byteIdx < FieldSize; byteIdx++)
            {
                var b = scalar[byteIdx];
                for (var bit = 7; bit >= 0; bit--)
                {
                    var isOne = ((b >> bit) & 1) == 1;
                    var sum = Add(r0, r1);
                    var dbl0 = Double(r0);
                    var dbl1 = Double(r1);
                    r0 = isOne ? sum : dbl0;
                    r1 = isOne ? dbl1 : sum;
                }
            }
            return r0;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(scalar);
        }
    }

    internal static (BigInteger X, BigInteger Y) ToAffine(Jac p)
    {
        if (p.IsInfinity) throw new InvalidOperationException("SM2 point at infinity.");
        var zinv = BigInteger.ModPow(p.Z, P - 2, P);
        var zinv2 = Mod(zinv * zinv, P);
        var zinv3 = Mod(zinv2 * zinv, P);
        return (Mod(p.X * zinv2, P), Mod(p.Y * zinv3, P));
    }

    internal static BigInteger Mod(BigInteger a, BigInteger m)
    {
        var r = a % m;
        return r.Sign < 0 ? r + m : r;
    }

    internal static BigInteger FromHex(string hex) => new(Convert.FromHexString(hex), isUnsigned: true, isBigEndian: true);

    internal static void Write32(BigInteger v, Span<byte> dest)
    {
        dest.Clear();
        var bytes = v.ToByteArray(isUnsigned: true, isBigEndian: true);
        try
        {
            bytes.CopyTo(dest.Slice(FieldSize - bytes.Length));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    internal static BigInteger RandomScalar(BigInteger upperExclusive)
    {
        Span<byte> buf = stackalloc byte[FieldSize];
        try
        {
            while (true)
            {
                RandomNumberGenerator.Fill(buf);
                var v = new BigInteger(buf, isUnsigned: true, isBigEndian: true);
                if (v >= 1 && v < upperExclusive) return v;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buf);
        }
    }

    /// <summary>Parse a 32-byte private scalar d in [1, n-2].</summary>
    internal static BigInteger ParsePrivateScalar(ReadOnlySpan<byte> privateKey)
    {
        if (privateKey.Length != FieldSize) throw new ArgumentException("SM2 private key must be 32 bytes.", nameof(privateKey));
        var d = new BigInteger(privateKey, isUnsigned: true, isBigEndian: true);
        if (d < 1 || d > N - 2) throw new ArgumentException("SM2 private key scalar must be in [1, n-2].", nameof(privateKey));
        return d;
    }

    /// <summary>Parse a 65-byte uncompressed public key 0x04||X||Y and verify it is on sm2p256v1.</summary>
    internal static (BigInteger X, BigInteger Y) ParsePublicPoint(ReadOnlySpan<byte> publicKey)
    {
        if (publicKey.Length != 65) throw new ArgumentException("SM2 public key must be 65 bytes (0x04||X||Y).", nameof(publicKey));
        if (publicKey[0] != 0x04) throw new ArgumentException("SM2 public key must be uncompressed (0x04 prefix).", nameof(publicKey));
        var x = new BigInteger(publicKey.Slice(1, FieldSize), isUnsigned: true, isBigEndian: true);
        var y = new BigInteger(publicKey.Slice(1 + FieldSize, FieldSize), isUnsigned: true, isBigEndian: true);
        if (x >= P || y >= P) throw new ArgumentException("SM2 public key coordinates must be < p.", nameof(publicKey));
        if (Mod(y * y, P) != Mod(x * x * x + A * x + B, P)) throw new ArgumentException("SM2 public key is not on the sm2p256v1 curve.", nameof(publicKey));
        return (x, y);
    }

    /// <summary>Parse a 32-byte fixed nonce k in [1, n-1] (known-answer tests only).</summary>
    internal static BigInteger ParseNonce(ReadOnlySpan<byte> k)
    {
        if (k.Length != FieldSize) throw new ArgumentException("SM2 fixed k must be 32 bytes.", nameof(k));
        var v = new BigInteger(k, isUnsigned: true, isBigEndian: true);
        if (v < 1 || v >= N) throw new ArgumentException("SM2 fixed k must be in [1, n-1].", nameof(k));
        return v;
    }
}