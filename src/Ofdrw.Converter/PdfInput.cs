using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Ofdrw.Converter;

public sealed record PdfInputLimits(int MaxBytes=64*1024*1024,int MaxPages=4096,int MaxObjects=200000,int MaxDepth=64,long MaxStreamBytes=32*1024*1024);

public sealed record PdfPageInfo(int PageNumber,double Width,double Height,long ContentBytes,int ContentStreams,bool FlateDecoded,IReadOnlyList<string> Filters);

/// <summary>Bounded, read-only structural probe for classic-text PDF input. This first stage reports
/// page count/MediaBox/decoded content sizes and filter names, never executes actions, never supports
/// encryption/signatures/object or xref streams, and does not claim text extraction or PDF→OFD conversion.</summary>
public sealed record PdfDocumentInfo(string HeaderVersion,int PageCount,bool Encrypted,bool TextExtractionSupported,
    IReadOnlyList<PdfPageInfo> Pages);

public static class PdfInput
{
    internal static PdfReader OpenReader(ReadOnlySpan<byte> pdf,PdfInputLimits limits,out List<PdfDict> pageDicts)
    {
        if(pdf.Length<16||pdf.Length>limits.MaxBytes)throw new InvalidDataException("PDF input byte limit exceeded or truncated.");
        var header=Encoding.ASCII.GetString(pdf[..Math.Min(1024,pdf.Length)]);var start=header.IndexOf("%PDF-",StringComparison.Ordinal);
        if(start<0||start>1024||header.Length<start+8)throw new InvalidDataException("PDF header is missing.");
        var reader=new PdfReader(pdf.ToArray(),limits);
        if(reader.Trailer.ContainsKey("Encrypt"))throw new NotSupportedException("Encrypted PDF input is unsupported.");
        if(reader.Trailer.TryGetValue("Type",out var trailerType)&&trailerType is PdfName{Value:"XRef"})throw new NotSupportedException("PDF xref streams are unsupported.");
        var root=reader.Resolve(reader.Trailer["Root"]) as PdfDict??throw new InvalidDataException("PDF trailer has no dictionary Root.");
        var pageTree=reader.Resolve(root["Pages"]) as PdfDict??throw new InvalidDataException("PDF catalog has no Pages dictionary.");
        pageDicts=[];reader.WalkPages(pageTree,new HashSet<int>(),new List<double?>(),[],pageDicts);return reader;
    }
    public static PdfDocumentInfo Inspect(ReadOnlySpan<byte> pdf,PdfInputLimits? limits=null)
    {
        limits??=new();if(pdf.Length<16||pdf.Length>limits.MaxBytes)throw new InvalidDataException("PDF input byte limit exceeded or truncated.");
        var header=Encoding.ASCII.GetString(pdf[..Math.Min(1024,pdf.Length)]);var start=header.IndexOf("%PDF-",StringComparison.Ordinal);
        if(start<0||start>1024||header.Length<start+8)throw new InvalidDataException("PDF header is missing.");
        var version=header.Substring(start+5,3);if(version.Length<3||!char.IsDigit(version[0])||version[1]!='.'||!char.IsDigit(version[2]))throw new InvalidDataException("PDF version is malformed.");
        var reader=new PdfReader(pdf.ToArray(),limits);
        if(reader.Trailer.ContainsKey("Encrypt"))throw new NotSupportedException("Encrypted PDF input is unsupported.");
        if(reader.Trailer.TryGetValue("Type",out var trailerType)&&trailerType is PdfName{Value:"XRef"})throw new NotSupportedException("PDF xref streams are unsupported.");
        var pages=reader.Resolve(reader.Trailer["Root"]) as PdfDict??throw new InvalidDataException("PDF trailer has no dictionary Root.");
        var pageTree=reader.Resolve(pages["Pages"]) as PdfDict??throw new InvalidDataException("PDF catalog has no Pages dictionary.");
        var result=new List<PdfPageInfo>();reader.WalkPages(pageTree,new HashSet<int>(),new List<double?>(),result);
        return new(version,result.Count,false,false,result.AsReadOnly());
    }
}

