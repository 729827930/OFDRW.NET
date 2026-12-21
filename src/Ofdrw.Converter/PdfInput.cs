using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Ofdrw.Converter;

public sealed record PdfInputLimits(int MaxBytes=64*1024*1024,int MaxPages=4096,int MaxObjects=200000,int MaxDepth=64,long MaxStreamBytes=32*1024*1024)
{
    public bool AllowXRefStreams { get; init; }
    public bool AllowCropBoxAndRotate { get; init; }
    public bool AllowStandardEncryption { get; init; }
    public bool AllowOffsetStartXRef { get; init; }
    public bool LenientRecovery { get; init; }
    public string? Password { get; init; }
}

public sealed record PdfPageInfo(int PageNumber,double Width,double Height,long ContentBytes,int ContentStreams,bool FlateDecoded,IReadOnlyList<string> Filters);

/// <summary>Bounded, read-only structural probe for classic-text PDF input. This first stage reports
/// page count/MediaBox/decoded content sizes and filter names, never executes actions, never supports
/// encryption/signatures/object or xref streams, and does not claim text extraction or PDF→OFD conversion.</summary>
public sealed record PdfDocumentInfo(string HeaderVersion,int PageCount,bool Encrypted,bool TextExtractionSupported,
    IReadOnlyList<PdfPageInfo> Pages)
{
    public IReadOnlyList<string> RecoveryDiagnostics { get; init; } = [];
}

