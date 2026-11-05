using System.Buffers.Binary;
using System.IO.Compression;

namespace Ofdrw.Imaging;

public sealed partial record PngImage
{
    private static IccRgbProfile ReadIcc(ReadOnlySpan<byte> chunk)
    {
        var end=chunk.IndexOf((byte)0);
        if(end is <1 or >79||end+2>=chunk.Length||chunk[end+1]!=0)
            throw new InvalidDataException("PNG iCCP requires a1..79 byte keyword and compression method0.");
        for(var i=0;i<end;i++)
        {
            var c=chunk[i];
            if(!(c is >=32 and <=126 or >=161)||c==32&&(i==0||i==end-1||chunk[i-1]==32))
                throw new InvalidDataException("Invalid PNG iCCP keyword.");
        }
        var compressed=chunk[(end+2)..];
        if(compressed.Length>IccRgbProfile.MaxBytes+65536)
            throw new InvalidDataException("PNG compressed ICC byte budget exceeded.");
        // Read only the declared ICC length before allocating its bounded destination.
        // The exact inflater then validates every output byte, checksum and stream end;
        // BCL read-ahead is not used as evidence that the compressed input was consumed.
        Span<byte> header=stackalloc byte[4];
        using(var input=new MemoryStream(compressed.ToArray(),false))
        using(var z=new ZLibStream(input,CompressionMode.Decompress))z.ReadExactly(header);
        var length=BinaryPrimitives.ReadUInt32BigEndian(header);
        if(length is <132 or >IccRgbProfile.MaxBytes)
            throw new InvalidDataException("PNG ICC declared length is outside132..1MiB.");
        var bytes=new byte[(int)length];long work=ZlibInflater.Workspace.AllocationWork;
        try { ZlibInflater.Inflate(compressed,bytes,new ZlibInflater.Workspace(),ref work,64L*1024*1024); }
        catch(InvalidDataException e){throw new InvalidDataException("Invalid or over-budget PNG ICC zlib stream.",e);}
        // This bounded implementation always uses relative colorimetric conversion.
        // Do not silently replace the profile's requested perceptual/absolute intent.
        if(BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(64))!=1)
            throw new NotSupportedException("PNG ICC currently requires relative colorimetric rendering intent1.");
        return IccRgbProfile.Load(bytes);
    }
}
