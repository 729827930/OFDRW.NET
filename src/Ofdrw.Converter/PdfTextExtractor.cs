using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Ofdrw.Converter;

public sealed record PdfTextLimits(int MaxPages=4096,int MaxBlocks=100000,int MaxCharacters=1000000,int MaxContentBytes=64*1024*1024)
{
    public bool AllowTransformedTextMatrix { get; init; }
    public bool AllowType3Fonts { get; init; }
}

public sealed record PdfTextPage(int PageNumber,IReadOnlyList<string> Blocks);

/// <summary>Bounded PDF text extraction for simple fonts: Type1/TrueType/MMType1 with WinAnsi fallback
/// or single-byte ToUnicode CMaps, and Type0 fonts with a ToUnicode CMap. Type3/unsupported encodings,
/// missing ToUnicode for Type0, malformed CMaps and unsupported filters refuse. No layout reconstruction,
/// No OFD writing and no external PDF interoperability claim.</summary>
public sealed record PdfTextResult(int PageCount,bool TextExtractionSupported,IReadOnlyList<PdfTextPage> Pages);

/// <summary>Font metadata extracted from a PDF font dictionary and its descriptor.</summary>
public sealed record PdfFontReference(
    string RawName,
    string FamilyName,
    bool IsBold,
    bool IsItalic,
    int? FontWeight = null,
    bool HasEmbeddedFont = false);

public static class PdfTextExtractor
{
    public static PdfTextResult Extract(ReadOnlySpan<byte> pdf,PdfTextLimits? limits=null)
    {
        limits??=new();if(limits.MaxPages<1||limits.MaxBlocks<1||limits.MaxCharacters<1||limits.MaxContentBytes<1)throw new ArgumentOutOfRangeException(nameof(limits));
        var reader=PdfInput.OpenReader(pdf,new(),out var pages);var result=pages.Select((page,index)=>ExtractPage(reader,page,index+1,limits)).ToArray();
        return new(result.Length,true,Array.AsReadOnly(result));
    }

    private sealed record Type3FontData(
        double[] FontMatrix,
        PdfDict CharProcs,
        string?[] GlyphNames,
        int FirstChar,
        double[] Widths,
        PdfDict? Resources);

    private sealed record FontInfo(
        string Type,
        IReadOnlyDictionary<int,string>? ToUnicode,
        int CodeSize,
        char[]? EncodingTable,
        Encoding? PredefinedEncoding = null,
        PdfFontReference? Reference = null,
        byte[]? EmbeddedTrueTypeBytes = null,
        Type3FontData? Type3 = null);

    private static string ReadOperator(byte[] content,ref int at)
    {
        var start=at;
        if(content[at] is (byte)'\'' or (byte)'"'){at++;return Encoding.ASCII.GetString(content,start,1);}
        while(at<content.Length&&char.IsLetter((char)content[at]))at++;
        if(at<content.Length&&content[at]==(byte)'*')at++;
        return Encoding.ASCII.GetString(content,start,at-start);
    }

