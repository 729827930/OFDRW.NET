using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Ofdrw.Writer;

/// <summary>Minimal managed RGB8/RGBA8 PNG encoder. No third-party codec, color management, or image decoding.</summary>
public static class PngEncoder
{
    public static byte[] EncodeRgb(int width, int height, ReadOnlySpan<byte> pixels) => Encode(width,height,pixels,3);
    public static byte[] EncodeRgba(int width, int height, ReadOnlySpan<byte> pixels) => Encode(width,height,pixels,4);
    /// <summary>RGB8 with isotropic pHYs density in pixels per metre (unit=1).</summary>
    public static byte[] EncodeRgb(int width,int height,ReadOnlySpan<byte> pixels,uint pixelsPerMeter)
    {if(pixelsPerMeter==0)throw new ArgumentOutOfRangeException(nameof(pixelsPerMeter));return Encode(width,height,pixels,3,pixelsPerMeter);}
    private static byte[] Encode(int width, int height, ReadOnlySpan<byte> pixels, int channels,uint? pixelsPerMeter=null)
    {
        if (width <= 0 || height <= 0 || (long)width * height > 16 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(width), "PNG dimensions must be positive and at most 16M pixels.");
        if (pixels.Length != (long)width * height * channels) throw new ArgumentException("RGB buffer length must equal width * height * channels.", nameof(pixels));
        using var output = new MemoryStream();
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)height);
        header[8] = 8; header[9] = channels==3?(byte)2:(byte)6; // 8 bits per channel, truecolor RGB.
        Chunk(output, "IHDR", header);
        if(pixelsPerMeter is{}density)
        {
            Span<byte> physical=stackalloc byte[9];BinaryPrimitives.WriteUInt32BigEndian(physical,density);BinaryPrimitives.WriteUInt32BigEndian(physical[4..],density);physical[8]=1;Chunk(output,"pHYs",physical);
        }
        using var data = new MemoryStream();
        using (var zlib = new ZLibStream(data, CompressionLevel.Optimal, true))
            for (var row = 0; row < height; row++)
            {
                zlib.WriteByte(0); // PNG filter None.
                zlib.Write(pixels.Slice(row * width * channels, width * channels));
            }
        Chunk(output, "IDAT", data.ToArray());
        Chunk(output, "IEND", []);
        return output.ToArray();
    }

    private static void Chunk(Stream target, string type, ReadOnlySpan<byte> payload)
    {
        Span<byte> integer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(integer, (uint)payload.Length);
        target.Write(integer);
        var kind = Encoding.ASCII.GetBytes(type);
        target.Write(kind); target.Write(payload);
        uint crc = uint.MaxValue;
        foreach (var value in kind) crc = UpdateCrc(crc, value);
        foreach (var value in payload) crc = UpdateCrc(crc, value);
        BinaryPrimitives.WriteUInt32BigEndian(integer, ~crc);
        target.Write(integer);
    }

    private static uint UpdateCrc(uint crc, byte value)
    {
        crc ^= value;
        for (var bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xedb88320u);
        return crc;
    }
}
