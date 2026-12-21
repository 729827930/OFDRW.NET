using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace Ofdrw.Tool;

public sealed record Sm2KeyExchangeLimits(
    int MaxKeyBytes = 4096,
    int MaxUserIdBytes = 8191);

public sealed record Sm2KeyExchangeResult(
    byte[] SharedKey,
    byte[] SharedPointU,
    byte[] Za,
    byte[] Zb,
    byte[] ConfirmationS1OrSb,
    byte[] ConfirmationS2OrSa);

/// <summary>Bounded managed SM2 key exchange primitive (GB/T 32918.3-2016, curve sm2p256v1) with
/// GB/T 32918.3 §5.4.3 SM3-KDF and key confirmation (S1/SB, S2/SA), plus HMAC-SM3. Reuses the
/// shared curve arithmetic in <see cref="Sm2Curve"/> and ZA calculation in <see cref="Sm2Signature"/>.
/// Callers supply synthetic keys/ephemerals only; no network or key-store access.</summary>
public static class Sm2KeyExchange
{
    public const int FieldSize = Sm2Curve.FieldSize;
    public const int PrivateKeySize = 32;
    public const int PublicKeySize = 65;
    public const int HashSize = 32;
    private static readonly BigInteger TwoPow127 = BigInteger.One << 127;
    private static readonly BigInteger Low127Mask = TwoPow127 - BigInteger.One;

    /// <summary>Derive a shared secret key and optional confirmation hashes using GB/T 32918.3-2016
    /// for either Initiator A (<paramref name="isInitiator"/> = true) or Responder B (<c>false</c>).</summary>
    public static Sm2KeyExchangeResult ComputeSharedSecret(
        ReadOnlySpan<byte> ownStaticPrivateKey,
        ReadOnlySpan<byte> peerStaticPublicKey,
        ReadOnlySpan<byte> ownEphemeralPrivateKey,
        ReadOnlySpan<byte> peerEphemeralPublicKey,
        bool isInitiator,
        int keyBytes,
        ReadOnlySpan<byte> ownUserId = default,
        ReadOnlySpan<byte> peerUserId = default,
        bool useDefaultUserIdWhenEmpty = true,
        Sm2KeyExchangeLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        if (keyBytes < 1 || keyBytes > l.MaxKeyBytes)
            throw new ArgumentOutOfRangeException(nameof(keyBytes), $"Key length must be 1..{l.MaxKeyBytes} bytes.");

        var dOwn = Sm2Curve.ParsePrivateScalar(ownStaticPrivateKey);
        var rOwn = Sm2Curve.ParsePrivateScalar(ownEphemeralPrivateKey);
        var (pPeerX, pPeerY) = Sm2Curve.ParsePublicPoint(peerStaticPublicKey);
        var (rPeerX, rPeerY) = Sm2Curve.ParsePublicPoint(peerEphemeralPublicKey);

        var effOwnId = useDefaultUserIdWhenEmpty && ownUserId.IsEmpty ? Sm2Signature.DefaultUserId : ownUserId;
        var effPeerId = useDefaultUserIdWhenEmpty && peerUserId.IsEmpty ? Sm2Signature.DefaultUserId : peerUserId;
        if (effOwnId.Length > l.MaxUserIdBytes || effPeerId.Length > l.MaxUserIdBytes)
            throw new ArgumentException($"User ID exceeds MaxUserIdBytes ({l.MaxUserIdBytes}).");

        var pOwn = Sm2Signature.DerivePublicKey(ownStaticPrivateKey);
        var rOwnPub = Sm2Signature.DerivePublicKey(ownEphemeralPrivateKey);
        var rOwnAffineX = new BigInteger(rOwnPub.AsSpan(1, FieldSize), isUnsigned: true, isBigEndian: true);

        // Step A4 / B3: xBar = 2^w + (x & (2^w - 1)), t = (d + xBar * r) mod n
        var xBarOwn = TwoPow127 + (rOwnAffineX & Low127Mask);
        var tOwn = Sm2Curve.Mod(dOwn + xBarOwn * rOwn, Sm2Curve.N);
        if (tOwn.IsZero)
            throw new InvalidOperationException("Key exchange intermediate t equals zero; regenerate ephemeral key.");

        var xBarPeer = TwoPow127 + (rPeerX & Low127Mask);
        // Step A6 / B5: U = [h * tOwn] * (P_peer + [xBarPeer] * R_peer) where h = 1 for sm2p256v1
        var pPeerJac = new Sm2Curve.Jac(pPeerX, pPeerY, BigInteger.One);
        var rPeerJac = new Sm2Curve.Jac(rPeerX, rPeerY, BigInteger.One);
        var combined = Sm2Curve.Add(pPeerJac, Sm2Curve.Mul(xBarPeer, rPeerJac));
        var uJac = Sm2Curve.MulConstantTime(tOwn, combined);
        if (uJac.IsInfinity)
            throw new InvalidOperationException("Key exchange point U is at infinity.");
        var (ux, uy) = Sm2Curve.ToAffine(uJac);

        var uBytes = new byte[PublicKeySize];
        uBytes[0] = 0x04;
        Sm2Curve.Write32(ux, uBytes.AsSpan(1, FieldSize));
        Sm2Curve.Write32(uy, uBytes.AsSpan(1 + FieldSize, FieldSize));

        var zOwn = Sm2Signature.ComputeZA(pOwn, effOwnId);
        var zPeer = Sm2Signature.ComputeZA(peerStaticPublicKey, effPeerId);

        byte[] za, zb;
        ReadOnlySpan<byte> rAxy, rBxy;
        if (isInitiator)
        {
            za = zOwn;
            zb = zPeer;
            rAxy = rOwnPub.AsSpan(1, 2 * FieldSize);
            rBxy = peerEphemeralPublicKey.Slice(1, 2 * FieldSize);
        }
        else
        {
            za = zPeer;
            zb = zOwn;
            rAxy = peerEphemeralPublicKey.Slice(1, 2 * FieldSize);
            rBxy = rOwnPub.AsSpan(1, 2 * FieldSize);
        }

        var kdfInput = new byte[2 * FieldSize + HashSize + HashSize];
        var innerInput = new byte[FieldSize + HashSize + HashSize + 4 * FieldSize];
        var tagInput = new byte[1 + FieldSize + HashSize];
        byte[] key, s1OrSb, s2OrSa;
        try
        {
            uBytes.AsSpan(1, 2 * FieldSize).CopyTo(kdfInput);
            za.CopyTo(kdfInput.AsSpan(2 * FieldSize));
            zb.CopyTo(kdfInput.AsSpan(2 * FieldSize + HashSize));
            key = KdfSm3(kdfInput, keyBytes);

            // inner = SM3(xU || ZA || ZB || x1 || y1 || x2 || y2)
            uBytes.AsSpan(1, FieldSize).CopyTo(innerInput);
            za.CopyTo(innerInput.AsSpan(FieldSize));
            zb.CopyTo(innerInput.AsSpan(FieldSize + HashSize));
            rAxy.CopyTo(innerInput.AsSpan(FieldSize + 2 * HashSize));
            rBxy.CopyTo(innerInput.AsSpan(FieldSize + 2 * HashSize + 2 * FieldSize));
            var inner = Sm3ReferenceDigest.HashData(innerInput);
            try
            {
                // S1 / SB = SM3(0x02 || yU || inner), S2 / SA = SM3(0x03 || yU || inner)
                uBytes.AsSpan(1 + FieldSize, FieldSize).CopyTo(tagInput.AsSpan(1));
                inner.CopyTo(tagInput.AsSpan(1 + FieldSize));

                tagInput[0] = 0x02;
                s1OrSb = Sm3ReferenceDigest.HashData(tagInput);
                tagInput[0] = 0x03;
                s2OrSa = Sm3ReferenceDigest.HashData(tagInput);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(inner);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kdfInput);
            CryptographicOperations.ZeroMemory(innerInput);
            CryptographicOperations.ZeroMemory(tagInput);
        }

        return new Sm2KeyExchangeResult(key, uBytes, za, zb, s1OrSb, s2OrSa);
    }