    private static PdfTextPage ExtractPage(PdfReader reader,PdfDict page,int pageNumber,PdfTextLimits limits)
    {
        var fonts=reader.ResourceFonts(page);var fontCache=new Dictionary<string,FontInfo>(StringComparer.Ordinal);var blocks=new List<string>();var characters=0;
        var content=reader.ReadDecodedContent(page);if(content.Length>limits.MaxContentBytes)throw new InvalidDataException("PDF text content byte limit exceeded.");
        var currentFont=default(FontInfo);var at=0;var lastName=default(string);var lastString=default(byte[]);var lastArray=default(List<byte[]>);var array=default(List<byte[]>);
        while(at<content.Length)
        {
            var b=content[at];
            if(b is 0 or 9 or 10 or 12 or 13 or 32){at++;continue;}
            if(b=='%'){while(at<content.Length&&content[at] is not (10 or 13))at++;continue;}
            if(b=='('){var cursor=new Cursor(content,at);lastString=cursor.ReadLiteralString();at=cursor.Position;if(array!=null)array.Add(lastString);continue;}
            if(b=='<'){var cursor=new Cursor(content,at);lastString=cursor.ReadHexString();at=cursor.Position;if(array!=null)array.Add(lastString);continue;}
            if(b=='['){array=[];at++;continue;}
            if(b==']'){lastArray=array;array=null;at++;continue;}
            if(b=='/'){var cursor=new Cursor(content,at);lastName=cursor.ReadName();at=cursor.Position;continue;}
            if(b is (byte)'+' or (byte)'-' or (byte)'.' or >= (byte)'0' and <= (byte)'9'){var cursor=new Cursor(content,at);_=cursor.ReadNumberToken();at=cursor.Position;continue;}
            if(char.IsLetter((char)b)||b is (byte)'\'' or (byte)'"')
            {
                var op=ReadOperator(content,ref at);
                switch(op)
                {
                    case "Tf":
                        if(lastName is null)throw new InvalidDataException("PDF Tf operator has no font name.");
                        if(currentFont is null||!fontCache.TryGetValue(lastName,out currentFont))
                        {
                            if(fonts is null||!fonts.TryGetValue(lastName,out var fontObj))throw new InvalidDataException("PDF content references an undeclared font: "+lastName);
                            var dict=reader.Resolve(fontObj) as PdfDict??throw new InvalidDataException("PDF font resource is not a dictionary.");
                            currentFont=ParseFont(reader,dict);fontCache[lastName]=currentFont;
                        }
                        break;
                    case "Tj":
                        if(currentFont is null)throw new InvalidDataException("PDF text operator appears before Tf.");
                        if(lastString is null)throw new InvalidDataException("PDF Tj operator has no string.");
                        Emit(Map(reader,currentFont,lastString),blocks,ref characters,limits);
                        break;
                    case "TJ":
                        if(currentFont is null)throw new InvalidDataException("PDF text operator appears before Tf.");
                        if(lastArray is null)throw new InvalidDataException("PDF TJ operator has no array.");
                        var joined=new List<byte>();foreach(var part in lastArray)joined.AddRange(part);Emit(Map(reader,currentFont,joined.ToArray()),blocks,ref characters,limits);
                        break;
                    case "'":
                    case "\"":
                        if(currentFont is null||lastString is null)throw new InvalidDataException("PDF quote text operator is malformed.");
                        Emit(Map(reader,currentFont,lastString),blocks,ref characters,limits);
                        break;
                }
                lastName=null;lastString=null;lastArray=null;continue;
            }
            at++;
        }
        return new(pageNumber,blocks.AsReadOnly());
    }

    private static void Emit(string text,List<string> blocks,ref int characters,PdfTextLimits limits)
    {
        if(text.Length==0)return;characters=checked(characters+text.Length);if(characters>limits.MaxCharacters)throw new InvalidDataException("PDF text character limit exceeded.");if(blocks.Count+1>limits.MaxBlocks)throw new InvalidDataException("PDF text block limit exceeded.");blocks.Add(text);
    }

    internal sealed record PdfTextRun(string Text,double X,double Y,double Size,PdfFontReference? Font=null,byte[]? EmbeddedFontBytes=null,bool IsStroked=false,double M11=1,double M12=0,double M21=0,double M22=1,bool IsInvisible=false);

    internal static IReadOnlyList<PdfTextRun> Layout(
        PdfReader reader,
        PdfDict page,
        PdfTextLimits limits,
        bool allowGraphicsOperators=false,
        bool allowClipOperators=false,
        List<ExtractedPdfPath>? type3Paths=null,
        List<ExtractedPdfImage>? type3Images=null,
        double pageWidthPt=0,
        double pageHeightPt=0,
        List<string>? diagnostics=null)
    {
        var fonts=reader.ResourceFonts(page);
        var content=reader.ReadDecodedContent(page);
        var runs=new List<PdfTextRun>();
        LayoutStream(reader,content,fonts,limits,(1,0,0,1,0,0),allowGraphicsOperators,allowClipOperators,runs,type3Paths,type3Images,pageWidthPt,pageHeightPt,diagnostics);
        return runs.AsReadOnly();
    }