internal interface IPdfObject { }
internal sealed record PdfName(string Value):IPdfObject;
internal sealed record PdfNumber(double Value):IPdfObject;
internal sealed record PdfString(byte[] Bytes):IPdfObject;
internal sealed record PdfArray(IReadOnlyList<IPdfObject> Items):IPdfObject;
internal sealed record PdfRef(int Number,int Generation):IPdfObject;
internal sealed class PdfDict:Dictionary<string,IPdfObject>,IPdfObject{ }
internal sealed record PdfStream(PdfDict Dict,byte[] Data):IPdfObject;
internal sealed record PdfBool(bool Value):IPdfObject;
internal sealed record PdfNull:IPdfObject;

internal sealed class PdfReader
{
    private readonly byte[] data;private readonly PdfInputLimits limits;private readonly Dictionary<int,(long Offset,int Generation)> xref=[];private readonly Dictionary<int,IPdfObject> cache=[];private int objects;
    internal PdfDict Trailer{get;}

    internal PdfReader(byte[] data,PdfInputLimits limits)
    {
        this.data=data;this.limits=limits;
        var tail=Encoding.ASCII.GetString(data,Math.Max(0,data.Length-2048),Math.Min(2048,data.Length));
        var marker=tail.LastIndexOf("startxref",StringComparison.Ordinal);if(marker<0)throw new NotSupportedException("PDF without a classic xref table is unsupported.");
        var numberStart=marker+9;var numberEnd=numberStart;while(numberEnd<tail.Length&&char.IsWhiteSpace(tail[numberEnd]))numberEnd++;
        var end=numberEnd;while(end<tail.Length&&char.IsDigit(tail[end]))end++;
        if(end==numberEnd||!long.TryParse(tail.AsSpan(numberEnd,end-numberEnd),NumberStyles.None,CultureInfo.InvariantCulture,out var xrefOffset))throw new NotSupportedException("PDF startxref is malformed or uses an xref stream.");
        if(xrefOffset<0||xrefOffset+4>data.Length)throw new InvalidDataException("PDF xref offset is outside the file.");
        var start=(int)xrefOffset;var p=new Cursor(data,start);p.SkipWhite();
        if(!p.TryLiteral("xref"))throw new NotSupportedException("PDF xref streams/cross-reference streams are unsupported.");
        Trailer=ReadXrefAndTrailer(p);
    }

    private PdfDict ReadXrefAndTrailer(Cursor p)
    {
        while(true)
        {
            p.SkipWhite();if(p.TryLiteral("trailer"))break;
            var first=p.ReadInteger();var count=p.ReadInteger();if(first<0||count<0||count>limits.MaxObjects||first+count>limits.MaxObjects)throw new InvalidDataException("PDF xref subsection is invalid.");
            for(var i=0;i<count;i++)
            {
                p.SkipWhite();var offset=p.ReadInteger();var generation=p.ReadInteger();var status=p.ReadKeyword();
                if(status=="n"){if(offset<0||offset>data.Length)throw new InvalidDataException("PDF xref offset is outside the file.");xref[first+i]=(offset,generation);}
                else if(status!="f")throw new InvalidDataException("PDF xref entry status is invalid.");
            }
        }
        var trailer=ParseDictAt(p);
        if(trailer.TryGetValue("Prev",out var previous)&&previous is PdfNumber{Value:>0}prevOffset)
        {
            if(xref.Count>limits.MaxObjects)throw new InvalidDataException("PDF xref object limit exceeded.");
            var old=PrevOffset(prevOffset.Value);if(old<0||old>=data.Length)throw new InvalidDataException("PDF /Prev xref offset is invalid.");
            var p2=new Cursor(data,(int)old);p2.SkipWhite();if(!p2.TryLiteral("xref"))throw new NotSupportedException("PDF xref streams are unsupported.");ReadXrefChain(p2);
        }
        return trailer;
    }
    private static long PrevOffset(double value)=>value is <0 or >int.MaxValue?throw new InvalidDataException("PDF /Prev offset is invalid."):(long)value;
    private void ReadXrefChain(Cursor p)
    {
        while(true)
        {
            p.SkipWhite();if(p.TryLiteral("trailer"))break;
            var first=p.ReadInteger();var count=p.ReadInteger();if(first<0||count<0||first+count>limits.MaxObjects)throw new InvalidDataException("PDF xref subsection is invalid.");
            for(var i=0;i<count;i++){p.SkipWhite();var offset=p.ReadInteger();var generation=p.ReadInteger();var status=p.ReadKeyword();if(status=="n"&&!(first+i<xref.Keys.Count))xref[first+i]=(offset,generation);}
        }
    }

