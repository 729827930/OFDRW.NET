using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Ofdrw.Tool;

/// <summary>Bounded managed SM4 (GB/T 32907-2016) block-cipher primitive for known-answer
/// testing and raw block transforms; independently implemented, no native provider.
/// This is NOT OFD document encryption/decryption: no FEK/IV generation, password KDF,
/// SM2 key wrapping, EncryptInfo/DecyptSeed structures, integrity protection or key
/// management. Callers supply their own synthetic keys; nothing here reads real keys.</summary>
public static class Sm4BlockCipher
{
    public const int BlockSize = 16;
    public const int KeySize = 16;

    private static readonly uint[] Fk = [0xa3b1bac6, 0x56aa3350, 0x677d9197, 0xb27022dc];
    private static readonly byte[] SBox =
    [
        0xd6, 0x90, 0xe9, 0xfe, 0xcc, 0xe1, 0x3d, 0xb7, 0x16, 0xb6, 0x14, 0xc2, 0x28, 0xfb, 0x2c, 0x05,
        0x2b, 0x67, 0x9a, 0x76, 0x2a, 0xbe, 0x04, 0xc3, 0xaa, 0x44, 0x13, 0x26, 0x49, 0x86, 0x06, 0x99,
        0x9c, 0x42, 0x50, 0xf4, 0x91, 0xef, 0x98, 0x7a, 0x33, 0x54, 0x0b, 0x43, 0xed, 0xcf, 0xac, 0x62,
        0xe4, 0xb3, 0x1c, 0xa9, 0xc9, 0x08, 0xe8, 0x95, 0x80, 0xdf, 0x94, 0xfa, 0x75, 0x8f, 0x3f, 0xa6,
        0x47, 0x07, 0xa7, 0xfc, 0xf3, 0x73, 0x17, 0xba, 0x83, 0x59, 0x3c, 0x19, 0xe6, 0x85, 0x4f, 0xa8,
        0x68, 0x6b, 0x81, 0xb2, 0x71, 0x64, 0xda, 0x8b, 0xf8, 0xeb, 0x0f, 0x4b, 0x70, 0x56, 0x9d, 0x35,
        0x1e, 0x24, 0x0e, 0x5e, 0x63, 0x58, 0xd1, 0xa2, 0x25, 0x22, 0x7c, 0x3b, 0x01, 0x21, 0x78, 0x87,
        0xd4, 0x00, 0x46, 0x57, 0x9f, 0xd3, 0x27, 0x52, 0x4c, 0x36, 0x02, 0xe7, 0xa0, 0xc4, 0xc8, 0x9e,
        0xea, 0xbf, 0x8a, 0xd2, 0x40, 0xc7, 0x38, 0xb5, 0xa3, 0xf7, 0xf2, 0xce, 0xf9, 0x61, 0x15, 0xa1,
        0xe0, 0xae, 0x5d, 0xa4, 0x9b, 0x34, 0x1a, 0x55, 0xad, 0x93, 0x32, 0x30, 0xf5, 0x8c, 0xb1, 0xe3,
        0x1d, 0xf6, 0xe2, 0x2e, 0x82, 0x66, 0xca, 0x60, 0xc0, 0x29, 0x23, 0xab, 0x0d, 0x53, 0x4e, 0x6f,
        0xd5, 0xdb, 0x37, 0x45, 0xde, 0xfd, 0x8e, 0x2f, 0x03, 0xff, 0x6a, 0x72, 0x6d, 0x6c, 0x5b, 0x51,
        0x8d, 0x1b, 0xaf, 0x92, 0xbb, 0xdd, 0xbc, 0x7f, 0x11, 0xd9, 0x5c, 0x41, 0x1f, 0x10, 0x5a, 0xd8,
        0x0a, 0xc1, 0x31, 0x88, 0xa5, 0xcd, 0x7b, 0xbd, 0x2d, 0x74, 0xd0, 0x12, 0xb8, 0xe5, 0xb4, 0xb0,
        0x89, 0x69, 0x97, 0x4a, 0x0c, 0x96, 0x77, 0x7e, 0x65, 0xb9, 0xf1, 0x09, 0xc5, 0x6e, 0xc6, 0x84,
        0x18, 0xf0, 0x7d, 0xec, 0x3a, 0xdc, 0x4d, 0x20, 0x79, 0xee, 0x5f, 0x3e, 0xd7, 0xcb, 0x39, 0x48
    ];

