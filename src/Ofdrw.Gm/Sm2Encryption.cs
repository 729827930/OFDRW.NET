using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace Ofdrw.Tool;

/// <summary>Bounded managed SM2 public-key encryption primitive (GB/T 32918.4, curve sm2p256v1)
/// with SM3 (GB/T 32905). Independently implemented from the specification; no native provider.
/// This is a raw encryption/decryption primitive over caller-supplied synthetic keys producing the
/// GM/T 0009-2012 raw C1C3C2 layout (0x04||x1||y1||C3||C2): it is NOT the OFD document encryption
/// container (FEK/IV/KDF/SM2-wrap/EncryptInfo), NOT the ASN.1 SM2Cipher (GB/T 35276-2017 7.2)
/// wrapper, NOT SM2 key exchange, and does NOT read real private keys or certificates. C1 is a
/// 65-byte uncompressed point; C3 is the 32-byte SM3 tag; C2 is the message-length ciphertext.
/// Curve arithmetic is shared with <see cref="Sm2Signature"/> via <see cref="Sm2Curve"/>.</summary>
public static class Sm2Encryption
{
    public const int FieldSize = Sm2Curve.FieldSize;
    public const int PrivateKeySize = 32;
    public const int PublicKeySize = 65;
    public const int HashSize = 32;

    /// <summary>Raw C1C3C2 header length before C2: 0x04 || x1(32) || y1(32) || C3(32) = 97 bytes.</summary>
    public const int OverheadSize = 1 + 2 * FieldSize + HashSize;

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

    /// <summary>Encrypt a non-empty message with a fresh random nonce k (GB/T 32918.4). Returns raw
    /// C1C3C2 (0x04||x1||y1||C3||C2). Throws only on malformed key or budget violations.</summary>
    public static byte[] Encrypt(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> message, Sm2Limits? limits = null)
    {
        ValidateMessage(message, limits);
        var (px, py) = Sm2Curve.ParsePublicPoint(publicKey);
        while (true)
        {
            var k = Sm2Curve.RandomScalar(Sm2Curve.N);
            if (TryEncrypt(px, py, message, k, out var cipher)) return cipher;
        }
    }

    /// <summary>Encrypt with a caller-fixed nonce k. For standard known-answer tests ONLY: a fixed or
    /// reused k leaks the shared secret, so never use this with real keys. Returns raw C1C3C2.</summary>
    public static byte[] EncryptWithFixedK(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> message, ReadOnlySpan<byte> k, Sm2Limits? limits = null)
    {
        ValidateMessage(message, limits);
        var (px, py) = Sm2Curve.ParsePublicPoint(publicKey);
        var kk = Sm2Curve.ParseNonce(k);
        if (!TryEncrypt(px, py, message, kk, out var cipher))
            throw new InvalidDataException("SM2 fixed k yields a degenerate shared secret or all-zero KDF; choose another k.");
        return cipher;
    }

    /// <summary>Decrypt raw C1C3C2 (GB/T 32918.4) with a 32-byte private scalar. Returns the plaintext.
    /// Throws on malformed key/ciphertext, an off-curve C1, an all-zero KDF, a C3 tag mismatch
    /// (tampering or wrong key) or budget violations.</summary>
    public static byte[] Decrypt(ReadOnlySpan<byte> privateKey, ReadOnlySpan<byte> cipherText, Sm2Limits? limits = null)
    {
        var d = Sm2Curve.ParsePrivateScalar(privateKey);
        if (cipherText.Length < OverheadSize) throw new ArgumentException("SM2 ciphertext must be at least 97 bytes (C1||C3 header).", nameof(cipherText));
        var c2 = cipherText.Slice(OverheadSize);
        ValidateMessage(c2, limits);
        // C1 is an ephemeral uncompressed public point k*G, identical in format to a public key.
        var (x1, y1) = Sm2Curve.ParsePublicPoint(cipherText.Slice(0, PublicKeySize));
        var c3 = cipherText.Slice(1 + 2 * FieldSize, HashSize);
        var shared = Sm2Curve.MulConstantTime(d, new Sm2Curve.Jac(x1, y1, BigInteger.One));
        if (shared.IsInfinity) throw new InvalidDataException("SM2 shared secret is the point at infinity.");
        var (x2, y2) = Sm2Curve.ToAffine(shared);
        var t = Kdf(x2, y2, c2.Length);
        var msg = new byte[c2.Length];
        byte[]? u = null;
        try
        {
            if (IsAllZero(t)) throw new InvalidDataException("SM2 KDF produced an all-zero key stream.");
            for (var i = 0; i < c2.Length; i++) msg[i] = (byte)(c2[i] ^ t[i]);
            u = ComputeC3(x2, msg, y2);
            if (!CryptographicOperations.FixedTimeEquals(u, c3))
            {
                CryptographicOperations.ZeroMemory(msg);
                throw new InvalidDataException("SM2 C3 hash mismatch (ciphertext tampered or wrong key).");
            }
            return msg;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(t);
            if (u is not null) CryptographicOperations.ZeroMemory(u);
        }
    }