    internal IPdfObject Resolve(IPdfObject value)
    {
        for(var depth=0;depth<32;depth++)
        {
            if(value is not PdfRef reference)return value;
            if(cache.TryGetValue(reference.Number,out var cached)){value=cached;continue;}
            if(!xref.TryGetValue(reference.Number,out var entry))throw new InvalidDataException("PDF indirect object is missing from xref.");
            if(entry.Generation!=reference.Generation)throw new InvalidDataException("PDF indirect object generation differs from xref.");
            if(++objects>limits.MaxObjects)throw new InvalidDataException("PDF object limit exceeded.");
            var p=new Cursor(data,(int)entry.Offset);p.SkipWhite();var number=p.ReadInteger();var generation=p.ReadInteger();if(number!=reference.Number||generation!=reference.Generation)throw new InvalidDataException("PDF indirect object header does not match xref.");p.SkipWhite();if(!p.TryLiteral("obj"))throw new InvalidDataException("PDF indirect object marker is missing.");
            var parsed=ParseObjectAt(p);
            if(parsed is PdfDict streamDict&&TryStream(p,streamDict,out var stream))parsed=stream;
            cache[number]=parsed;value=parsed;
        }
        throw new InvalidDataException("PDF indirect reference depth exceeded.");
    }

    private bool TryStream(Cursor p,PdfDict dict,out PdfStream stream)
    {
        stream=null!;p.SkipWhite();if(!p.TryLiteral("stream"))return false;p.SkipEol();
        if(!dict.TryGetValue("Length",out var lengthObject))throw new InvalidDataException("PDF stream has no Length.");
        var resolved=Resolve(lengthObject);if(resolved is not PdfNumber{Value:>=0}lengthNumber)throw new InvalidDataException("PDF stream Length is not a non-negative number.");
        if(lengthNumber.Value>limits.MaxStreamBytes)throw new InvalidDataException("PDF stream byte limit exceeded.");var length=(int)lengthNumber.Value;
        if(p.Position+length>data.Length)throw new InvalidDataException("PDF stream exceeds the file.");
        var bytes=data.AsSpan(p.Position,length).ToArray();p.Advance(length);p.SkipWhite();if(!p.TryLiteral("endstream"))throw new InvalidDataException("PDF stream endstream marker is missing.");stream=new PdfStream(dict,bytes);return true;
    }
    internal void WalkPages(PdfDict node,HashSet<int> seen,List<double?> inherited,List<PdfPageInfo> pages,List<PdfDict>? pageDicts=null)
    {
        seen.Add(node.GetHashCode());if(seen.Count>limits.MaxDepth*256)throw new InvalidDataException("PDF page tree limit exceeded.");
        var box=inherited;if(node.TryGetValue("MediaBox",out var media))box=ReadBox(Resolve(media));
        if(node.TryGetValue("Kids",out var kidsObj)&&Resolve(kidsObj) is PdfArray kids)
        {
            foreach(var kid in kids.Items)WalkPages(Resolve(kid) as PdfDict??throw new InvalidDataException("PDF page tree kid is not a dictionary."),seen,box,pages,pageDicts);
            return;
        }
        if(box.Count==0)throw new InvalidDataException("PDF page has no MediaBox or inherited MediaBox.");
        if(pages.Count+1>limits.MaxPages)throw new InvalidDataException("PDF page limit exceeded.");
        var streams=0;long bytes=0;var filters=new List<string>();var allFlate=true;
        if(node.TryGetValue("Contents",out var contentsObj))
        {
            var contents=Resolve(contentsObj);var list=contents is PdfArray array?array.Items:[contentsObj];
            foreach(var item in list)
            {
                if(Resolve(item) is not PdfStream stream)throw new InvalidDataException("PDF page content is not a stream.");
                streams++;var filter=FilterName(stream.Dict);byte[] streamData;
                if(filter=="FlateDecode"){streamData=Inflate(stream.Data);}
                else if(filter is null or "Identity")streamData=stream.Data;
                else throw new NotSupportedException("PDF content filter is unsupported: "+filter);
                if(!filters.Contains(filter??"Identity"))filters.Add(filter??"Identity");if(filter!="FlateDecode")allFlate=false;
                bytes=checked(bytes+streamData.Length);
            }
        }
        pageDicts?.Add(node);
        var width=box.Count>=4?Math.Abs(box[2]!.Value-box[0]!.Value):0;var height=box.Count>=4?Math.Abs(box[3]!.Value-box[1]!.Value):0;
        pages.Add(new(pages.Count+1,width,height,bytes,streams,allFlate,filters.AsReadOnly()));
    }
    internal static string? FilterName(PdfDict dict)
    {
        if(!dict.TryGetValue("Filter",out var filter))return null;
        return filter switch{PdfName name=>name.Value,PdfArray array when array.Items.Count==1&&array.Items[0] is PdfName name=>name.Value,PdfArray=>throw new NotSupportedException("PDF multi-filter content streams are unsupported."),_=>throw new InvalidDataException("PDF Filter entry is malformed.")};
    }
    private static List<double?> ReadBox(IPdfObject value)
    {
        if(value is not PdfArray array||array.Items.Count!=4)throw new InvalidDataException("PDF MediaBox must have four numbers.");
        var result=new List<double?>(4);foreach(var item in array.Items){if(item is not PdfNumber number)throw new InvalidDataException("PDF MediaBox entry is not a number.");result.Add(number.Value);}return result;
    }
    internal byte[] DecodeStream(PdfStream stream)
    {
        var filter=FilterName(stream.Dict);if(filter=="FlateDecode")return Inflate(stream.Data);if(filter is null or "Identity")return stream.Data;throw new NotSupportedException("PDF stream filter is unsupported: "+filter);
    }
    internal byte[] ReadDecodedContent(PdfDict page)
    {
        if(!page.TryGetValue("Contents",out var contentsObj))return [];
        var contents=Resolve(contentsObj);var list=contents is PdfArray array?array.Items:[contentsObj];using var output=new MemoryStream();
        foreach(var item in list)
        {
            if(Resolve(item) is not PdfStream stream)throw new InvalidDataException("PDF page content is not a stream.");
            var filter=FilterName(stream.Dict);byte[] streamData;
            if(filter=="FlateDecode")streamData=Inflate(stream.Data);
            else if(filter is null or "Identity")streamData=stream.Data;
            else throw new NotSupportedException("PDF content filter is unsupported: "+filter);
            if(output.Length+streamData.Length>limits.MaxStreamBytes)throw new InvalidDataException("PDF decoded content limit exceeded.");output.Write(streamData);
        }
        return output.ToArray();
    }
    internal PdfDict? ResourceFonts(PdfDict page)
    {
        if(!page.TryGetValue("Resources",out var resourcesObj))return null;
        if(Resolve(resourcesObj) is not PdfDict resources)throw new InvalidDataException("PDF page Resources is not a dictionary.");
        if(!resources.TryGetValue("Font",out var fontsObj))return null;
        return Resolve(fontsObj) as PdfDict??throw new InvalidDataException("PDF Resources /Font is not a dictionary.");
    }
    internal PdfDict? ResourceXObjects(PdfDict page)
    {
        if(!page.TryGetValue("Resources",out var resourcesObj))return null;
        if(Resolve(resourcesObj) is not PdfDict resources)throw new InvalidDataException("PDF page Resources is not a dictionary.");
        if(!resources.TryGetValue("XObject",out var xobj))return null;
        return Resolve(xobj) as PdfDict??throw new InvalidDataException("PDF Resources /XObject is not a dictionary.");
    }
    private byte[] Inflate(byte[] compressed)
    {
        if(compressed.LongLength>limits.MaxStreamBytes)throw new InvalidDataException("PDF compressed stream limit exceeded.");
        try
        {
            using var input=new MemoryStream(compressed);using var zlib=new ZLibStream(input,CompressionMode.Decompress);using var output=new MemoryStream();
            var buffer=new byte[8192];long total=0;int read;while((read=zlib.Read(buffer,0,buffer.Length))>0){total+=read;if(total>limits.MaxStreamBytes)throw new InvalidDataException("PDF decoded stream limit exceeded.");output.Write(buffer,0,read);}return output.ToArray();
        }
        catch(InvalidDataException){throw;}catch(Exception e){throw new InvalidDataException("PDF Flate stream is malformed.",e);}
    }