    internal static void LayoutStream(
        PdfReader reader,
        byte[] content,
        PdfDict? fonts,
        PdfTextLimits limits,
        (double A,double B,double C,double D,double E,double F) initialCtm,
        bool allowGraphicsOperators,
        bool allowClipOperators,
        List<PdfTextRun> runs,
        List<ExtractedPdfPath>? type3Paths=null,
        List<ExtractedPdfImage>? type3Images=null,
        double pageWidthPt=0,
        double pageHeightPt=0,
        List<string>? diagnostics=null)
    {
        var cache=new Dictionary<string,FontInfo>(StringComparer.Ordinal);
        var type3Logged=new HashSet<string>(StringComparer.Ordinal);
        if(content.Length>limits.MaxContentBytes)throw new InvalidDataException("PDF text content byte limit exceeded.");
        var currentFont=default(FontInfo);var currentFontName="";var lastName=default(string);var lastString=default(byte[]);var lastArray=default(List<object>);var array=default(List<object>);var numbers=new List<double>();
        var lineX=0d;var lineY=0d;var tlmX=0d;var tlmY=0d;var a=1d;var bTm=0d;var cTm=0d;var d=1d;var size=0d;var leading=0d;var tr=0;
        var ctm=initialCtm;
        var stateStack=new Stack<((double A,double B,double C,double D,double E,double F) Ctm,int Tr)>();
        static (double A,double B,double C,double D,double E,double F) Mul((double A,double B,double C,double D,double E,double F) m,(double A,double B,double C,double D,double E,double F) c)
            =>(m.A*c.A+m.B*c.C,m.A*c.B+m.B*c.D,m.C*c.A+m.D*c.C,m.C*c.B+m.D*c.D,m.E*c.A+m.F*c.C+c.E,m.E*c.B+m.F*c.D+c.F);
        void EmitTextBytes(byte[] bytes,double xOverride,double yOverride)
        {
            if(currentFont is null)throw new InvalidDataException("PDF text operator lacks font.");
            var text=Map(reader,currentFont,bytes);
            var mA=a*ctm.A+bTm*ctm.C;var mB=a*ctm.B+bTm*ctm.D;
            var mC=cTm*ctm.A+d*ctm.C;var mD=cTm*ctm.B+d*ctm.D;
            var scale=Math.Max(Math.Sqrt(mA*mA+mB*mB),Math.Sqrt(mC*mC+mD*mD));
            if(scale<=0||size<=0)throw new InvalidDataException("PDF text matrix/size is invalid.");
            var wx=xOverride*ctm.A+yOverride*ctm.C+ctm.E;
            var wy=xOverride*ctm.B+yOverride*ctm.D+ctm.F;
            var fontRef=currentFont.Reference;
            if(tr==2&&fontRef is not null)
                fontRef=fontRef with{IsBold=true,FontWeight=Math.Max(fontRef.FontWeight??700,700)};
            else if(tr==2)
                fontRef=new PdfFontReference("","" ,IsBold:true,IsItalic:false,FontWeight:700);

            if(currentFont.Type3 is { } t3)
            {
                if(type3Paths is not null&&pageWidthPt>0&&pageHeightPt>0)
                {
                    var fm=t3.FontMatrix;
                    var gx=xOverride;
                    for(var bi=0;bi<bytes.Length;bi++)
                    {
                        var code=bytes[bi];
                        var gName=t3.GlyphNames[code];
                        if(gName is not null&&t3.CharProcs.TryGetValue(gName,out var cpRef)&&reader.Resolve(cpRef) is PdfStream cpStm)
                        {
                            var cpBytes=reader.DecodeStream(cpStm);
                            var glyphScaleTm=(a*size,bTm*size,cTm*size,d*size,gx,yOverride);
                            var glyphFm=(fm[0],fm[1],fm[2],fm[3],fm[4],fm[5]);
                            var gCtm=Mul(Mul(glyphFm,glyphScaleTm),ctm);
                            var mat=new Ofdrw.Core.AffineMatrix(gCtm.A,gCtm.B,gCtm.C,gCtm.D,gCtm.E,gCtm.F);
                            PdfGraphicsExtractor.ExtractSubStream(reader,cpBytes,t3.Resources,mat,pageWidthPt,pageHeightPt,limits,allowClipOperators,allowSoftMaskAndBlendDegradation:true,diagnostics,type3Paths,type3Images??[]);
                        }
                        var wIdx=code-t3.FirstChar;
                        var adv=wIdx>=0&&wIdx<t3.Widths.Length?t3.Widths[wIdx]*fm[0]*size*a:0.6*size*a;
                        gx+=adv;
                    }
                    if(type3Logged.Add(currentFontName))
                        diagnostics?.Add($"Converted Type3 font '/{currentFontName}' glyph(s) to vector outlines with searchable invisible text.");
                }
                if(text.Length>0)
                {
                    if(runs.Count+1>limits.MaxBlocks)throw new InvalidDataException("PDF text run limit exceeded.");
                    runs.Add(new(text,wx,wy,size*scale,fontRef,currentFont.EmbeddedTrueTypeBytes,IsStroked:false,M11:mA/scale,M12:-mB/scale,M21:-mC/scale,M22:mD/scale,IsInvisible:true));
                }
                return;
            }

            if(text.Length==0)return;
            if(runs.Count+1>limits.MaxBlocks)throw new InvalidDataException("PDF text run limit exceeded.");
            runs.Add(new(text,wx,wy,size*scale,fontRef,currentFont.EmbeddedTrueTypeBytes,IsStroked:tr==2,M11:mA/scale,M12:-mB/scale,M21:-mC/scale,M22:mD/scale));
        }
        void Emit()
        {
            if(currentFont is null||lastString is null)throw new InvalidDataException("PDF text operator lacks font or string.");
            EmitTextBytes(lastString,lineX,lineY);
        }
        var at=0;
        while(at<content.Length)
        {
            var b=content[at];
            if(b is 0 or 9 or 10 or 12 or 13 or 32){at++;continue;}
            if(b=='%'){while(at<content.Length&&content[at] is not (10 or 13))at++;continue;}
            if(b=='('){var cursor=new Cursor(content,at);lastString=cursor.ReadLiteralString();at=cursor.Position;if(array!=null)array.Add(lastString);continue;}
            if(b=='<'){var cursor=new Cursor(content,at);lastString=cursor.ReadHexString();at=cursor.Position;if(array!=null)array.Add(lastString);continue;}
            if(b=='['){array=[];at++;continue;}
            if(b==']'){lastArray=array;array=null;at++;continue;}
            if(b=='/'){var cursor=new Cursor(content,at);lastName=cursor.ReadName();at=cursor.Position;continue;}
            if(b is (byte)'+' or (byte)'-' or (byte)'.' or >= (byte)'0' and <= (byte)'9')
            {
                var cursor=new Cursor(content,at);var token=cursor.ReadNumberToken();at=cursor.Position;var num=double.Parse(token,CultureInfo.InvariantCulture);if(array!=null)array.Add(num);else numbers.Add(num);continue;
            }
            if(char.IsLetter((char)b)||b is (byte)'\'' or (byte)'"')
            {
                var op=ReadOperator(content,ref at);
                switch(op)
                {
                    case "q":if(stateStack.Count>=64)throw new InvalidDataException("PDF graphics state stack overflow.");stateStack.Push((ctm,tr));break;
                    case "Q":if(stateStack.Count==0)throw new InvalidDataException("PDF unmatched Q operator.");(ctm,tr)=stateStack.Pop();break;
                    case "Tr":if(numbers.Count>=1)tr=(int)Math.Round(numbers[^1]);break;
                    case "cm":
                        if(!allowGraphicsOperators)throw new NotSupportedException("PDF graphics operator is unsupported in this text-only conversion: "+op);
                        if(numbers.Count<6)throw new InvalidDataException("PDF cm operator is malformed.");
                        ctm=Mul((numbers[^6],numbers[^5],numbers[^4],numbers[^3],numbers[^2],numbers[^1]),ctm);
                        break;
                    case "BT":lineX=lineY=tlmX=tlmY=0;a=d=1;bTm=cTm=0;numbers.Clear();break;
                    case "Tf":if(lastName is null||numbers.Count<1)throw new InvalidDataException("PDF Tf is malformed.");size=numbers[^1];currentFontName=lastName;if(currentFont is null||!cache.TryGetValue(lastName,out currentFont)){if(fonts is null||!fonts.TryGetValue(lastName,out var fontObj))throw new InvalidDataException("PDF content references an undeclared font: "+lastName);var dict=reader.Resolve(fontObj) as PdfDict??throw new InvalidDataException("PDF font resource is not a dictionary.");currentFont=ParseFont(reader,dict,limits.AllowType3Fonts);cache[lastName]=currentFont;}break;
                    case "Td":case "TD":
                        if(numbers.Count<2)throw new InvalidDataException("PDF Td is malformed.");
                        var tx=numbers[^2];var ty=numbers[^1];
                        if(op=="TD")leading=-ty;
                        tlmX+=tx*a;tlmY+=ty*d;lineX=tlmX;lineY=tlmY;
                        break;
                    case "TL":if(numbers.Count<1)throw new InvalidDataException("PDF TL is malformed.");leading=numbers[^1];break;
                    case "Tm":if(numbers.Count<6)throw new InvalidDataException("PDF Tm is malformed.");if((numbers[^5]!=0||numbers[^4]!=0)&&!limits.AllowTransformedTextMatrix)throw new NotSupportedException("Rotated/sheared PDF text matrices are unsupported.");a=numbers[^6];bTm=numbers[^5];cTm=numbers[^4];d=numbers[^3];lineX=tlmX=numbers[^2];lineY=tlmY=numbers[^1];break;
                    case "T*":tlmY-=leading;lineX=tlmX;lineY=tlmY;break;
                    case "Tj":Emit();break;
                    case "TJ":
                        if(lastArray is null)throw new InvalidDataException("PDF TJ array is missing.");
                        var pendingBytes=new List<byte>();var tjX=lineX;
                        foreach(var part in lastArray)
                        {
                            if(part is byte[] bs)pendingBytes.AddRange(bs);
                            else if(part is double adj)
                            {
                                if(pendingBytes.Count>0){EmitTextBytes(pendingBytes.ToArray(),tjX,lineY);tjX+=(pendingBytes.Count/(double)currentFont!.CodeSize)*size*0.6*a;pendingBytes.Clear();}
                                tjX+=(-adj/1000.0)*size*a;
                            }
                        }
                        if(pendingBytes.Count>0)EmitTextBytes(pendingBytes.ToArray(),tjX,lineY);
                        break;
                    case "'":tlmY-=leading;lineX=tlmX;lineY=tlmY;Emit();break;
                    case "\"":if(numbers.Count<2)throw new InvalidDataException("PDF quote operator is malformed.");tlmY-=leading;lineX=tlmX;lineY=tlmY;Emit();break;
                    case "re":case "S":case "s":case "f":case "F":case "f*":case "B":case "B*":case "b":case "b*":case "m":case "l":case "c":case "v":case "y":case "Do":
                    case "gs":case "k":case "K":case "cs":case "CS":case "sc":case "SC":case "scn":case "SCN":case "J":case "j":case "d":case "M":case "ri":case "i":
                        if(!allowGraphicsOperators)throw new NotSupportedException("PDF graphics operator is unsupported in this text-only conversion: "+op);
                        break;
                    case "W":case "W*":if(!allowClipOperators)throw new NotSupportedException("PDF graphics operator is unsupported in this conversion: "+op);break;
                    case "BI":
                        if(!allowGraphicsOperators)throw new NotSupportedException("PDF graphics operator is unsupported in this conversion: "+op);
                        SkipInlineImage(content,ref at);
                        break;
                    case "sh":throw new NotSupportedException("PDF graphics operator is unsupported in this conversion: "+op);
                }
                numbers.Clear();lastName=null;lastString=null;lastArray=null;continue;
            }
            at++;
        }
    }
    private static FontInfo ParseFont(PdfReader reader,PdfDict font,bool allowType3Fonts=false)
    {
        var subtype=reader.Resolve(font.TryGetValue("Subtype",out var subtypeObj)?subtypeObj:throw new InvalidDataException("PDF font has no Subtype.")) as PdfName??throw new InvalidDataException("PDF font Subtype is not a name.");
        var type=subtype.Value;var codeSize=type=="Type0"?2:1;
        if(type=="Type3")
        {
            if(!allowType3Fonts)throw new NotSupportedException("PDF font type is unsupported for text extraction: "+type);
            return ParseType3Font(reader,font);
        }
        if(type is not ("Type1" or "TrueType" or "MMType1" or "Type0"))throw new NotSupportedException("PDF font type is unsupported for text extraction: "+type);
        IReadOnlyDictionary<int,string>? toUnicode=null;
        if(font.TryGetValue("ToUnicode",out var cmapObj))
        {
            if(reader.Resolve(cmapObj) is not PdfStream cmapStream)throw new InvalidDataException("PDF ToUnicode is not a stream.");
            toUnicode=ParseCMap(reader.DecodeStream(cmapStream));
        }
        Encoding? predefinedEncoding=null;
        if(type=="Type0"&&toUnicode is null)
        {
            if(font.TryGetValue("Encoding",out var encObj)&&reader.Resolve(encObj) is PdfName encName)
            {
                predefinedEncoding=encName.Value switch
                {
                    "GBK-EUC-H" or "GBK-EUC-V" or "GB-EUC-H" or "GB-EUC-V" or "GBpc-EUC-H" or "GBpc-EUC-V"
                        =>CodePagesEncodingProvider.Instance.GetEncoding(936),
                    "GBK2K-H" or "GBK2K-V"
                        =>CodePagesEncodingProvider.Instance.GetEncoding(54936)??CodePagesEncodingProvider.Instance.GetEncoding(936),
                    "UniGB-UCS2-H" or "UniGB-UCS2-V" or "UniGB-UTF16-H" or "UniGB-UTF16-V"
                        =>Encoding.BigEndianUnicode,
                    _=>null
                };
            }
            if(predefinedEncoding is null)
                throw new NotSupportedException("Type0 PDF fonts require a ToUnicode CMap for text extraction.");
        }
        var encodingTable=type=="Type0"?null:PdfFontEncoding.ResolveEncoding(reader,font);
        var (reference,embeddedBytes)=ParseFontMetadata(reader,font,type);
        return new(type,toUnicode,codeSize,encodingTable,predefinedEncoding,reference,embeddedBytes);
    }