    /// <summary>Encrypt one raw 16-byte block (no padding); the GB/T 32907 core transform.</summary>
    public static void EncryptBlock(ReadOnlySpan<byte> key, ReadOnlySpan<byte> input, Span<byte> output)
    {
        ValidateBlock(key, input, output);
        Span<uint> roundKeys = stackalloc uint[32];
        try
        {
            ExpandKey(key, roundKeys);
            CryptBlock(roundKeys, input, output);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(roundKeys));
        }
    }

    /// <summary>Decrypt one raw 16-byte block (no padding); identical transform with reversed round keys.</summary>
    public static void DecryptBlock(ReadOnlySpan<byte> key, ReadOnlySpan<byte> input, Span<byte> output)
    {
        ValidateBlock(key, input, output);
        Span<uint> roundKeys = stackalloc uint[32];
        try
        {
            ExpandKey(key, roundKeys);
            roundKeys.Reverse();
            CryptBlock(roundKeys, input, output);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(roundKeys));
        }
    }

    /// <summary>SM4-CBC encrypt with PKCS#7 padding (the upstream ofdrw-crypto content mode). Caller-supplied key/IV.</summary>
    public static byte[] EncryptCbc(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> plaintext, Sm4Limits? limits = null)
    {
        ValidateKeyIv(key, iv);
        var max = ResolveLimit(limits);
        if (plaintext.Length > max) throw new InvalidDataException("SM4 CBC input budget exceeded.");
        var pad = BlockSize - plaintext.Length % BlockSize;
        var padded = new byte[plaintext.Length + pad];
        Span<uint> roundKeys = stackalloc uint[32];
        Span<byte> chain = stackalloc byte[BlockSize];
        Span<byte> block = stackalloc byte[BlockSize];
        try
        {
            plaintext.CopyTo(padded);
            for (var i = plaintext.Length; i < padded.Length; i++) padded[i] = (byte)pad;
            ExpandKey(key, roundKeys);
            var output = new byte[padded.Length];
            iv.CopyTo(chain);
            for (var off = 0; off < padded.Length; off += BlockSize)
            {
                for (var j = 0; j < BlockSize; j++) block[j] = (byte)(padded[off + j] ^ chain[j]);
                CryptBlock(roundKeys, block, output.AsSpan(off, BlockSize));
                output.AsSpan(off, BlockSize).CopyTo(chain);
            }
            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(padded);
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(roundKeys));
            CryptographicOperations.ZeroMemory(chain);
            CryptographicOperations.ZeroMemory(block);
        }
    }

    /// <summary>SM4-CBC decrypt, strictly validating and stripping PKCS#7 padding. Caller-supplied key/IV.</summary>
    public static byte[] DecryptCbc(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> ciphertext, Sm4Limits? limits = null)
    {
        ValidateKeyIv(key, iv);
        var max = ResolveLimit(limits);
        if (ciphertext.Length > max) throw new InvalidDataException("SM4 CBC input budget exceeded.");
        if (ciphertext.Length == 0 || ciphertext.Length % BlockSize != 0) throw new InvalidDataException("SM4 CBC ciphertext must be a non-empty multiple of 16 bytes.");
        Span<uint> roundKeys = stackalloc uint[32];
        var plain = new byte[ciphertext.Length];
        Span<byte> chain = stackalloc byte[BlockSize];
        Span<byte> decoded = stackalloc byte[BlockSize];
        try
        {
            ExpandKey(key, roundKeys);
            roundKeys.Reverse();
            iv.CopyTo(chain);
            for (var off = 0; off < ciphertext.Length; off += BlockSize)
            {
                CryptBlock(roundKeys, ciphertext.Slice(off, BlockSize), decoded);
                for (var j = 0; j < BlockSize; j++) plain[off + j] = (byte)(decoded[j] ^ chain[j]);
                ciphertext.Slice(off, BlockSize).CopyTo(chain);
            }
            // Constant-time PKCS#7 padding check over the full 16-byte final block.
            int pad = plain[^1];
            int bad = ((pad - 1) >> 31) | ((BlockSize - pad) >> 31);
            int padStart = BlockSize - (pad & 0x1F);
            int blockOff = plain.Length - BlockSize;
            for (var i = 0; i < BlockSize; i++)
            {
                int inPadMask = ~((i - padStart) >> 31);
                bad |= (plain[blockOff + i] ^ pad) & inPadMask;
            }
            if (bad != 0) throw new InvalidDataException("SM4 CBC PKCS#7 padding is invalid.");
            return plain[..(plain.Length - pad)];
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(roundKeys));
            CryptographicOperations.ZeroMemory(chain);
            CryptographicOperations.ZeroMemory(decoded);
        }
    }

    private static long ResolveLimit(Sm4Limits? limits)
    {
        var max = (limits ?? new Sm4Limits()).MaxInputBytes;
        if (max is < 1 or > 64 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "SM4 input budget must be 1..64MiB.");
        return max;
    }

    private static void ValidateKeyIv(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
    {
        if (key.Length != KeySize) throw new ArgumentException("SM4 key must be 16 bytes.", nameof(key));
        if (iv.Length != BlockSize) throw new ArgumentException("SM4 CBC IV must be 16 bytes.", nameof(iv));
    }

    private static void ValidateBlock(ReadOnlySpan<byte> key, ReadOnlySpan<byte> input, Span<byte> output)
    {
        if (key.Length != KeySize) throw new ArgumentException("SM4 key must be 16 bytes.", nameof(key));
        if (input.Length != BlockSize) throw new ArgumentException("SM4 block input must be 16 bytes.", nameof(input));
        if (output.Length != BlockSize) throw new ArgumentException("SM4 block output must be 16 bytes.", nameof(output));
    }

    private static void ExpandKey(ReadOnlySpan<byte> key, Span<uint> roundKeys)
    {
        Span<uint> k = stackalloc uint[36];
        try
        {
            for (var i = 0; i < 4; i++) k[i] = BinaryPrimitives.ReadUInt32BigEndian(key.Slice(i * 4, 4)) ^ Fk[i];
            for (var i = 0; i < 32; i++)
            {
                var b = Tau(k[i + 1] ^ k[i + 2] ^ k[i + 3] ^ Ck(i));
                k[i + 4] = k[i] ^ (b ^ BitOperations.RotateLeft(b, 13) ^ BitOperations.RotateLeft(b, 23));
                roundKeys[i] = k[i + 4];
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(k));
        }
    }

    private static void CryptBlock(ReadOnlySpan<uint> roundKeys, ReadOnlySpan<byte> input, Span<byte> output)
    {
        Span<uint> x = stackalloc uint[36];
        try
        {
            for (var i = 0; i < 4; i++) x[i] = BinaryPrimitives.ReadUInt32BigEndian(input.Slice(i * 4, 4));
            unchecked
            {
                for (var i = 0; i < 32; i++)
                {
                    var b = Tau(x[i + 1] ^ x[i + 2] ^ x[i + 3] ^ roundKeys[i]);
                    x[i + 4] = x[i] ^ (b ^ BitOperations.RotateLeft(b, 2) ^ BitOperations.RotateLeft(b, 10) ^ BitOperations.RotateLeft(b, 18) ^ BitOperations.RotateLeft(b, 24));
                }
            }
            BinaryPrimitives.WriteUInt32BigEndian(output[..4], x[35]);
            BinaryPrimitives.WriteUInt32BigEndian(output.Slice(4, 4), x[34]);
            BinaryPrimitives.WriteUInt32BigEndian(output.Slice(8, 4), x[33]);
            BinaryPrimitives.WriteUInt32BigEndian(output.Slice(12, 4), x[32]);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(x));
        }
    }

    private static uint Tau(uint a)
    {
        uint b0 = SBox[(int)((a >> 24) & 0xff)];
        uint b1 = SBox[(int)((a >> 16) & 0xff)];
        uint b2 = SBox[(int)((a >> 8) & 0xff)];
        uint b3 = SBox[(int)(a & 0xff)];
        return (b0 << 24) | (b1 << 16) | (b2 << 8) | b3;
    }

    private static uint Ck(int i)
    {
        uint v = 0;
        for (var j = 0; j < 4; j++) v = (v << 8) | (uint)((4 * i + j) * 7 & 0xff);
        return v;
    }
}

/// <summary>Input budget for the bounded SM4 primitive; each over-limit input is explicitly refused.</summary>
public sealed record Sm4Limits(long MaxInputBytes = 16 * 1024 * 1024);