    public static bool VerifyConfirmation(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> received)
        => expected.Length == HashSize && received.Length == HashSize && CryptographicOperations.FixedTimeEquals(expected, received);

    /// <summary>GB/T 32918.3-2016 §5.4.3 SM3-based Key Derivation Function KDF(Z, klenBytes).</summary>
    public static byte[] KdfSm3(ReadOnlySpan<byte> z, int keyBytes, Sm2KeyExchangeLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        if (keyBytes < 1 || keyBytes > l.MaxKeyBytes)
            throw new ArgumentOutOfRangeException(nameof(keyBytes), $"Key length must be 1..{l.MaxKeyBytes} bytes.");
        var output = new byte[keyBytes];
        var buf = new byte[z.Length + 4];
        try
        {
            z.CopyTo(buf);
            uint counter = 1;
            var offset = 0;
            while (offset < keyBytes)
            {
                BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(z.Length, 4), counter++);
                var block = Sm3ReferenceDigest.HashData(buf);
                try
                {
                    var take = Math.Min(HashSize, keyBytes - offset);
                    block.AsSpan(0, take).CopyTo(output.AsSpan(offset));
                    offset += take;
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(block);
                }
            }
            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buf);
        }
    }

    /// <summary>RFC 2104 HMAC-SM3 (64-byte block size, 32-byte digest).</summary>
    public static byte[] HmacSm3(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data)
    {
        Span<byte> k0 = stackalloc byte[64];
        var inner = new byte[64 + data.Length];
        var outer = new byte[64 + HashSize];
        byte[]? innerHash = null;
        try
        {
            if (key.Length > 64)
            {
                var keyCopy = key.ToArray();
                try { Sm3ReferenceDigest.HashData(keyCopy).CopyTo(k0); }
                finally { CryptographicOperations.ZeroMemory(keyCopy); }
            }
            else
            {
                key.CopyTo(k0);
            }

            for (var i = 0; i < 64; i++) inner[i] = (byte)(k0[i] ^ 0x36);
            data.CopyTo(inner.AsSpan(64));
            innerHash = Sm3ReferenceDigest.HashData(inner);

            for (var i = 0; i < 64; i++) outer[i] = (byte)(k0[i] ^ 0x5C);
            innerHash.CopyTo(outer.AsSpan(64));
            return Sm3ReferenceDigest.HashData(outer);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(k0);
            CryptographicOperations.ZeroMemory(inner);
            CryptographicOperations.ZeroMemory(outer);
            if (innerHash is not null) CryptographicOperations.ZeroMemory(innerHash);
        }
    }

    private static Sm2KeyExchangeLimits ResolveLimits(Sm2KeyExchangeLimits? limits)
    {
        var l = limits ?? new Sm2KeyExchangeLimits();
        if (l.MaxKeyBytes is < 1 or > 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits));
        if (l.MaxUserIdBytes is < 0 or > 8191) throw new ArgumentOutOfRangeException(nameof(limits));
        return l;
    }
}
