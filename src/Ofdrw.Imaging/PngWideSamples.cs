using System.Buffers.Binary;

namespace Ofdrw.Imaging;

public sealed partial record PngImage
{
    // Preserve the previous worst-case4M-pixel RGBA8 scanline envelopes even for16-bit input.
    // These are array-byte bounds, not whole-process RSS or exact CPU-work measurements.
    private static void AdmitWideScanlines(long raw,long decoded)
    {
        if(raw>20L*1024*1024||decoded>16L*1024*1024)
            throw new InvalidDataException("PNG16 scanline raw/decoded buffers exceed existing20/16MiB envelope before inflate.");
    }
    private static void WidePixel(ReadOnlySpan<byte> pixel,int type,byte[]? transparency,Span<byte> rgba)
    {
        var gray=type is 0 or 4;var red=BinaryPrimitives.ReadUInt16BigEndian(pixel);var green=gray?red:BinaryPrimitives.ReadUInt16BigEndian(pixel[2..]);var blue=gray?red:BinaryPrimitives.ReadUInt16BigEndian(pixel[4..]);
        // W3C decoder recommendations permit dropping the low byte for display. Match tRNS
        // in ORIGINAL16-bit samples before this lossy display reduction. Alpha follows
        // the same explicit high-byte policy, retaining straight (unassociated) RGB.
        // No gamma, premultiplication or full16-bit precision is inferred.
        rgba[0]=(byte)(red>>8);rgba[1]=(byte)(green>>8);rgba[2]=(byte)(blue>>8);rgba[3]=type is 4 or 6?(byte)(BinaryPrimitives.ReadUInt16BigEndian(pixel[(gray?2:6)..])>>8):(byte)255;
        if(transparency is not null&&red==BinaryPrimitives.ReadUInt16BigEndian(transparency)
            &&(type==0||green==BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(2))&&blue==BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(4))))rgba[3]=0;
    }
}
