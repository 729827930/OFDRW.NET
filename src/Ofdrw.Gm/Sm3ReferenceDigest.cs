using System.Buffers.Binary;
using System.Numerics;

namespace Ofdrw.Tool;

/// <summary>Managed SM3 (GB/T 32905) hash primitive. Independently implemented from the specification;
/// no native provider. Used by the bounded package-reference comparer, the SM2 signature/encryption
/// primitives and the GB/T 35275 SignedData verification container. Performs no certificate/key
/// operations, signing or signature verification.</summary>
public static class Sm3ReferenceDigest
{
    /// <summary>Compute the 32-byte SM3 digest of <paramref name="data"/>.</summary>
    public static byte[] HashData(ReadOnlySpan<byte> data)
    {
        Span<uint> state = stackalloc uint[]
        {
            0x7380166f, 0x4914b2b9, 0x172442d7, 0xda8a0600,
            0xa96f30bc, 0x163138aa, 0xe38dee4d, 0xb0fb0e4e
        };
        Span<uint> words = stackalloc uint[68];
        var offset = 0;
        while (data.Length - offset >= 64)
        {
            Compress(data.Slice(offset, 64), state, words);
            offset += 64;
        }

        Span<byte> tail = stackalloc byte[128];
        tail.Clear();
        var remainder = data.Length - offset;
        data[offset..].CopyTo(tail);
        tail[remainder] = 0x80;
        var paddedBytes = remainder < 56 ? 64 : 128;
        BinaryPrimitives.WriteUInt64BigEndian(tail.Slice(paddedBytes - 8, 8), (ulong)data.Length * 8);
        Compress(tail[..64], state, words);
        if (paddedBytes == 128) Compress(tail[64..], state, words);
        var digest = new byte[32];
        for (var i = 0; i < state.Length; i++)
            BinaryPrimitives.WriteUInt32BigEndian(digest.AsSpan(i * 4, 4), state[i]);
        return digest;
    }

    private static uint P0(uint x) => x ^ BitOperations.RotateLeft(x, 9) ^ BitOperations.RotateLeft(x, 17);
    private static uint P1(uint x) => x ^ BitOperations.RotateLeft(x, 15) ^ BitOperations.RotateLeft(x, 23);

    private static void Compress(ReadOnlySpan<byte> block, Span<uint> state, Span<uint> words)
    {
        for (var j = 0; j < 16; j++) words[j] = BinaryPrimitives.ReadUInt32BigEndian(block.Slice(j * 4, 4));
        for (var j = 16; j < 68; j++)
            words[j] = P1(words[j - 16] ^ words[j - 9] ^ BitOperations.RotateLeft(words[j - 3], 15))
                ^ BitOperations.RotateLeft(words[j - 13], 7) ^ words[j - 6];
        var a = state[0]; var b = state[1]; var c = state[2]; var d = state[3];
        var e = state[4]; var f = state[5]; var g = state[6]; var h = state[7];
        unchecked
        {
            for (var j = 0; j < 64; j++)
            {
                var a12 = BitOperations.RotateLeft(a, 12);
                var constant = j < 16 ? 0x79cc4519u : 0x7a879d8au;
                var ss1 = BitOperations.RotateLeft(a12 + e + BitOperations.RotateLeft(constant, j), 7);
                var ss2 = ss1 ^ a12;
                var ff = j < 16 ? a ^ b ^ c : (a & b) | (a & c) | (b & c);
                var gg = j < 16 ? e ^ f ^ g : (e & f) | (~e & g);
                var tt1 = ff + d + ss2 + (words[j] ^ words[j + 4]);
                var tt2 = gg + h + ss1 + words[j];
                d = c; c = BitOperations.RotateLeft(b, 9); b = a; a = tt1;
                h = g; g = BitOperations.RotateLeft(f, 19); f = e; e = P0(tt2);
            }
        }
        state[0] ^= a; state[1] ^= b; state[2] ^= c; state[3] ^= d;
        state[4] ^= e; state[5] ^= f; state[6] ^= g; state[7] ^= h;
    }
}