    private static FontInfo ParseType3Font(PdfReader reader,PdfDict font)
    {
        double[] fontMatrix=[0.001,0,0,0.001,0,0];
        if(font.TryGetValue("FontMatrix",out var fmObj)&&reader.Resolve(fmObj) is PdfArray fmArr&&fmArr.Items.Count==6)
        {
            for(var i=0;i<6;i++)
                if(reader.Resolve(fmArr.Items[i]) is PdfNumber fn)fontMatrix[i]=fn.Value;
        }
        var charProcs=font.TryGetValue("CharProcs",out var cpObj)&&reader.Resolve(cpObj) is PdfDict cpDict
            ? cpDict
            : new PdfDict();
        var glyphNames=new string?[256];
        for(var c=32;c<=126;c++)glyphNames[c]=((char)c).ToString();
        if(font.TryGetValue("Encoding",out var encObj)&&reader.Resolve(encObj) is PdfDict encDict
            &&encDict.TryGetValue("Differences",out var diffObj)&&reader.Resolve(diffObj) is PdfArray diffArr)
        {
            var code=0;
            foreach(var item in diffArr.Items)
            {
                var r=reader.Resolve(item);
                if(r is PdfNumber dn)code=(int)dn.Value;
                else if(r is PdfName gn&&code is >=0 and <=255){glyphNames[code]=gn.Value;code++;}
            }
        }
        var firstChar=font.TryGetValue("FirstChar",out var fcObj)&&reader.Resolve(fcObj) is PdfNumber fcNum?(int)fcNum.Value:0;
        double[] widths=[];
        if(font.TryGetValue("Widths",out var wObj)&&reader.Resolve(wObj) is PdfArray wArr)
            widths=wArr.Items.Select(x=>reader.Resolve(x) is PdfNumber wn?wn.Value:600d).ToArray();
        IReadOnlyDictionary<int,string>? toUnicode=null;
        if(font.TryGetValue("ToUnicode",out var cmapObj)&&reader.Resolve(cmapObj) is PdfStream cmapStream)
            toUnicode=ParseCMap(reader.DecodeStream(cmapStream));
        var encTable=PdfFontEncoding.ResolveEncoding(reader,font);
        var res=font.TryGetValue("Resources",out var resObj)?reader.Resolve(resObj) as PdfDict:null;
        return new("Type3",toUnicode,1,encTable,null,null,null,new Type3FontData(fontMatrix,charProcs,glyphNames,firstChar,widths,res));
    }