    private PdfDict ParseDictAt(Cursor p)
    {
        p.SkipWhite();if(!p.TryLiteral("<<"))throw new InvalidDataException("PDF dictionary is missing.");
        var dict=new PdfDict();while(true){p.SkipWhite();if(p.TryLiteral(">>"))return dict;var key=p.ReadName();dict[key]=ParseObjectAt(p);}
    }
    private IPdfObject ParseObjectAt(Cursor p)
    {
        p.SkipWhite();
        if(p.TryLiteral("<<")){p.MoveBack(2);return ParseDictAt(p);}
        if(p.Peek()=='[')
        {
            p.Advance(1);var items=new List<IPdfObject>();while(true){p.SkipWhite();if(p.Peek()==']'){p.Advance(1);break;}items.Add(ParseObjectAt(p));}return new PdfArray(items.AsReadOnly());
        }
        if(p.Peek()=='/')return new PdfName(p.ReadName());
        if(p.Peek()=='(')return new PdfString(p.ReadLiteralString());
        if(p.Peek()=='<')return new PdfString(p.ReadHexString());
        if(p.TryLiteral("true"))return new PdfBool(true);
        if(p.TryLiteral("false"))return new PdfBool(false);
        if(p.TryLiteral("null"))return new PdfNull();
        var first=p.ReadNumberToken();var number=ParseNumber(first);
        var save=p.Position;p.SkipWhite();
        if(p.Peek() is >= '0' and <= '9')
        {
            var second=p.ReadNumberToken();var generation=ParseNumber(second);p.SkipWhite();if(!p.TryLiteral("R")){p.Reset(save);return new PdfNumber(number);}
            if(number<0||generation<0||number>int.MaxValue||generation>int.MaxValue)throw new InvalidDataException("PDF indirect reference is out of range.");return new PdfRef((int)number,(int)generation);
        }
        p.Reset(save);return new PdfNumber(number);
    }
    private static double ParseNumber(string token)=>double.TryParse(token,NumberStyles.Float,CultureInfo.InvariantCulture,out var value)&&double.IsFinite(value)?value:throw new InvalidDataException("PDF number is malformed.");
}

