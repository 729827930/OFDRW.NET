using System.Buffers.Binary;

namespace Ofdrw.Imaging;

/// <summary>Bounded JPEG marker/metadata validation for PDF DCT passthrough. Does not decode entropy/IDCT pixels.</summary>
public sealed record JpegImageInfo(int Width,int Height,int Components,int? ColorTransform,IccRgbProfile? Profile=null)
{
    public static JpegImageInfo Read(ReadOnlySpan<byte> bytes)=>ReadCore(bytes,false).Info;
    internal static (JpegImageInfo Info,int Orientation,int ValueOffset,bool Little) ReadForOrientation(ReadOnlySpan<byte> bytes)=>ReadCore(bytes,true);
    private static (JpegImageInfo Info,int Orientation,int ValueOffset,bool Little) ReadCore(ReadOnlySpan<byte> bytes,bool allowOrientation)
    {
        if(bytes.Length<4||bytes.Length>32*1024*1024||bytes[0]!=255||bytes[1]!=216)throw new InvalidDataException("Invalid/bounded JPEG SOI.");
        var at=2;var width=0;var height=0;var components=0;var progressive=false;var scans=0;var markers=0;int? adobe=null;var rgbIds=false;byte[] ids=[];byte[] quantSelectors=[];var quant=new HashSet<int>();var huffman=new HashSet<(int Class,int Id)>();var scanned=new HashSet<byte>();
        var icc=new SortedDictionary<int,byte[]>();var iccCount=0;var iccBytes=0;var exifSeen=false;var orientation=1;var valueOffset=-1;var little=false;
        while(at<bytes.Length)
        {
            if(++markers>65536)throw new InvalidDataException("JPEG marker limit exceeded.");
            if(bytes[at++]!=255)throw new InvalidDataException("Expected JPEG marker.");while(at<bytes.Length&&bytes[at]==255)at++;
            if(at>=bytes.Length)throw new InvalidDataException("Truncated JPEG marker.");var marker=bytes[at++];
            if(marker==217)
            {
                if(scans==0||width==0||at!=bytes.Length||scanned.Count!=components)throw new InvalidDataException("Invalid/trailing JPEG EOI.");
                IccRgbProfile? profile=null;
                if(iccCount>0)
                {
                    if(icc.Count!=iccCount)throw new InvalidDataException("Incomplete JPEG ICC segment sequence.");if(components!=3)throw new NotSupportedException("JPEG ICC supports RGB profiles with3 image components only.");
                    var joined=new byte[iccBytes];var offset=0;foreach(var part in icc.Values){part.CopyTo(joined,offset);offset+=part.Length;}profile=IccRgbProfile.Load(joined);
                }
                return (new(width,height,components,components==1?null:adobe??(rgbIds?0:1),profile),orientation,valueOffset,little);
            }
            if(marker is 0 or 216 or 1 or >=208 and <=215)throw new InvalidDataException("Unexpected standalone JPEG marker.");
            if(at+2>bytes.Length)throw new InvalidDataException("Truncated JPEG segment.");var length=BinaryPrimitives.ReadUInt16BigEndian(bytes[at..]);if(length<2||length>bytes.Length-at)throw new InvalidDataException("Invalid JPEG segment extent.");var dataAt=at+2;var data=bytes.Slice(dataAt,length-2);at+=length;
            if(marker is >=192 and <=207 && marker is not (196 or 200 or 204))
            {
                if(marker is not (192 or 194))throw new NotSupportedException("PDF JPEG passthrough supports baseline/progressive Huffman DCT only.");
                if(width!=0||data.Length<6||data[0]!=8)throw new InvalidDataException("Invalid/duplicate JPEG frame or sample precision.");height=BinaryPrimitives.ReadUInt16BigEndian(data[1..]);width=BinaryPrimitives.ReadUInt16BigEndian(data[3..]);components=data[5];progressive=marker==194;
                if(width==0||height==0||(long)width*height>16*1024*1024)throw new InvalidDataException("JPEG pixel limit exceeded.");
                if(components is not (1 or 3))throw new NotSupportedException("JPEG CMYK/YCCK and other channel counts are unsupported.");
                if(data.Length!=6+components*3)throw new InvalidDataException("Invalid JPEG frame component extent.");ids=new byte[components];quantSelectors=new byte[components];
                for(var i=0;i<components;i++){var p=6+i*3;ids[i]=data[p];quantSelectors[i]=data[p+2];if(data[p+1]>>4 is <1 or >4 ||(data[p+1]&15)is <1 or >4 ||data[p+2]>3)throw new InvalidDataException("Invalid JPEG frame sampling/quantization selector.");}
                if(ids.Distinct().Count()!=ids.Length)throw new InvalidDataException("Duplicate JPEG frame component.");rgbIds=ids.AsSpan().SequenceEqual("RGB"u8);
            }
            else if(marker==219)
            {
                var p=0;while(p<data.Length)
                {
                    var info=data[p++];var precision=info>>4;var id=info&15;var count=precision==0?64:128;
                    if(precision!=0)throw new NotSupportedException("16-bit JPEG quantization is unsupported with8-bit samples.");
                    if(id>3||count>data.Length-p)throw new InvalidDataException("Invalid JPEG DQT table extent/selector.");
                    for(var i=0;i<64;i++)if((precision==0?data[p+i]:BinaryPrimitives.ReadUInt16BigEndian(data[(p+i*2)..]))==0)throw new InvalidDataException("JPEG quantization value cannot be zero.");
                    p+=count;quant.Add(id);
                }
                if(data.Length==0)throw new InvalidDataException("Empty JPEG DQT.");
            }
            else if(marker==196)
            {
                var p=0;while(p<data.Length)
                {
                    if(data.Length-p<17)throw new InvalidDataException("Truncated JPEG DHT.");var info=data[p++];var kind=info>>4;var id=info&15;var total=0;var slots=1;
                    if(kind>1||id>3)throw new InvalidDataException("Invalid JPEG Huffman selector.");
                    for(var i=0;i<16;i++){var count=data[p++];total+=count;slots=slots*2-count;if(slots<0)throw new InvalidDataException("Oversubscribed JPEG Huffman codes.");}
                    if(total==0||total>256||total>data.Length-p||slots==0)throw new InvalidDataException("Invalid JPEG Huffman symbol count/code tree.");
                    p+=total;huffman.Add((kind,id));
                }
                if(data.Length==0)throw new InvalidDataException("Empty JPEG DHT.");
            }
            else if(marker==218)
            {
                if(width==0||data.Length<4||data[0]<1||data[0]>components||data.Length!=1+data[0]*2+3)throw new InvalidDataException("Invalid JPEG SOS.");
                if(++scans>1024)throw new InvalidDataException("JPEG scan limit exceeded.");var used=new HashSet<byte>();
                for(var i=0;i<data[0];i++)
                {
                    var id=data[1+i*2];var tables=data[2+i*2];var component=Array.IndexOf(ids,id);
                    if(component<0||!used.Add(id)||tables>>4>3||(tables&15)>3)throw new InvalidDataException("Invalid JPEG scan component/table selector.");
                    if(!quant.Contains(quantSelectors[component]))throw new InvalidDataException("JPEG scan references a missing quantization table.");
                    if((!progressive||data[^3]==0&&data[^1]>>4==0)&&!huffman.Contains((0,tables>>4)) || (!progressive||data[^3]>0)&&!huffman.Contains((1,tables&15)))throw new InvalidDataException("JPEG scan references a missing Huffman table.");scanned.Add(id);
                }
                if(progressive&&(data[^3]>data[^2]||data[^2]>63||data[^3]==0&&data[^2]!=0||data[^3]>0&&data[0]!=1||data[^1]>>4>13||(data[^1]&15)>13))throw new InvalidDataException("Invalid progressive JPEG spectral scan.");
                if(!progressive&&(data[^3]!=0||data[^2]!=63||data[^1]!=0))throw new InvalidDataException("Invalid baseline JPEG spectral scan.");
                var found=false;var entropy=0;
                while(at<bytes.Length)
                {
                    if(bytes[at++]!=255){entropy++;continue;}var first=at-1;while(at<bytes.Length&&bytes[at]==255)at++;
                    if(at>=bytes.Length)throw new InvalidDataException("Truncated JPEG entropy marker.");var code=bytes[at++];
                    if(code==0){entropy++;continue;}if(code is >=208 and <=215)continue;at=first;found=true;break;
                }
                if(!found||entropy==0)throw new InvalidDataException("JPEG entropy is empty or lacks terminating marker.");
            }
            else if(marker==225 && data.StartsWith("Exif\0\0"u8))
            {
                if(allowOrientation&&exifSeen)throw new NotSupportedException("Multiple JPEG Exif APP1 declarations are ambiguous for explicit orientation.");
                exifSeen=true;var metadata=Exif(data[6..],allowOrientation);orientation=metadata.Orientation;little=metadata.Little;
                valueOffset=metadata.Offset<0?-1:checked(dataAt+6+metadata.Offset);
            }
            else if(marker==226 && data.StartsWith("ICC_PROFILE\0"u8))
            {
                if(data.Length<=14||data[13]==0||data[12]==0||data[12]>data[13]||iccCount>0&&iccCount!=data[13])throw new InvalidDataException("Invalid JPEG ICC segment sequence/count.");
                iccCount=data[13];if(data.Length-14>IccRgbProfile.MaxBytes-iccBytes)throw new InvalidDataException("JPEG ICC profile byte limit exceeded.");iccBytes+=data.Length-14;
                if(!icc.TryAdd(data[12],data[14..].ToArray()))throw new InvalidDataException("Duplicate JPEG ICC segment.");
            }
            else if(marker==238 && data.StartsWith("Adobe"u8))
            {
                if(data.Length!=12||data[11]>1)throw new NotSupportedException("Unsupported Adobe JPEG color transform.");adobe=data[11];
            }
            else if(marker==204)throw new NotSupportedException("Arithmetic JPEG coding is unsupported.");
        }
        throw new InvalidDataException("JPEG lacks EOI.");
    }
    private static (int Orientation,int Offset,bool Little) Exif(ReadOnlySpan<byte> data,bool allowOrientation)
    {
        if(data.Length<8||!(data[..2].SequenceEqual("II"u8)||data[..2].SequenceEqual("MM"u8)))throw new InvalidDataException("Invalid JPEG Exif byte order.");
        var bytes=data.ToArray();var little=data[0]==73;var orientation=1;var orientationOffset=-1;var entries=0;
        void Need(int at,int n){if(at<0||n<0||(long)at+n>bytes.Length)throw new InvalidDataException("JPEG Exif offset out of range.");}
        ushort U16(int at){Need(at,2);return little?BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at)):BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at));}
        uint U32(int at){Need(at,4);return little?BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at)):BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at));}
        if(U16(2)!=42)throw new InvalidDataException("Invalid JPEG Exif TIFF magic.");var visited=new HashSet<int>();
        void Ifd(uint value,int depth)
        {
            if(value>int.MaxValue||depth>2||!visited.Add((int)value))throw new InvalidDataException("JPEG Exif directory cycle/depth.");var at=(int)value;var count=U16(at);if(count>1024)throw new InvalidDataException("JPEG Exif directory limit exceeded.");Need(at+2,count*12+4);
            if(allowOrientation&&(entries+=count)>1024)throw new InvalidDataException("JPEG Exif aggregate directory entry limit exceeded.");
            for(var i=0;i<count;i++)
            {
                var r=at+2+i*12;var tag=U16(r);var type=U16(r+2);var n=U32(r+4);
                if(tag==274)
                {
                    if(type!=3||n!=1)throw new InvalidDataException("Invalid JPEG Exif orientation.");var v=U16(r+8);
                    if(!allowOrientation){if(v!=1)throw new NotSupportedException("JPEG Exif orientation other than1 is unsupported.");}
                    else
                    {
                        if(depth!=0||orientationOffset>=0)throw new NotSupportedException("JPEG Exif orientation must be a single IFD0 field.");
                        if(v is<1 or>8)throw new InvalidDataException("JPEG Exif orientation must be1..8.");orientation=v;orientationOffset=r+8;
                    }
                }
                if(tag==0x8769){if(type!=4||n!=1)throw new InvalidDataException("Invalid JPEG Exif subdirectory.");Ifd(U32(r+8),depth+1);}
                if(tag==0xa001&&(type!=3||n!=1||U16(r+8)!=1))throw new NotSupportedException("JPEG Exif color space other than sRGB is unsupported.");
            }
        }
        Ifd(U32(4),0);return(orientation,orientationOffset,little);
    }
}