    private static (PdfFontReference Reference,byte[]? EmbeddedBytes) ParseFontMetadata(PdfReader reader,PdfDict font,string type)
    {
        var rawName=font.TryGetValue("BaseFont",out var baseFontObj)&&reader.Resolve(baseFontObj) is PdfName baseFontName?baseFontName.Value:"";
        PdfDict? descriptor=null;
        if(type=="Type0"&&font.TryGetValue("DescendantFonts",out var descObj)&&reader.Resolve(descObj) is PdfArray descArr&&descArr.Items.Count>0)
        {
            if(reader.Resolve(descArr.Items[0]) is PdfDict cidFont)
            {
                if(string.IsNullOrEmpty(rawName)&&cidFont.TryGetValue("BaseFont",out var cidNameObj)&&reader.Resolve(cidNameObj) is PdfName cidName)
                    rawName=cidName.Value;
                if(cidFont.TryGetValue("FontDescriptor",out var cidDescObj)&&reader.Resolve(cidDescObj) is PdfDict cidDesc)
                    descriptor=cidDesc;
            }
        }
        if(descriptor is null&&font.TryGetValue("FontDescriptor",out var fdObj)&&reader.Resolve(fdObj) is PdfDict fd)
            descriptor=fd;
        int? fontWeight=null;var flags=0;double italicAngle=0;byte[]? embedded=null;
        if(descriptor is not null)
        {
            if(descriptor.TryGetValue("FontWeight",out var fwObj)&&reader.Resolve(fwObj) is PdfNumber fwNum&&double.IsFinite(fwNum.Value))
                fontWeight=(int)Math.Round(fwNum.Value);
            if(descriptor.TryGetValue("Flags",out var flObj)&&reader.Resolve(flObj) is PdfNumber flNum&&double.IsFinite(flNum.Value))
                flags=(int)Math.Round(flNum.Value);
            if(descriptor.TryGetValue("ItalicAngle",out var iaObj)&&reader.Resolve(iaObj) is PdfNumber iaNum&&double.IsFinite(iaNum.Value))
                italicAngle=iaNum.Value;
            if(descriptor.TryGetValue("FontFile2",out var ff2Obj)&&reader.Resolve(ff2Obj) is PdfStream ff2Stream)
            {
                try{embedded=reader.DecodeStream(ff2Stream);}
                catch(Exception ex) when(ex is InvalidDataException or NotSupportedException){embedded=null;}
            }
        }
        var stripped=Regex.Replace(rawName,@"^[A-Z]{6}\+","");
        var isBold=(fontWeight is>=600)
            ||(flags&0x40000)!=0
            ||Regex.IsMatch(stripped,@"(?:[,\-_]|^)(?:BoldItalic|BoldOblique|Bold|Heavy|Black|DemiBold|SemiBold|粗体)(?:[,\-_]|$)|Bold",RegexOptions.IgnoreCase);
        var isItalic=(flags&0x40)!=0
            ||italicAngle<-1.0
            ||Regex.IsMatch(stripped,@"(?:[,\-_]|^)(?:BoldItalic|BoldOblique|Italic|Oblique)(?:[,\-_]|$)|Italic|Oblique",RegexOptions.IgnoreCase);
        var family=stripped;
        while(true)
        {
            var next=Regex.Replace(family,@"(?:[,\-_](?:BoldItalic|BoldOblique|Bold|Italic|Oblique|Regular|Medium|DemiBold|SemiBold|Heavy|Black|Normal|Light|Roman))$","",RegexOptions.IgnoreCase).Trim();
            if(next.Length==0||next==family)break;
            family=next;
        }
        return (new PdfFontReference(rawName,family,isBold,isItalic,fontWeight??(isBold?700:null),embedded is not null),embedded);
    }