    private static bool TryEncrypt(BigInteger px, BigInteger py, ReadOnlySpan<byte> message, BigInteger k, out byte[] cipher)
    {
        cipher = Array.Empty<byte>();
        var c1 = Sm2Curve.MulConstantTime(k, Sm2Curve.G);
        if (c1.IsInfinity) return false;
        var (x1, y1) = Sm2Curve.ToAffine(c1);
        var shared = Sm2Curve.MulConstantTime(k, new Sm2Curve.Jac(px, py, BigInteger.One));
        if (shared.IsInfinity) return false;
        var (x2, y2) = Sm2Curve.ToAffine(shared);
        var t = Kdf(x2, y2, message.Length);
        try
        {
            if (IsAllZero(t)) return false;
            var c2 = new byte[message.Length];
            for (var i = 0; i < message.Length; i++) c2[i] = (byte)(message[i] ^ t[i]);
            var c3 = ComputeC3(x2, message, y2);
            cipher = new byte[OverheadSize + message.Length];
            cipher[0] = 0x04;
            Sm2Curve.Write32(x1, cipher.AsSpan(1, FieldSize));
            Sm2Curve.Write32(y1, cipher.AsSpan(1 + FieldSize, FieldSize));
            c3.CopyTo(cipher.AsSpan(1 + 2 * FieldSize, HashSize));
            c2.CopyTo(cipher.AsSpan(OverheadSize));
            return true;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(t);
        }
    }

    // GB/T 32918.4 KDF over Z = x2||y2: SM3(Z || ct) for ct = 1..ceil(byteLength/32), concatenated
    // and truncated to byteLength bytes (klen = byteLength*8 bits, always byte-aligned here).
    private static byte[] Kdf(BigInteger x2, BigInteger y2, int byteLength)
    {
        var z = new byte[2 * FieldSize];
        var block = new byte[z.Length + 4];
        try
        {
            Sm2Curve.Write32(x2, z.AsSpan(0, FieldSize));
            Sm2Curve.Write32(y2, z.AsSpan(FieldSize, FieldSize));
            var blocks = (byteLength + HashSize - 1) / HashSize;
            var output = new byte[byteLength];
            z.CopyTo(block, 0);
            var off = 0;
            for (var ct = 1; ct <= blocks; ct++)
            {
                BinaryPrimitives.WriteUInt32BigEndian(block.AsSpan(z.Length), (uint)ct);
                var ha = Sm3ReferenceDigest.HashData(block);
                try
                {
                    var take = Math.Min(HashSize, byteLength - off);
                    ha.AsSpan(0, take).CopyTo(output.AsSpan(off));
                    off += take;
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(ha);
                }
            }
            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(z);
            CryptographicOperations.ZeroMemory(block);
        }
    }

    // C3 = SM3(x2 || M || y2), the GB/T 32918.4 plaintext integrity tag.
    private static byte[] ComputeC3(BigInteger x2, ReadOnlySpan<byte> message, BigInteger y2)
    {
        var data = new byte[2 * FieldSize + message.Length];
        try
        {
            Sm2Curve.Write32(x2, data.AsSpan(0, FieldSize));
            message.CopyTo(data.AsSpan(FieldSize));
            Sm2Curve.Write32(y2, data.AsSpan(FieldSize + message.Length, FieldSize));
            return Sm3ReferenceDigest.HashData(data);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(data);
        }
    }

    private static bool IsAllZero(ReadOnlySpan<byte> data)
    {
        byte acc = 0;
        foreach (var b in data) acc |= b;
        return acc == 0;
    }

    private static void ValidateMessage(ReadOnlySpan<byte> message, Sm2Limits? limits)
    {
        var max = (limits ?? new Sm2Limits()).MaxMessageBytes;
        if (max is < 1 or > 64 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "SM2 message budget must be 1..64MiB.");
        if (message.Length == 0) throw new ArgumentException("SM2 encryption requires a non-empty message.", nameof(message));
        if (message.Length > max) throw new InvalidDataException("SM2 message budget exceeded.");
    }
}