internal sealed class Cursor(byte[] bytes,int initial=0)
{
    private readonly byte[] data=bytes;private int position=initial;internal int Position{get=>position;set=>position=value;}
    internal void SkipEol(){if(Position<data.Length&&data[Position]==13)Position++;if(Position<data.Length&&data[Position]==10)Position++;} 
    internal void SkipWhite(){while(position<data.Length){var b=data[position];if(b is 0 or 9 or 10 or 12 or 13 or 32)position++;else break;}}
    internal int Peek()=>position<data.Length?data[position]:-1;
    internal void Advance(int count){position=checked(position+count);}
    internal void MoveBack(int count)=>Advance(-count);
    internal void Reset(int p)=>position=p;
    internal bool TryLiteral(string literal)
    {
        if(position+literal.Length>data.Length)return false;
        for(var i=0;i<literal.Length;i++)if(data[position+i]!=literal[i])return false;
        position+=literal.Length;return true;
    }
    internal int ReadInteger()
    {
        SkipWhite();var start=position;var negative=false;if(Peek()=='-'){negative=true;position++;}
        var begin=position;while(position<data.Length&&data[position] is >= (byte)'0' and <= (byte)'9')position++;
        if(position==begin)throw new InvalidDataException($"PDF integer is malformed at byte {begin} near {Encoding.ASCII.GetString(data,begin,Math.Min(16,data.Length-begin)).Replace("\r","\\r").Replace("\n","\\n")}.");
        var value=long.Parse(Encoding.ASCII.GetString(data,begin,position-begin),NumberStyles.None,CultureInfo.InvariantCulture);return checked((int)(negative?-value:value));
    }
    internal string ReadKeyword(){SkipWhite();var start=position;while(position<data.Length&&data[position] is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z')position++;if(position==start)throw new InvalidDataException("PDF keyword is missing.");return Encoding.ASCII.GetString(data,start,position-start);}
    internal string ReadNumberToken(){var start=position;if(Peek() is '+' or '-')position++;var digits=0;while(position<data.Length){var b=data[position];if(b is >= (byte)'0' and <= (byte)'9'){digits++;position++;}else if(b=='.')position++;else break;}if(digits==0)throw new InvalidDataException("PDF number is malformed.");return Encoding.ASCII.GetString(data,start,position-start);}
    internal string ReadName(){if(Peek()!='/')throw new InvalidDataException("PDF name is missing.");position++;var start=position;while(position<data.Length&&data[position] is not (0 or 9 or 10 or 12 or 13 or 32 or (byte)'/' or (byte)'[' or (byte)']' or (byte)'<' or (byte)'>' or (byte)'(' or (byte)')' or (byte)'{' or (byte)'}'))position++;var raw=data[start..position];var name=Encoding.ASCII.GetString(raw);return name.Replace("#20"," ").Replace("#23","#");}
    internal byte[] ReadLiteralString()
    {
        if(Peek()!='(')throw new InvalidDataException("PDF literal string is missing.");position++;using var output=new MemoryStream();var depth=1;
        while(position<data.Length)
        {
            var b=data[position++];if(b=='\\'){if(position>=data.Length)break;var escaped=data[position++];switch(escaped){case (byte)'n':output.WriteByte(10);break;case (byte)'r':output.WriteByte(13);break;case (byte)'t':output.WriteByte(9);break;case (byte)'b':output.WriteByte(8);break;case (byte)'f':output.WriteByte(12);break;case (byte)'(':output.WriteByte((byte)'(');break;case (byte)')':output.WriteByte((byte)')');break;case (byte)'\\':output.WriteByte((byte)'\\');break;case (byte)'\n':break;case (byte)'\r':if(position<data.Length&&data[position]==10)position++;break;default:if(escaped is >= (byte)'0' and <= (byte)'7'){var value=0;var count=0;while(count<3&&position<data.Length&&data[position] is >= (byte)'0' and <= (byte)'7'){value=value*8+data[position++]-'0';count++;}output.WriteByte((byte)value);}else output.WriteByte(escaped);break;}continue;}
            if(b=='(')depth++;else if(b==')'){depth--;if(depth==0)break;}output.WriteByte(b);
        }
        if(depth!=0)throw new InvalidDataException("PDF literal string is unterminated.");return output.ToArray();
    }
    internal byte[] ReadHexString()
    {
        if(Peek()!='<')throw new InvalidDataException("PDF hex string is missing.");position++;var bytes=new List<byte>();var high=-1;
        while(position<data.Length){var b=data[position++];if(b=='>'){if(high>=0)bytes.Add((byte)(high<<4));return bytes.ToArray();}int value=Hex(b);if(value<0)continue;if(high<0)high=value;else{bytes.Add((byte)((high<<4)|value));high=-1;}}
        throw new InvalidDataException("PDF hex string is unterminated.");
    }
    private static int Hex(byte b)=>b switch{>= (byte)'0' and <= (byte)'9'=>b-'0',>= (byte)'a' and <= (byte)'f'=>b-'a'+10,>= (byte)'A' and <= (byte)'F'=>b-'A'+10,_=>-1};
}