    internal static void SkipInlineImage(byte[] content,ref int at)
    {
        // Advance past inline image dictionary to "ID" followed by one whitespace byte, then find whitespace + "EI" + (whitespace or EOF).
        while(at<content.Length)
        {
            if(content[at]==(byte)'I'&&at+1<content.Length&&content[at+1]==(byte)'D')
            {
                var prevOk=at==0||content[at-1] is 0 or 9 or 10 or 12 or 13 or 32 or (byte)']' or (byte)'>' or (byte)')';
                var nextOk=at+2<content.Length&&content[at+2] is 0 or 9 or 10 or 12 or 13 or 32;
                if(prevOk&&nextOk)
                {
                    at+=2;
                    if(at<content.Length&&content[at]==13&&at+1<content.Length&&content[at+1]==10)at+=2;
                    else if(at<content.Length)at++;
                    break;
                }
            }
            at++;
        }
        while(at+2<=content.Length)
        {
            if(content[at]==(byte)'E'&&content[at+1]==(byte)'I')
            {
                var prevOk=at>0&&content[at-1] is 0 or 9 or 10 or 12 or 13 or 32;
                var nextOk=at+2>=content.Length||content[at+2] is 0 or 9 or 10 or 12 or 13 or 32;
                if(prevOk&&nextOk){at+=2;return;}
            }
            at++;
        }
        throw new InvalidDataException("PDF inline image BI..ID..EI is unterminated.");
    }

