using System.Buffers.Binary;
using System.Text;

namespace Ofdrw.Packaging;

/// <summary>Default preserves the existing UTF8 reader. Gbk explicitly selects strict legacy
/// two-byte GBK (CP936 mapping) for unflagged names only; EFS names remain strict UTF8.</summary>
public enum PackageEntryNameEncoding { Default=0, Gbk=1 }

internal sealed class ZipEntryNames
{
    private readonly Encoding? legacy;
    private static readonly Encoding StrictUtf8=new UTF8Encoding(false,true);
    internal ZipEntryNames(PackageEntryNameEncoding mode)
    {
        if(!Enum.IsDefined(mode))throw new ArgumentOutOfRangeException(nameof(mode));
        if(mode==PackageEntryNameEncoding.Gbk)
            legacy=CodePagesEncodingProvider.Instance.GetEncoding(936,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback)
                ??throw new NotSupportedException("GBK code page936 is unavailable.");
    }
    internal Encoding? ArchiveEncoding=>legacy;
    internal string Decode(ReadOnlySpan<byte> raw,ushort flags)
    {
        // Keep the original default behavior exactly, including its existing fallback policy.
        if(legacy is null)return Encoding.UTF8.GetString(raw);
        if((flags&0x800)==0)
        {
            // Exclude Windows936's single-byte0x80 extension and GB18030 four-byte sequences.
            for(var i=0;i<raw.Length;i++)
            {
                var b=raw[i];if(b<128)continue;
                if(b is<0x81 or>0xfe||++i>=raw.Length||raw[i]is<0x40 or>0xfe||raw[i]==0x7f)
                    throw new InvalidDataException("Invalid bounded GBK ZIP entry name byte sequence.");
            }
        }
        try{return((flags&0x800)!=0?StrictUtf8:legacy).GetString(raw);}
        catch(DecoderFallbackException e){throw new InvalidDataException("Invalid ZIP entry name for selected encoding.",e);}
    }
    internal void ValidateExtra(ReadOnlySpan<byte> extra)
    {
        if(legacy is null)return;
        for(var at=0;at<extra.Length;)
        {
            if(extra.Length-at<4)throw new InvalidDataException("Truncated ZIP extra field header.");
            var id=BinaryPrimitives.ReadUInt16LittleEndian(extra[at..]);var n=BinaryPrimitives.ReadUInt16LittleEndian(extra[(at+2)..]);at+=4;
            if(n>extra.Length-at)throw new InvalidDataException("Truncated ZIP extra field payload.");
            if(id==0x7075)throw new NotSupportedException("Explicit GBK reading refuses alternate Unicode Path extra fields; no ambiguous filename precedence.");
            at+=n;
        }
    }
}