public static class PdfInput
{
    internal static PdfReader OpenReader(ReadOnlySpan<byte> pdf,PdfInputLimits limits,out List<PdfDict> pageDicts)
    {
        if(pdf.Length<16||pdf.Length>limits.MaxBytes)throw new InvalidDataException("PDF input byte limit exceeded or truncated.");
        var header=Encoding.ASCII.GetString(pdf[..Math.Min(1024,pdf.Length)]);var start=header.IndexOf("%PDF-",StringComparison.Ordinal);
        if(start<0||start>1024||header.Length<start+8)throw new InvalidDataException("PDF header is missing.");
        var reader=new PdfReader(pdf.ToArray(),limits);
        if(reader.Trailer.ContainsKey("Encrypt"))
        {
            if(!limits.AllowStandardEncryption)throw new NotSupportedException("Encrypted PDF input is unsupported.");
            reader.InitializeEncryption(limits.Password);
        }
        if(!limits.AllowXRefStreams&&reader.Trailer.TryGetValue("Type",out var trailerType)&&trailerType is PdfName{Value:"XRef"})throw new NotSupportedException("PDF xref streams are unsupported.");
        var root=reader.Resolve(reader.Trailer["Root"]) as PdfDict??throw new InvalidDataException("PDF trailer has no dictionary Root.");
        var pageTree=reader.Resolve(root["Pages"]) as PdfDict??throw new InvalidDataException("PDF catalog has no Pages dictionary.");
        pageDicts=[];reader.WalkPages(root["Pages"],new HashSet<(int,int)>(),new List<double?>(),[],pageDicts,null,0);return reader;
    }
    public static PdfDocumentInfo Inspect(ReadOnlySpan<byte> pdf,PdfInputLimits? limits=null)
    {
        limits??=new();if(pdf.Length<16||pdf.Length>limits.MaxBytes)throw new InvalidDataException("PDF input byte limit exceeded or truncated.");
        var header=Encoding.ASCII.GetString(pdf[..Math.Min(1024,pdf.Length)]);var start=header.IndexOf("%PDF-",StringComparison.Ordinal);
        if(start<0||start>1024||header.Length<start+8)throw new InvalidDataException("PDF header is missing.");
        var version=header.Substring(start+5,3);if(version.Length<3||!char.IsDigit(version[0])||version[1]!='.'||!char.IsDigit(version[2]))throw new InvalidDataException("PDF version is malformed.");
        var reader=new PdfReader(pdf.ToArray(),limits);
        if(reader.Trailer.ContainsKey("Encrypt"))
        {
            if(!limits.AllowStandardEncryption)throw new NotSupportedException("Encrypted PDF input is unsupported.");
            reader.InitializeEncryption(limits.Password);
        }
        if(!limits.AllowXRefStreams&&reader.Trailer.TryGetValue("Type",out var trailerType)&&trailerType is PdfName{Value:"XRef"})throw new NotSupportedException("PDF xref streams are unsupported.");
        var pages=reader.Resolve(reader.Trailer["Root"]) as PdfDict??throw new InvalidDataException("PDF trailer has no dictionary Root.");
        var pageTree=reader.Resolve(pages["Pages"]) as PdfDict??throw new InvalidDataException("PDF catalog has no Pages dictionary.");
        var result=new List<PdfPageInfo>();reader.WalkPages(pages["Pages"],new HashSet<(int,int)>(),new List<double?>(),result,null,null,0);
        return new(version,result.Count,reader.IsEncrypted,false,result.AsReadOnly())
        {
            RecoveryDiagnostics = reader.RecoveryDiagnostics.AsReadOnly()
        };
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
    private readonly byte[] data;private readonly PdfInputLimits limits;
    private readonly Dictionary<int,(long Offset,int Generation)> xref=[];
    private readonly Dictionary<int,(int ObjStmNum,int Index)> compressedXref=[];
    private readonly Dictionary<int,Dictionary<int,IPdfObject>> objStmCache=[];
    private readonly Dictionary<int,IPdfObject> cache=[];
    private readonly Dictionary<PdfDict,PdfDict> inheritedResources=[];
    private PdfStandardDecryptor? decryptor;
    private int? encryptObjNum;
    private int objects;
    private bool xrefRebuilt;
    internal List<string> RecoveryDiagnostics { get; } = [];
    internal bool IsEncrypted=>decryptor is not null;
    internal PdfDict Trailer{get;}

    internal void InitializeEncryption(string? password)
    {
        if(!Trailer.TryGetValue("Encrypt",out var encRef))return;
        if(encRef is PdfRef er)encryptObjNum=er.Number;
        var encDict=Resolve(encRef) as PdfDict??throw new InvalidDataException("PDF /Encrypt entry is not a dictionary.");
        byte[] fileId0=[];
        if(Trailer.TryGetValue("ID",out var idObj)&&Resolve(idObj) is PdfArray idArr&&idArr.Items.Count>0&&Resolve(idArr.Items[0]) is PdfString idStr)
            fileId0=idStr.Bytes;
        decryptor=PdfStandardDecryptor.Create(encDict,this,fileId0,password);
        cache.Clear();
        objStmCache.Clear();
    }

    private IPdfObject DecryptObjectStrings(IPdfObject obj,int objNum,int genNum)
    {
        if(decryptor is null)return obj;
        switch(obj)
        {
            case PdfString s:
                return new PdfString(decryptor.DecryptBytes(s.Bytes,objNum,genNum,isStream:false));
            case PdfArray a:
                var items=new IPdfObject[a.Items.Count];
                for(var i=0;i<a.Items.Count;i++)items[i]=DecryptObjectStrings(a.Items[i],objNum,genNum);
                return new PdfArray(items);
            case PdfDict d:
                var keys=d.Keys.ToArray();
                foreach(var k in keys)d[k]=DecryptObjectStrings(d[k],objNum,genNum);
                return d;
            case PdfStream stm:
                var isXRef=stm.Dict.TryGetValue("Type",out var tObj)&&tObj is PdfName{Value:"XRef"};
                var isMeta=stm.Dict.TryGetValue("Type",out var mObj)&&mObj is PdfName{Value:"Metadata"};
                DecryptObjectStrings(stm.Dict,objNum,genNum);
                if(isXRef||(isMeta&&!decryptor.EncryptMetadata))return stm;
                return new PdfStream(stm.Dict,decryptor.DecryptBytes(stm.Data,objNum,genNum,isStream:true));
            default:
                return obj;
        }
    }

    internal PdfReader(byte[] data,PdfInputLimits limits)
    {
        this.data=data;this.limits=limits;
        if(!limits.LenientRecovery)
        {
            Trailer=LoadTrailerStrict(data,limits);
            return;
        }

        try
        {
            var tailLen=Math.Min(65536,data.Length);
            var tailStart=data.Length-tailLen;
            var tail=Encoding.ASCII.GetString(data,tailStart,tailLen);
            var eofPos=tail.LastIndexOf("%%EOF",StringComparison.Ordinal);
            if(eofPos>=0&&tail.Length-(eofPos+5)>64)
                RecoveryDiagnostics.Add($"Skipped {tail.Length-(eofPos+5)} trailing byte(s) after %%EOF.");
            Trailer=LoadTrailerFromTail(data,tail,limits);
        }
        catch(Exception ex) when (ex is InvalidDataException or NotSupportedException)
        {
            RecoveryDiagnostics.Add($"Recovered PDF via full object scan after xref failure: {ex.Message}");
            RebuildXrefByScan();
            Trailer=RecoverTrailerByScan();
        }
    }

    private PdfDict LoadTrailerStrict(byte[] data,PdfInputLimits limits)
    {
        var tail=Encoding.ASCII.GetString(data,Math.Max(0,data.Length-2048),Math.Min(2048,data.Length));
        return LoadTrailerFromTail(data,tail,limits);
    }

    private PdfDict LoadTrailerFromTail(byte[] data,string tail,PdfInputLimits limits)
    {
        var marker=tail.LastIndexOf("startxref",StringComparison.Ordinal);if(marker<0)throw new NotSupportedException("PDF without a classic xref table is unsupported.");
        var numberStart=marker+9;var numberEnd=numberStart;while(numberEnd<tail.Length&&char.IsWhiteSpace(tail[numberEnd]))numberEnd++;
        var end=numberEnd;while(end<tail.Length&&char.IsDigit(tail[end]))end++;
        if(end==numberEnd||!long.TryParse(tail.AsSpan(numberEnd,end-numberEnd),NumberStyles.None,CultureInfo.InvariantCulture,out var xrefOffset))throw new NotSupportedException("PDF startxref is malformed or uses an xref stream.");
        if(xrefOffset<0||xrefOffset+4>data.Length)throw new InvalidDataException("PDF xref offset is outside the file.");
        var start=(int)xrefOffset;var p=new Cursor(data,start);p.SkipWhite();
        if(!p.TryLiteral("xref"))
        {
            if((limits.AllowOffsetStartXRef||limits.LenientRecovery)&&TryFindNearbyXref(data,start,out var foundXref))
            {
                if(limits.LenientRecovery)RecoveryDiagnostics.Add($"Adjusted offset startxref ({start} -> {foundXref}).");
                p=new Cursor(data,foundXref+4);
                return ReadXrefAndTrailer(p);
            }
            if(!limits.AllowXRefStreams)throw new NotSupportedException("PDF xref streams/cross-reference streams are unsupported.");
            return ReadXRefStreamAt(start);
        }
        return ReadXrefAndTrailer(p);
    }

    private PdfDict RecoverTrailerByScan()
    {
        // 1. Try scanning backwards for the last valid trailer dictionary containing /Root.
        ReadOnlySpan<byte> trailerMarker="trailer"u8;
        var searchEnd=data.Length;
        while(searchEnd>0)
        {
            var idx=data.AsSpan(0,searchEnd).LastIndexOf(trailerMarker);
            if(idx<0)break;
            try
            {
                var c=new Cursor(data,idx+trailerMarker.Length);
                c.SkipWhite();
                if(c.Position+2<=data.Length&&data[c.Position]=='<'&&data[c.Position+1]=='<')
                {
                    var dict=ParseDictAt(c);
                    if(dict.ContainsKey("Root"))
                    {
                        RecoveryDiagnostics.Add($"Recovered trailer dictionary at byte offset {idx}.");
                        return dict;
                    }
                }
            }
            catch(Exception ex) when (ex is InvalidDataException or NotSupportedException) { }
            searchEnd=idx;
        }

        // 2. Synthesize a trailer pointing at the /Type /Catalog object discovered during scan.
        foreach(var (objNum,(offset,gen)) in xref.OrderBy(kv=>kv.Key))
        {
            try
            {
                var p=new Cursor(data,(int)offset);
                p.SkipWhite();
                var n=p.ReadInteger();var g=p.ReadInteger();p.SkipWhite();
                if(n!=objNum||g!=gen||!p.TryLiteral("obj"))continue;
                var obj=ParseObjectAt(p);
                if(obj is PdfDict d&&d.TryGetValue("Type",out var t)&&t is PdfName{Value:"Catalog"}&&d.ContainsKey("Pages"))
                {
                    RecoveryDiagnostics.Add($"Synthesized trailer /Root {objNum} {gen} R from scanned /Catalog object.");
                    return new PdfDict{["Root"]=new PdfRef(objNum,gen)};
                }
            }
            catch(Exception ex) when (ex is InvalidDataException or NotSupportedException) { }
        }
        throw new InvalidDataException("PDF lenient recovery could not locate a /Catalog Root object.");
    }

    private static bool TryFindNearbyXref(byte[] data,int start,out int offset)
    {
        var lo=Math.Max(0,start-64);
        var hi=Math.Min(data.Length-4,start+64);
        for(var i=lo;i<=hi;i++)
        {
            if(data[i]==(byte)'x'&&data[i+1]==(byte)'r'&&data[i+2]==(byte)'e'&&data[i+3]==(byte)'f')
            {
                var beforeOk=i==0||data[i-1]is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'\f' or 0;
                var afterOk=i+4<data.Length&&data[i+4]is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'\f' or 0;
                if(beforeOk&&afterOk){offset=i;return true;}
            }
        }
        offset=-1;
        return false;
    }

    private PdfDict ReadXRefStreamAt(int start)
    {
        var visited=new HashSet<long>();
        PdfDict? primary=null;
        long? nextOffset=start;
        for(var hop=0;hop<32&&nextOffset is { } cur;hop++)
        {
            if(cur<0||cur>=data.Length)throw new InvalidDataException("PDF /Prev xref offset is invalid.");
            if(!visited.Add(cur))throw new InvalidDataException("PDF /Prev xref chain contains a cycle.");
            var p=new Cursor(data,(int)cur);p.SkipWhite();
            if(p.TryLiteral("xref"))
            {
                var t=ReadXrefChain(p);
                primary??=t;
                nextOffset=t.TryGetValue("Prev",out var pv)&&pv is PdfNumber{Value:>0}pn?PrevOffset(pn.Value):null;
                continue;
            }
            p.Reset((int)cur);p.SkipWhite();
            _ = p.ReadInteger(); _ = p.ReadInteger(); p.SkipWhite();
            if(!p.TryLiteral("obj"))throw new NotSupportedException("PDF xref stream object marker is missing.");
            var dictObj=ParseObjectAt(p);
            if(dictObj is not PdfDict dict||!TryStream(p,dict,out var stream))
                throw new InvalidDataException("PDF xref stream is malformed.");
            if(!dict.TryGetValue("Type",out var tObj)||tObj is not PdfName{Value:"XRef"})
                throw new NotSupportedException("PDF startxref does not point to an /XRef stream.");
            ParseXRefStreamEntries(stream);
            primary??=dict;
            nextOffset=dict.TryGetValue("Prev",out var prevObj)&&prevObj is PdfNumber{Value:>0}prevNum?PrevOffset(prevNum.Value):null;
        }
        return primary??throw new InvalidDataException("PDF xref stream is missing.");
    }

    private void ParseXRefStreamEntries(PdfStream stream)
    {
        var dict=stream.Dict;
        if(!dict.TryGetValue("W",out var wObj)||wObj is not PdfArray wArr||wArr.Items.Count!=3)
            throw new InvalidDataException("PDF /XRef stream missing valid /W [w1 w2 w3].");
        var w0=(int)((PdfNumber)wArr.Items[0]).Value;
        var w1=(int)((PdfNumber)wArr.Items[1]).Value;
        var w2=(int)((PdfNumber)wArr.Items[2]).Value;
        if(w0 is <0 or >8||w1 is <0 or >8||w2 is <0 or >8)throw new InvalidDataException("PDF /XRef /W width out of bounds.");
        var rowLen=checked(w0+w1+w2);
        if(rowLen<=0)throw new InvalidDataException("PDF /XRef entry width is zero.");

        var size=dict.TryGetValue("Size",out var szObj)&&szObj is PdfNumber szNum?(int)szNum.Value:0;
        var ranges=new List<(int First,int Count)>();
        if(dict.TryGetValue("Index",out var idxObj)&&idxObj is PdfArray idxArr)
        {
            if(idxArr.Items.Count%2!=0)throw new InvalidDataException("PDF /XRef /Index must have even element count.");
            for(var i=0;i<idxArr.Items.Count;i+=2)
                ranges.Add(((int)((PdfNumber)idxArr.Items[i]).Value,(int)((PdfNumber)idxArr.Items[i+1]).Value));
        }
        else ranges.Add((0,size));

        var raw=DecodeStream(stream);

        static long ReadField(byte[] buf,int off,int width)
        {
            long v=0;
            for(var i=0;i<width;i++)v=(v<<8)|buf[off+i];
            return v;
        }
        var pos=0;
        foreach(var(first,count)in ranges)
        {
            if(first<0||count<0||count>limits.MaxObjects)throw new InvalidDataException("PDF /XRef /Index range invalid.");
            for(var i=0;i<count;i++)
            {
                if(pos+rowLen>raw.Length)throw new InvalidDataException("PDF /XRef stream truncated.");
                var type=w0==0?1:ReadField(raw,pos,w0);
                var f2=ReadField(raw,pos+w0,w1);
                var f3=ReadField(raw,pos+w0+w1,w2);
                pos+=rowLen;
                var objNum=first+i;
                if(xref.ContainsKey(objNum)||compressedXref.ContainsKey(objNum))continue;
                if(type==1)
                {
                    if(f2<0||f2>data.Length)throw new InvalidDataException("PDF /XRef offset outside file.");
                    xref[objNum]=(f2,(int)f3);
                }
                else if(type==2)
                {
                    compressedXref[objNum]=((int)f2,(int)f3);
                }
            }
        }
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
        var visitedPrev=new HashSet<long>();
        var currentTrailer=trailer;
        for(var hop=0;hop<32;hop++)
        {
            if(!currentTrailer.TryGetValue("Prev",out var previous)||previous is not PdfNumber{Value:>0}prevOffset)break;
            if(xref.Count>limits.MaxObjects)throw new InvalidDataException("PDF xref object limit exceeded.");
            var old=PrevOffset(prevOffset.Value);
            if(old<0||old>=data.Length)throw new InvalidDataException("PDF /Prev xref offset is invalid.");
            if(!visitedPrev.Add(old))throw new InvalidDataException("PDF /Prev xref chain contains a cycle.");
            var p2=new Cursor(data,(int)old);p2.SkipWhite();
            if(!p2.TryLiteral("xref"))throw new NotSupportedException("PDF xref streams are unsupported.");
            currentTrailer=ReadXrefChain(p2);
        }
        return trailer;
    }
    private static long PrevOffset(double value)=>value is <0 or >int.MaxValue?throw new InvalidDataException("PDF /Prev offset is invalid."):(long)value;
    private PdfDict ReadXrefChain(Cursor p)
    {
        while(true)
        {
            p.SkipWhite();if(p.TryLiteral("trailer"))break;
            var first=p.ReadInteger();var count=p.ReadInteger();if(first<0||count<0||first+count>limits.MaxObjects)throw new InvalidDataException("PDF xref subsection is invalid.");
            for(var i=0;i<count;i++)
            {
                p.SkipWhite();var offset=p.ReadInteger();var generation=p.ReadInteger();var status=p.ReadKeyword();
                var objNum=first+i;
                if(status=="n")
                {
                    if(offset<0||offset>data.Length)throw new InvalidDataException("PDF xref offset is outside the file.");
                    if(!xref.ContainsKey(objNum))xref[objNum]=(offset,generation);
                }
                else if(status!="f")throw new InvalidDataException("PDF xref entry status is invalid.");
            }
        }
        return ParseDictAt(p);
    }

    private void RebuildXrefByScan()
    {
        xrefRebuilt=true;
        xref.Clear();
        var i=0;
        while(i<data.Length)
        {
            var atLineStart=i==0||data[i-1] is (byte)'\n' or (byte)'\r';
            if(atLineStart)
            {
                var pos=i;
                while(pos<data.Length&&data[pos] is (byte)' ' or (byte)'\t')pos++;
                var numStart=pos;
                while(pos<data.Length&&data[pos]>=(byte)'0'&&data[pos]<=(byte)'9')pos++;
                if(pos>numStart&&pos-numStart<=9&&pos<data.Length&&data[pos] is (byte)' ' or (byte)'\t')
                {
                    var objNumStr=Encoding.ASCII.GetString(data,numStart,pos-numStart);
                    while(pos<data.Length&&data[pos] is (byte)' ' or (byte)'\t')pos++;
                    var genStart=pos;
                    while(pos<data.Length&&data[pos]>=(byte)'0'&&data[pos]<=(byte)'9')pos++;
                    if(pos>genStart&&pos-genStart<=5&&pos<data.Length&&data[pos] is (byte)' ' or (byte)'\t')
                    {
                        var genStr=Encoding.ASCII.GetString(data,genStart,pos-genStart);
                        while(pos<data.Length&&data[pos] is (byte)' ' or (byte)'\t')pos++;
                        if(pos+3<=data.Length&&data[pos]==(byte)'o'&&data[pos+1]==(byte)'b'&&data[pos+2]==(byte)'j'
                            &&(pos+3==data.Length||data[pos+3] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'<' or (byte)'[' or (byte)'(' or (byte)'/' or (byte)'%'))
                        {
                            if(int.TryParse(objNumStr,NumberStyles.None,CultureInfo.InvariantCulture,out var objNum)
                                &&int.TryParse(genStr,NumberStyles.None,CultureInfo.InvariantCulture,out var genNum))
                            {
                                if(xref.Count>=limits.MaxObjects)throw new InvalidDataException("PDF object limit exceeded during xref rebuild.");
                                xref[objNum]=(numStart,genNum);
                                i=pos+3;
                                continue;
                            }
                        }
                    }
                }
            }
            // Skip stream..endstream payloads so binary bytes cannot masquerade as object headers.
            if(i+6<=data.Length&&data[i]==(byte)'s'&&data[i+1]==(byte)'t'&&data[i+2]==(byte)'r'&&data[i+3]==(byte)'e'&&data[i+4]==(byte)'a'&&data[i+5]==(byte)'m'
                &&(i==0||data[i-1] is (byte)'\n' or (byte)'\r' or (byte)'>' or (byte)' ' or (byte)'\t')
                &&i+6<data.Length&&data[i+6] is (byte)'\n' or (byte)'\r')
            {
                var p=i+6;
                if(data[p]==(byte)'\r'&&p+1<data.Length&&data[p+1]==(byte)'\n')p+=2;else p++;
                ReadOnlySpan<byte> endMarker="endstream"u8;
                var idx=data.AsSpan(p).IndexOf(endMarker);
                if(idx>=0){i=p+idx+endMarker.Length;continue;}
            }
            i++;
        }
    }

    internal IPdfObject Resolve(IPdfObject value)
    {
        for(var depth=0;depth<32;depth++)
        {
            if(value is not PdfRef reference)return value;
            if(cache.TryGetValue(reference.Number,out var cached)){value=cached;continue;}
            if(!xref.TryGetValue(reference.Number,out var entry))
            {
                if(limits.AllowXRefStreams&&compressedXref.TryGetValue(reference.Number,out var comp))
                {
                    if(reference.Generation!=0)throw new InvalidDataException("PDF compressed object generation must be 0.");
                    var stmMap=LoadObjectStream(comp.ObjStmNum);
                    if(!stmMap.TryGetValue(reference.Number,out var inner))
                        throw new InvalidDataException($"PDF compressed object {reference.Number} missing from ObjStm {comp.ObjStmNum}.");
                    cache[reference.Number]=inner;
                    value=inner;
                    continue;
                }
                if((limits.AllowOffsetStartXRef||limits.LenientRecovery)&&!xrefRebuilt)
                {
                    if(limits.LenientRecovery)RecoveryDiagnostics.Add($"Rebuilt xref table during lookup of object {reference.Number}.");
                    RebuildXrefByScan();
                    if(xref.TryGetValue(reference.Number,out entry)) goto read_entry;
                }
                throw new InvalidDataException("PDF indirect object is missing from xref.");
            }
            read_entry:
            if(entry.Generation!=reference.Generation)
            {
                if((limits.AllowOffsetStartXRef||limits.LenientRecovery)&&!xrefRebuilt)
                {
                    if(limits.LenientRecovery)RecoveryDiagnostics.Add($"Rebuilt xref table due to generation mismatch for object {reference.Number}.");
                    RebuildXrefByScan();
                    if(xref.TryGetValue(reference.Number,out entry)&&entry.Generation==reference.Generation) goto read_entry;
                }
                throw new InvalidDataException("PDF indirect object generation differs from xref.");
            }
            if(++objects>limits.MaxObjects)throw new InvalidDataException("PDF object limit exceeded.");
            Cursor p;
            int number = 0, generation = 0;
            try
            {
                p=new Cursor(data,(int)entry.Offset);p.SkipWhite();number=p.ReadInteger();generation=p.ReadInteger();
                if(number!=reference.Number||generation!=reference.Generation)throw new InvalidDataException("PDF indirect object header does not match xref.");
                p.SkipWhite();if(!p.TryLiteral("obj"))throw new InvalidDataException("PDF indirect object marker is missing.");
            }
            catch(InvalidDataException) when ((limits.AllowOffsetStartXRef||limits.LenientRecovery)&&!xrefRebuilt)
            {
                if(limits.LenientRecovery)RecoveryDiagnostics.Add($"Rebuilt xref table after bad object offset for {reference.Number}.");
                RebuildXrefByScan();
                if(!xref.TryGetValue(reference.Number,out entry))throw new InvalidDataException("PDF indirect object is missing after xref rebuild.");
                p=new Cursor(data,(int)entry.Offset);p.SkipWhite();number=p.ReadInteger();generation=p.ReadInteger();
                if(number!=reference.Number||generation!=reference.Generation)throw new InvalidDataException("PDF indirect object header does not match rebuilt xref.");
                p.SkipWhite();if(!p.TryLiteral("obj"))throw new InvalidDataException("PDF indirect object marker is missing.");
            }
            var parsed=ParseObjectAt(p);
            if(parsed is PdfDict streamDict&&TryStream(p,streamDict,out var stream))parsed=stream;
            if(decryptor is not null&&number!=encryptObjNum)parsed=DecryptObjectStrings(parsed,number,generation);
            cache[number]=parsed;value=parsed;
        }
        throw new InvalidDataException("PDF indirect reference depth exceeded.");
    }

    private Dictionary<int,IPdfObject> LoadObjectStream(int objStmNum)
    {
        if(objStmCache.TryGetValue(objStmNum,out var cached))return cached;
        if(Resolve(new PdfRef(objStmNum,0)) is not PdfStream stm)
            throw new InvalidDataException($"PDF ObjStm {objStmNum} is not a stream.");
        var dict=stm.Dict;
        if(!dict.TryGetValue("Type",out var typeObj)||typeObj is not PdfName{Value:"ObjStm"})
            throw new InvalidDataException($"PDF object {objStmNum} is not /Type /ObjStm.");
        if(!dict.TryGetValue("N",out var nObj)||nObj is not PdfNumber nNum||!dict.TryGetValue("First",out var fObj)||fObj is not PdfNumber fNum)
            throw new InvalidDataException("PDF ObjStm missing /N or /First.");
        var n=(int)nNum.Value;var first=(int)fNum.Value;
        if(n<0||n>limits.MaxObjects||first<0)throw new InvalidDataException("PDF ObjStm /N or /First out of bounds.");
        var raw=DecodeStream(stm);
        if(first>raw.Length)throw new InvalidDataException("PDF ObjStm /First exceeds stream length.");
        var headerCursor=new Cursor(raw,0);
        var entries=new List<(int ObjNum,int RelOffset)>(n);
        for(var i=0;i<n;i++)entries.Add((headerCursor.ReadInteger(),headerCursor.ReadInteger()));
        var map=new Dictionary<int,IPdfObject>(n);
        foreach(var(objNum,relOff)in entries)
        {
            var abs=checked(first+relOff);
            if(abs<first||abs>=raw.Length)throw new InvalidDataException("PDF ObjStm object offset out of range.");
            var oc=new Cursor(raw,abs);
            map[objNum]=ParseObjectAt(oc);
        }
        objStmCache[objStmNum]=map;
        return map;
    }

    private bool TryStream(Cursor p,PdfDict dict,out PdfStream stream)
    {
        stream=null!;p.SkipWhite();if(!p.TryLiteral("stream"))return false;p.SkipEol();
        var dataStart=p.Position;
        if(!limits.LenientRecovery)
        {
            if(!dict.TryGetValue("Length",out var lengthObject))throw new InvalidDataException("PDF stream has no Length.");
            var resolved=Resolve(lengthObject);if(resolved is not PdfNumber{Value:>=0}lengthNumber)throw new InvalidDataException("PDF stream Length is not a non-negative number.");
            if(lengthNumber.Value>limits.MaxStreamBytes)throw new InvalidDataException("PDF stream byte limit exceeded.");var length=(int)lengthNumber.Value;
            if(dataStart+length>data.Length)throw new InvalidDataException("PDF stream exceeds the file.");
            var bytes=data.AsSpan(dataStart,length).ToArray();p.Advance(length);p.SkipWhite();if(!p.TryLiteral("endstream"))throw new InvalidDataException("PDF stream endstream marker is missing.");stream=new PdfStream(dict,bytes);return true;
        }

        // Lenient stream extraction: trust /Length only when it lands cleanly on endstream; otherwise scan forward.
        var lengthOk=false;
        if(dict.TryGetValue("Length",out var lenObj))
        {
            try
            {
                if(Resolve(lenObj) is PdfNumber{Value:>=0}lenNum&&lenNum.Value<=limits.MaxStreamBytes)
                {
                    var len=(int)lenNum.Value;
                    if(dataStart+len<=data.Length)
                    {
                        var probe=new Cursor(data,dataStart+len);
                        probe.SkipWhite();
                        if(probe.TryLiteral("endstream"))
                        {
                            stream=new PdfStream(dict,data.AsSpan(dataStart,len).ToArray());
                            p.Reset(probe.Position);
                            lengthOk=true;
                        }
                    }
                }
            }
            catch(Exception ex) when (ex is InvalidDataException or NotSupportedException) { }
        }
        if(lengthOk)return true;

        var scanCap=(int)Math.Min(data.Length-dataStart,limits.MaxStreamBytes);
        var endIdx=data.AsSpan(dataStart,scanCap).IndexOf("endstream"u8);
        if(endIdx<0)throw new InvalidDataException("PDF stream endstream marker is missing.");
        var actualEnd=dataStart+endIdx;
        if(actualEnd>dataStart&&data[actualEnd-1]==(byte)'\n')
        {
            actualEnd--;
            if(actualEnd>dataStart&&data[actualEnd-1]==(byte)'\r')actualEnd--;
        }
        else if(actualEnd>dataStart&&data[actualEnd-1]==(byte)'\r')actualEnd--;
        RecoveryDiagnostics.Add("Recovered PDF stream payload via endstream scan (missing/mismatched /Length).");
        stream=new PdfStream(dict,data.AsSpan(dataStart,actualEnd-dataStart).ToArray());
        p.Reset(dataStart+endIdx+9);
        return true;
    }
    internal void WalkPages(IPdfObject nodeObj,HashSet<(int Number,int Generation)> seen,List<double?> inherited,List<PdfPageInfo> pages,List<PdfDict>? pageDicts=null,PdfDict? inheritedRes=null,int depth=0)
    {
        if(depth>limits.MaxDepth)throw new InvalidDataException("PDF page tree depth limit exceeded.");
        var addedRef=false;
        (int Number,int Generation) refKey=default;
        if(nodeObj is PdfRef r)
        {
            refKey=(r.Number,r.Generation);
            if(!seen.Add(refKey))throw new InvalidDataException("PDF page tree contains a cycle.");
            addedRef=true;
        }
        try
        {
            var node=Resolve(nodeObj) as PdfDict??throw new InvalidDataException("PDF page tree node is not a dictionary.");
            var box=inherited;if(node.TryGetValue("MediaBox",out var media))box=ReadBox(Resolve(media));
            if(limits.AllowCropBoxAndRotate&&node.TryGetValue("CropBox",out var crop))box=ReadBox(Resolve(crop));
            var resources=inheritedRes;
            if(node.TryGetValue("Resources",out var resObj))
                resources=Resolve(resObj) as PdfDict??throw new InvalidDataException("PDF page Resources is not a dictionary.");
            if(node.TryGetValue("Kids",out var kidsObj)&&Resolve(kidsObj) is PdfArray kids)
            {
                foreach(var kid in kids.Items)WalkPages(kid,seen,box,pages,pageDicts,resources,depth+1);
                return;
            }
            if(box.Count==0)throw new InvalidDataException("PDF page has no MediaBox or inherited MediaBox.");
            if(pages.Count+1>limits.MaxPages)throw new InvalidDataException("PDF page limit exceeded.");
            if(resources is not null)inheritedResources[node]=resources;
            var streams=0;long bytes=0;var filters=new List<string>();var allFlate=true;
            if(node.TryGetValue("Contents",out var contentsObj))
            {
                var contents=Resolve(contentsObj);var list=contents is PdfArray array?array.Items:[contentsObj];
                foreach(var item in list)
                {
                    if(Resolve(item) is not PdfStream stream)throw new InvalidDataException("PDF page content is not a stream.");
                    streams++;var filterList=ResolveFilters(stream.Dict);var streamData=DecodeStream(stream);
                    if(filterList.Count==0){if(!filters.Contains("Identity"))filters.Add("Identity");allFlate=false;}
                    else
                    {
                        foreach(var fn in filterList){if(!filters.Contains(fn))filters.Add(fn);if(fn!="FlateDecode")allFlate=false;}
                    }
                    bytes=checked(bytes+streamData.Length);
                }
            }
            pageDicts?.Add(node);
            var width=box.Count>=4?Math.Abs(box[2]!.Value-box[0]!.Value):0;var height=box.Count>=4?Math.Abs(box[3]!.Value-box[1]!.Value):0;
            if(limits.AllowCropBoxAndRotate&&node.TryGetValue("Rotate",out var rotObj)&&Resolve(rotObj) is PdfNumber rotNum)
            {
                var rot=((int)Math.Round(rotNum.Value)%360+360)%360;
                if(rot is 90 or 270)(width,height)=(height,width);
            }
            pages.Add(new(pages.Count+1,width,height,bytes,streams,allFlate,filters.AsReadOnly()));
        }
        finally
        {
            if(addedRef)seen.Remove(refKey);
        }
    }
    internal static string? FilterName(PdfDict dict)
    {
        if(!dict.TryGetValue("Filter",out var filter))return null;
        return filter switch{PdfName name=>name.Value,PdfArray array when array.Items.Count==1&&array.Items[0] is PdfName name=>name.Value,PdfArray array when array.Items.Count>1&&array.Items[^1] is PdfName last=>last.Value,PdfArray=>throw new InvalidDataException("PDF Filter array is malformed."),_=>throw new InvalidDataException("PDF Filter entry is malformed.")};
    }
    internal IReadOnlyList<string> ResolveFilters(PdfDict dict)
    {
        if(!dict.TryGetValue("Filter",out var fObj))return [];
        var resolved=Resolve(fObj);
        if(resolved is PdfName name)return [name.Value];
        if(resolved is PdfArray arr)
        {
            var list=new List<string>(arr.Items.Count);
            foreach(var item in arr.Items)
            {
                if(Resolve(item) is not PdfName n)throw new InvalidDataException("PDF Filter array entry is not a name.");
                list.Add(n.Value);
            }
            return list;
        }
        throw new InvalidDataException("PDF Filter entry is malformed.");
    }
    private PdfDict?[] ResolveDecodeParms(PdfDict dict,int filterCount)
    {
        var result=new PdfDict?[filterCount];
        if(filterCount==0||!dict.TryGetValue("DecodeParms",out var dpObj))return result;
        var resolved=Resolve(dpObj);
        if(resolved is PdfDict single){result[0]=single;return result;}
        if(resolved is PdfArray arr)
        {
            for(var i=0;i<Math.Min(filterCount,arr.Items.Count);i++)
            {
                var item=Resolve(arr.Items[i]);
                result[i]=item as PdfDict;
            }
            return result;
        }
        return result;
    }
    private static List<double?> ReadBox(IPdfObject value)
    {
        if(value is not PdfArray array||array.Items.Count!=4)throw new InvalidDataException("PDF MediaBox must have four numbers.");
        var result=new List<double?>(4);foreach(var item in array.Items){if(item is not PdfNumber number)throw new InvalidDataException("PDF MediaBox entry is not a number.");result.Add(number.Value);}return result;
    }
    internal byte[] DecodeStream(PdfStream stream)=>DecodeStreamCore(stream,stopBeforeDct:false,out _);
    internal byte[] DecodeStreamBeforeDct(PdfStream stream,out bool isDct)=>DecodeStreamCore(stream,stopBeforeDct:true,out isDct);
    private byte[] DecodeStreamCore(PdfStream stream,bool stopBeforeDct,out bool isDct)
    {
        isDct=false;
        var filters=ResolveFilters(stream.Dict);
        var parms=ResolveDecodeParms(stream.Dict,filters.Count);
        var current=stream.Data;
        for(var i=0;i<filters.Count;i++)
        {
            var f=filters[i];
            if(stopBeforeDct&&f=="DCTDecode"&&i==filters.Count-1){isDct=true;return current;}
            var dp=parms[i];
            current=f switch
            {
                "Identity"=>current,
                "ASCIIHexDecode"=>DecodeAsciiHex(current),
                "ASCII85Decode"=>DecodeAscii85(current),
                "RunLengthDecode"=>DecodeRunLength(current),
                "LZWDecode"=>ApplyPredictor(DecodeLzw(current,dp),dp),
                "FlateDecode"=>ApplyPredictor(Inflate(current),dp),
                "CCITTFaxDecode"=>DecodeCcittFax(current,stream.Dict,dp),
                "JPXDecode"=>DecodeJpx(current,stream.Dict),
                "JBIG2Decode"=>DecodeJbig2(current,dp),
                _=>throw new NotSupportedException("PDF stream filter is unsupported: "+f)
            };
            if(current.LongLength>limits.MaxStreamBytes)throw new InvalidDataException("PDF decoded stream limit exceeded.");
        }
        return current;
    }
    private byte[] ApplyPredictor(byte[] data,PdfDict? dp)
    {
        if(dp is null)return data;
        var predictor=dp.TryGetValue("Predictor",out var prObj)&&Resolve(prObj) is PdfNumber pr?(int)pr.Value:1;
        if(predictor==1)return data;
        var columns=dp.TryGetValue("Columns",out var colObj)&&Resolve(colObj) is PdfNumber col?(int)col.Value:1;
        var colors=dp.TryGetValue("Colors",out var clrObj)&&Resolve(clrObj) is PdfNumber clr?(int)clr.Value:1;
        var bpc=dp.TryGetValue("BitsPerComponent",out var bpcObj)&&Resolve(bpcObj) is PdfNumber bn?(int)bn.Value:8;
        if(predictor==2)return ApplyTiffPredictor2(data,columns,colors,bpc);
        if(predictor>=10)return ApplyPngPredictorEx(data,columns,colors,bpc);
        throw new NotSupportedException($"PDF stream predictor {predictor} is unsupported.");
    }
    private static byte[] ApplyTiffPredictor2(byte[] src,int columns,int colors,int bpc)
    {
        if(bpc!=8||columns<=0||colors<=0)throw new NotSupportedException($"TIFF Predictor 2 requires 8-bit samples (bpc={bpc}).");
        var rowBytes=checked(columns*colors);
        var dst=(byte[])src.Clone();
        for(var off=0;off+rowBytes<=dst.Length;off+=rowBytes)
        {
            for(var i=colors;i<rowBytes;i++)
                dst[off+i]=unchecked((byte)(dst[off+i]+dst[off+i-colors]));
        }
        return dst;
    }
    private static byte[] ApplyPngPredictorEx(byte[] src,int columns,int colors,int bpc)
    {
        if(columns<=0||colors<=0||bpc<=0)throw new InvalidDataException("PDF PNG predictor parameters invalid.");
        var bpp=Math.Max(1,(colors*bpc+7)/8);
        var rowBytes=(columns*colors*bpc+7)/8;
        var stride=checked(rowBytes+1);
        if(src.Length%stride!=0)throw new InvalidDataException("PDF PNG predictor stream length mismatch.");
        var rows=src.Length/stride;
        var dst=new byte[rows*rowBytes];
        for(var r=0;r<rows;r++)
        {
            var filter=src[r*stride];
            var srcOff=r*stride+1;
            var dstOff=r*rowBytes;
            for(var c=0;c<rowBytes;c++)
            {
                var x=src[srcOff+c];
                var left=c>=bpp?dst[dstOff+c-bpp]:0;
                var up=r>0?dst[dstOff-rowBytes+c]:0;
                var upLeft=r>0&&c>=bpp?dst[dstOff-rowBytes+c-bpp]:0;
                var val=filter switch
                {
                    0=>x,
                    1=>x+left,
                    2=>x+up,
                    3=>x+((left+up)>>1),
                    4=>x+PaethEx(left,up,upLeft),
                    _=>throw new InvalidDataException($"Invalid PDF PNG predictor filter {filter}.")
                };
                dst[dstOff+c]=(byte)(val&0xFF);
            }
        }
        return dst;
        static int PaethEx(int a,int b,int c)
        {
            var p=a+b-c;var pa=Math.Abs(p-a);var pb=Math.Abs(p-b);var pc=Math.Abs(p-c);
            return pa<=pb&&pa<=pc?a:pb<=pc?b:c;
        }
    }
    private byte[] DecodeAsciiHex(byte[] input)
    {
        using var output=new MemoryStream();
        var high=-1;
        foreach(var b in input)
        {
            if(b=='>')break;
            if(b is 0 or 9 or 10 or 12 or 13 or 32)continue;
            var v=b switch{>= (byte)'0' and <= (byte)'9'=>b-'0',>= (byte)'a' and <= (byte)'f'=>b-'a'+10,>= (byte)'A' and <= (byte)'F'=>b-'A'+10,_=>throw new InvalidDataException("Invalid hex digit in ASCIIHexDecode.")};
            if(high<0)high=v;
            else{output.WriteByte((byte)((high<<4)|v));high=-1;if(output.Length>limits.MaxStreamBytes)throw new InvalidDataException("ASCIIHexDecode stream limit exceeded.");}
        }
        if(high>=0)output.WriteByte((byte)(high<<4));
        return output.ToArray();
    }
    private byte[] DecodeAscii85(byte[] input)
    {
        using var output=new MemoryStream();
        var group=new int[5];
        var count=0;
        for(var i=0;i<input.Length;i++)
        {
            var b=input[i];
            if(b is 0 or 9 or 10 or 12 or 13 or 32)continue;
            if(b=='~')break;
            if(b=='z')
            {
                if(count!=0)throw new InvalidDataException("Invalid 'z' inside ASCII85Decode tuple.");
                output.Write([0,0,0,0]);
                if(output.Length>limits.MaxStreamBytes)throw new InvalidDataException("ASCII85Decode stream limit exceeded.");
                continue;
            }
            if(b is < (byte)'!' or > (byte)'u')throw new InvalidDataException("Invalid character in ASCII85Decode.");
            group[count++]=b-'!';
            if(count==5)
            {
                ulong val=0;for(var j=0;j<5;j++)val=val*85+(ulong)group[j];
                if(val>uint.MaxValue)throw new InvalidDataException("ASCII85Decode tuple overflow.");
                output.Write([(byte)(val>>24),(byte)(val>>16),(byte)(val>>8),(byte)val]);
                count=0;
                if(output.Length>limits.MaxStreamBytes)throw new InvalidDataException("ASCII85Decode stream limit exceeded.");
            }
        }
        if(count>1)
        {
            for(var j=count;j<5;j++)group[j]=84;
            ulong val=0;for(var j=0;j<5;j++)val=val*85+(ulong)group[j];
            for(var j=0;j<count-1;j++)output.WriteByte((byte)(val>>(24-j*8)));
        }
        return output.ToArray();
    }
    private byte[] DecodeRunLength(byte[] input)
    {
        using var output=new MemoryStream();
        var i=0;
        while(i<input.Length)
        {
            var len=input[i++];
            if(len==128)break;
            if(len<128)
            {
                var count=len+1;
                if(i+count>input.Length)throw new InvalidDataException("RunLengthDecode literal truncated.");
                output.Write(input,i,count);
                i+=count;
            }
            else
            {
                if(i>=input.Length)throw new InvalidDataException("RunLengthDecode run truncated.");
                var count=257-len;
                var val=input[i++];
                for(var k=0;k<count;k++)output.WriteByte(val);
            }
            if(output.Length>limits.MaxStreamBytes)throw new InvalidDataException("RunLengthDecode stream limit exceeded.");
        }
        return output.ToArray();
    }
    private byte[] DecodeLzw(byte[] input,PdfDict? dp)
    {
        var earlyChange=dp is null||!dp.TryGetValue("EarlyChange",out var ecObj)||Resolve(ecObj) is not PdfNumber ec||(int)ec.Value!=0;
        var table=new byte[4096][];
        void ResetTable(){for(var i=0;i<256;i++)table[i]=[(byte)i];table[256]=[];table[257]=[];}
        ResetTable();
        var nextCode=258;
        var codeBits=9;
        var bitPos=0;
        var totalBits=input.Length*8;
        int ReadCode()
        {
            if(bitPos+codeBits>totalBits)return 257;
            var code=0;
            for(var i=0;i<codeBits;i++)
            {
                var bi=bitPos+i;
                code=(code<<1)|((input[bi>>3]>>(7-(bi&7)))&1);
            }
            bitPos+=codeBits;
            return code;
        }
        using var output=new MemoryStream();
        byte[]? prev=null;
        while(true)
        {
            var code=ReadCode();
            if(code==257)break;
            if(code==256){ResetTable();nextCode=258;codeBits=9;prev=null;continue;}
            byte[] entry;
            if(code<nextCode)entry=table[code];
            else if(code==nextCode&&prev is not null){entry=new byte[prev.Length+1];Buffer.BlockCopy(prev,0,entry,0,prev.Length);entry[^1]=prev[0];}
            else throw new InvalidDataException($"Invalid LZWDecode code {code}.");
            output.Write(entry);
            if(output.Length>limits.MaxStreamBytes)throw new InvalidDataException("LZWDecode stream limit exceeded.");
            if(prev is not null&&nextCode<4096)
            {
                var added=new byte[prev.Length+1];
                Buffer.BlockCopy(prev,0,added,0,prev.Length);
                added[^1]=entry[0];
                table[nextCode++]=added;
                var limit=earlyChange?nextCode+1:nextCode;
                if(limit==512&&codeBits==9)codeBits=10;
                else if(limit==1024&&codeBits==10)codeBits=11;
                else if(limit==2048&&codeBits==11)codeBits=12;
            }
            prev=entry;
        }
        return output.ToArray();
    }
    private byte[] DecodeCcittFax(byte[] input,PdfDict streamDict,PdfDict? dp)
    {
        var k=dp is not null&&dp.TryGetValue("K",out var kObj)&&Resolve(kObj) is PdfNumber kn?(int)kn.Value:0;
        var columns=dp is not null&&dp.TryGetValue("Columns",out var cObj)&&Resolve(cObj) is PdfNumber cn?(int)cn.Value:1728;
        var rows=dp is not null&&dp.TryGetValue("Rows",out var rObj)&&Resolve(rObj) is PdfNumber rn?(int)rn.Value
            :(streamDict.TryGetValue("Height",out var hObj)&&Resolve(hObj) is PdfNumber hn?(int)hn.Value:0);
        var eol=dp is not null&&dp.TryGetValue("EndOfLine",out var eolObj)&&Resolve(eolObj) is PdfBool { Value: true };
        var align=dp is not null&&dp.TryGetValue("EncodedByteAlign",out var alObj)&&Resolve(alObj) is PdfBool { Value: true };
        var eob=dp is null||!dp.TryGetValue("EndOfBlock",out var eobObj)||Resolve(eobObj) is not PdfBool { Value: false };
        var blackIs1=dp is not null&&dp.TryGetValue("BlackIs1",out var bObj)&&Resolve(bObj) is PdfBool { Value: true };
        return PdfCcittFaxDecoder.Decode(input,columns,rows,k,eol,align,eob,blackIs1,limits.MaxStreamBytes);
    }
    private byte[] DecodeJpx(byte[] input,PdfDict dict)
    {
        var decoded=Ofdrw.Imaging.Jpeg2000Decoder.Decode(input,new(MaxPixels:Math.Max(1,(int)Math.Min(16_777_216L,limits.MaxStreamBytes/3))));
        var isGray=dict.TryGetValue("ColorSpace",out var csObj)&&Resolve(csObj) is PdfName { Value: "DeviceGray" }||decoded.Components==1;
        var px=decoded.Width*decoded.Height;
        if(isGray)
        {
            var gray=new byte[px];
            for(var i=0;i<px;i++)gray[i]=decoded.Rgba[i*4];
            return gray;
        }
        var rgb=new byte[px*3];
        for(var i=0;i<px;i++){rgb[i*3]=decoded.Rgba[i*4];rgb[i*3+1]=decoded.Rgba[i*4+1];rgb[i*3+2]=decoded.Rgba[i*4+2];}
        return rgb;
    }
    private byte[] DecodeJbig2(byte[] input,PdfDict? dp)
    {
        byte[] globals=[];
        if(dp is not null&&dp.TryGetValue("JBIG2Globals",out var gObj)&&Resolve(gObj) is PdfStream gStream)
            globals=DecodeStream(gStream);
        var decoded=Ofdrw.Imaging.Jbig2Decoder.DecodeEmbedded(input,globals,new(MaxPixels:Math.Max(1,Math.Min(16_777_216L,limits.MaxStreamBytes*8L))));
        var rowBytes=(decoded.Width+7)/8;
        var outBytes=new byte[rowBytes*decoded.Height];
        // Pack 1bpp MSB-first matching PDF DeviceGray 1bpc default Decode [0 1]: 0=black, 1=white.
        for(var y=0;y<decoded.Height;y++)
        {
            var rOff=y*rowBytes;
            var pOff=y*decoded.Width;
            for(var x=0;x<decoded.Width;x++)
            {
                if(decoded.Rgba[(pOff+x)*4]>=128)outBytes[rOff+(x>>3)]|=(byte)(0x80>>(x&7));
            }
        }
        return outBytes;
    }
    internal byte[] ReadDecodedContent(PdfDict page)
    {
        if(!page.TryGetValue("Contents",out var contentsObj))return [];
        var contents=Resolve(contentsObj);var list=contents is PdfArray array?array.Items:[contentsObj];using var output=new MemoryStream();
        foreach(var item in list)
        {
            if(Resolve(item) is not PdfStream stream)throw new InvalidDataException("PDF page content is not a stream.");
            var streamData=DecodeStream(stream);
            if(output.Length+streamData.Length>limits.MaxStreamBytes)throw new InvalidDataException("PDF decoded content limit exceeded.");output.Write(streamData);
        }
        return output.ToArray();
    }
    private PdfDict? EffectiveResources(PdfDict pageOrForm)
    {
        if(pageOrForm.TryGetValue("Resources",out var resourcesObj))
            return Resolve(resourcesObj) as PdfDict??throw new InvalidDataException("PDF page Resources is not a dictionary.");
        return inheritedResources.TryGetValue(pageOrForm,out var inherited)?inherited:null;
    }
    internal PdfDict? ResourceFonts(PdfDict page)
    {
        var resources=EffectiveResources(page);if(resources is null)return null;
        if(!resources.TryGetValue("Font",out var fontsObj))return null;
        return Resolve(fontsObj) as PdfDict??throw new InvalidDataException("PDF Resources /Font is not a dictionary.");
    }
    internal PdfDict? ResourceXObjects(PdfDict page)
    {
        var resources=EffectiveResources(page);if(resources is null)return null;
        if(!resources.TryGetValue("XObject",out var xobj))return null;
        return Resolve(xobj) as PdfDict??throw new InvalidDataException("PDF Resources /XObject is not a dictionary.");
    }
    internal PdfDict? ResourceExtGStates(PdfDict page)
    {
        var resources=EffectiveResources(page);if(resources is null)return null;
        if(!resources.TryGetValue("ExtGState",out var gsObj))return null;
        return Resolve(gsObj) as PdfDict??throw new InvalidDataException("PDF Resources /ExtGState is not a dictionary.");
    }
    internal PdfDict? ResourceColorSpaces(PdfDict page)
    {
        var resources=EffectiveResources(page);if(resources is null)return null;
        if(!resources.TryGetValue("ColorSpace",out var csObj))return null;
        return Resolve(csObj) as PdfDict??throw new InvalidDataException("PDF Resources /ColorSpace is not a dictionary.");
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
    private static readonly UTF8Encoding StrictUtf8=new(encoderShouldEmitUTF8Identifier:false,throwOnInvalidBytes:true);
    internal string ReadName()
    {
        if(Peek()!='/')throw new InvalidDataException("PDF name is missing.");
        position++;
        using var output=new MemoryStream();
        while(position<data.Length&&data[position] is not (0 or 9 or 10 or 12 or 13 or 32 or (byte)'/' or (byte)'[' or (byte)']' or (byte)'<' or (byte)'>' or (byte)'(' or (byte)')' or (byte)'{' or (byte)'}'))
        {
            var ch=data[position++];
            if(ch=='#'&&position+1<data.Length)
            {
                var hi=Hex(data[position]);var lo=Hex(data[position+1]);
                if(hi>=0&&lo>=0){output.WriteByte((byte)((hi<<4)|lo));position+=2;continue;}
            }
            output.WriteByte(ch);
        }
        var raw=output.ToArray();
        try{return StrictUtf8.GetString(raw);}
        catch(DecoderFallbackException)
        {
            var gbk=CodePagesEncodingProvider.Instance.GetEncoding(54936)??CodePagesEncodingProvider.Instance.GetEncoding(936);
            return gbk is not null?gbk.GetString(raw):Encoding.UTF8.GetString(raw);
        }
    }
    internal byte[] ReadLiteralString()
    {
        if(Peek()!='(')throw new InvalidDataException("PDF literal string is missing.");position++;using var output=new MemoryStream();var depth=1;
        while(position<data.Length)
        {
            var b=data[position++];if(b=='\\'){if(position>=data.Length)break;var escaped=data[position++];switch(escaped){case (byte)'n':output.WriteByte(10);break;case (byte)'r':output.WriteByte(13);break;case (byte)'t':output.WriteByte(9);break;case (byte)'b':output.WriteByte(8);break;case (byte)'f':output.WriteByte(12);break;case (byte)'(':output.WriteByte((byte)'(');break;case (byte)')':output.WriteByte((byte)')');break;case (byte)'\\':output.WriteByte((byte)'\\');break;case (byte)'\n':break;case (byte)'\r':if(position<data.Length&&data[position]==10)position++;break;default:if(escaped is >= (byte)'0' and <= (byte)'7'){var value=escaped-'0';var count=0;while(count<2&&position<data.Length&&data[position] is >= (byte)'0' and <= (byte)'7'){value=value*8+data[position++]-'0';count++;}output.WriteByte((byte)(value&0xFF));}else output.WriteByte(escaped);break;}continue;}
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