    private static string Map(PdfReader reader,FontInfo font,byte[] bytes)
    {
        if(font.PredefinedEncoding is not null)return font.PredefinedEncoding.GetString(bytes);
        var builder=new StringBuilder();
        for(var at=0;at<bytes.Length;)
        {
            var code=0;var size=font.CodeSize;if(at+size>bytes.Length)throw new InvalidDataException("PDF text code is truncated.");
            for(var i=0;i<size;i++)code=(code<<8)|bytes[at+i];at+=size;
            if(font.ToUnicode is not null)
            {
                if(!font.ToUnicode.TryGetValue(code,out var mapped))throw new InvalidDataException($"PDF text code {code} is missing from ToUnicode.");
                builder.Append(mapped);
            }
            else if(font.EncodingTable is not null&&code is >=0 and <=255)
            {
                var ch=font.EncodingTable[code];
                if(ch!='\0')builder.Append(ch);
            }
            else
            {
                if(code is >=32 and <=126 or >=160 and <=255)builder.Append((char)code);
            }
        }
        return builder.ToString();
    }

    private static IReadOnlyDictionary<int,string> ParseCMap(byte[] data)
    {
        var text=Encoding.Latin1.GetString(data);var tokens=Regex.Matches(text,@"<([0-9A-Fa-f\s]*)>|[A-Za-z]+|\[|\]").Select(m=>m.Value).ToList();
        var map=new Dictionary<int,string>();var at=0;
        static int Code(string hex){var clean=Regex.Replace(hex,"\\s","");var value=0;for(var i=0;i<clean.Length;i++)value=(value<<4)+Convert.ToInt32(clean[i].ToString(),16);return value;}
        static string Unicode(string hex){var clean=Regex.Replace(hex,"\\s","");if(clean.Length%4!=0)throw new InvalidDataException("PDF ToUnicode destination is not UTF-16BE.");var bytes=new byte[clean.Length/2];for(var i=0;i<bytes.Length;i++)bytes[i]=Convert.ToByte(clean.Substring(i*2,2),16);return Encoding.BigEndianUnicode.GetString(bytes);}
        static bool IsHex(string token)=>token.StartsWith('<');
        string HexBody(string token)=>token[1..^1];
        while(at<tokens.Count)
        {
            if(tokens[at]=="beginbfchar")
            {
                at++;while(at<tokens.Count&&tokens[at]!="endbfchar"){if(at+1>=tokens.Count||!IsHex(tokens[at])||!IsHex(tokens[at+1]))throw new InvalidDataException("PDF bfchar entry is malformed.");map[Code(HexBody(tokens[at]))]=Unicode(HexBody(tokens[at+1]));at+=2;}at++;
            }
            else if(tokens[at]=="beginbfrange")
            {
                at++;while(at<tokens.Count&&tokens[at]!="endbfrange")
                {
                    if(at+2>=tokens.Count||!IsHex(tokens[at])||!IsHex(tokens[at+1]))throw new InvalidDataException("PDF bfrange entry is malformed.");
                    var start=Code(HexBody(tokens[at]));var end=Code(HexBody(tokens[at+1]));at+=2;
                    if(at<tokens.Count&&tokens[at]=="[")
                    {
                        at++;var destinations=new List<string>();while(at<tokens.Count&&tokens[at]!="]"){if(!IsHex(tokens[at]))throw new InvalidDataException("PDF bfrange array entry is malformed.");destinations.Add(Unicode(HexBody(tokens[at])));at++;}if(at>=tokens.Count||tokens[at]!="]")throw new InvalidDataException("PDF bfrange array is unterminated.");at++;
                        if(destinations.Count!=end-start+1)throw new InvalidDataException("PDF bfrange array count differs from range.");for(var code=start;code<=end;code++)map[code]=destinations[code-start];
                    }
                    else
                    {
                        if(at>=tokens.Count||!IsHex(tokens[at]))throw new InvalidDataException("PDF bfrange destination is malformed.");var destination=Unicode(HexBody(tokens[at]));at++;var units=destination.ToCharArray();if(units.Length!=1)throw new InvalidDataException("PDF bfrange destination must be one UTF-16 code unit.");for(var code=start;code<=end;code++)map[code]=((char)(units[0]+(code-start))).ToString();
                    }
                }
                at++;
            }
            else at++;
        }
        if(map.Count==0)throw new InvalidDataException("PDF ToUnicode CMap contains no mappings.");
        return map;
    }
}
