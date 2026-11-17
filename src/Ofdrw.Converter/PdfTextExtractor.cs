using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Ofdrw.Converter;

public sealed record PdfTextLimits(int MaxPages=4096,int MaxBlocks=100000,int MaxCharacters=1000000,int MaxContentBytes=64*1024*1024);

public sealed record PdfTextPage(int PageNumber,IReadOnlyList<string> Blocks);

/// <summary>Bounded PDF text extraction for simple fonts: Type1/TrueType/MMType1 with WinAnsi fallback
/// or single-byte ToUnicode CMaps, and Type0 fonts with a ToUnicode CMap. Type3/unsupported encodings,
/// missing ToUnicode for Type0, malformed CMaps and unsupported filters refuse. No layout reconstruction,
/// No OFD writing and no external PDF interoperability claim.</summary>
public sealed record PdfTextResult(int PageCount,bool TextExtractionSupported,IReadOnlyList<PdfTextPage> Pages);

public static class PdfTextExtractor
{
    public static PdfTextResult Extract(ReadOnlySpan<byte> pdf,PdfTextLimits? limits=null)
    {
        limits??=new();if(limits.MaxPages<1||limits.MaxBlocks<1||limits.MaxCharacters<1||limits.MaxContentBytes<1)throw new ArgumentOutOfRangeException(nameof(limits));
        var reader=PdfInput.OpenReader(pdf,new(),out var pages);var result=pages.Select((page,index)=>ExtractPage(reader,page,index+1,limits)).ToArray();
        return new(result.Length,true,Array.AsReadOnly(result));
    }

    private sealed record FontInfo(string Type, IReadOnlyDictionary<int,string>? ToUnicode, int CodeSize);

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

    internal sealed record PdfTextRun(string Text,double X,double Y,double Size);

    internal static IReadOnlyList<PdfTextRun> Layout(PdfReader reader,PdfDict page,PdfTextLimits limits,bool allowGraphicsOperators=false)
    {
        var fonts=reader.ResourceFonts(page);var cache=new Dictionary<string,FontInfo>(StringComparer.Ordinal);var runs=new List<PdfTextRun>();var content=reader.ReadDecodedContent(page);
        if(content.Length>limits.MaxContentBytes)throw new InvalidDataException("PDF text content byte limit exceeded.");
        var currentFont=default(FontInfo);var lastName=default(string);var lastString=default(byte[]);var lastArray=default(List<byte[]>);var array=default(List<byte[]>);var numbers=new List<double>();
        var lineX=0d;var lineY=0d;var a=1d;var d=1d;var size=0d;var leading=0d;
        void Emit()
        {
            if(currentFont is null||lastString is null)throw new InvalidDataException("PDF text operator lacks font or string.");
            var text=Map(reader,currentFont,lastString);if(text.Length==0)return;if(runs.Count+1>limits.MaxBlocks)throw new InvalidDataException("PDF text run limit exceeded.");
            var scale=Math.Max(Math.Abs(a),Math.Abs(d));if(scale<=0||size<=0)throw new InvalidDataException("PDF text matrix/size is invalid.");runs.Add(new(text,lineX,lineY,size*scale));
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
                var cursor=new Cursor(content,at);var token=cursor.ReadNumberToken();at=cursor.Position;numbers.Add(double.Parse(token,CultureInfo.InvariantCulture));continue;
            }
            if(char.IsLetter((char)b)||b is (byte)'\'' or (byte)'"')
            {
                var op=ReadOperator(content,ref at);
                switch(op)
                {
                    case "BT":lineX=lineY=0;a=d=1;numbers.Clear();break;
                    case "Tf":if(lastName is null||numbers.Count<1)throw new InvalidDataException("PDF Tf is malformed.");size=numbers[^1];if(currentFont is null||!cache.TryGetValue(lastName,out currentFont)){if(fonts is null||!fonts.TryGetValue(lastName,out var fontObj))throw new InvalidDataException("PDF content references an undeclared font: "+lastName);var dict=reader.Resolve(fontObj) as PdfDict??throw new InvalidDataException("PDF font resource is not a dictionary.");currentFont=ParseFont(reader,dict);cache[lastName]=currentFont;}break;
                    case "Td":case "TD":if(numbers.Count<2)throw new InvalidDataException("PDF Td is malformed.");lineX+=numbers[0]*a;lineY+=numbers[1]*d;if(op=="TD")leading=-numbers[1];break;
                    case "TL":if(numbers.Count<1)throw new InvalidDataException("PDF TL is malformed.");leading=numbers[^1];break;
                    case "Tm":if(numbers.Count<6)throw new InvalidDataException("PDF Tm is malformed.");if(numbers[1]!=0||numbers[2]!=0)throw new NotSupportedException("Rotated/sheared PDF text matrices are unsupported.");a=numbers[0];d=numbers[3];lineX=numbers[4];lineY=numbers[5];break;
                    case "T*":lineY-=leading;break;
                    case "Tj":Emit();break;
                    case "TJ":if(lastArray is null)throw new InvalidDataException("PDF TJ array is missing.");var joined=new List<byte>();foreach(var part in lastArray)joined.AddRange(part);lastString=joined.ToArray();Emit();break;
                    case "'":lineY-=leading;Emit();break;
                    case "\"":if(numbers.Count<2)throw new InvalidDataException("PDF quote operator is malformed.");lineY-=leading;Emit();break;
                    case "re":case "S":case "s":case "f":case "F":case "f*":case "B":case "B*":case "b":case "b*":case "m":case "l":case "c":case "v":case "y":case "Do":case "cm":
                        if(!allowGraphicsOperators)throw new NotSupportedException("PDF graphics operator is unsupported in this text-only conversion: "+op);
                        break;
                    case "BI":case "sh":case "W":case "W*":throw new NotSupportedException("PDF graphics operator is unsupported in this conversion: "+op);
                }
                numbers.Clear();lastName=null;lastString=null;lastArray=null;continue;
            }
            at++;
        }
        return runs.AsReadOnly();
    }
    private static FontInfo ParseFont(PdfReader reader,PdfDict font)
    {
        var subtype=reader.Resolve(font.TryGetValue("Subtype",out var subtypeObj)?subtypeObj:throw new InvalidDataException("PDF font has no Subtype.")) as PdfName??throw new InvalidDataException("PDF font Subtype is not a name.");
        var type=subtype.Value;var codeSize=type=="Type0"?2:1;
        if(type is not ("Type1" or "TrueType" or "MMType1" or "Type0"))throw new NotSupportedException("PDF font type is unsupported for text extraction: "+type);
        IReadOnlyDictionary<int,string>? toUnicode=null;
        if(font.TryGetValue("ToUnicode",out var cmapObj))
        {
            if(reader.Resolve(cmapObj) is not PdfStream cmapStream)throw new InvalidDataException("PDF ToUnicode is not a stream.");
            toUnicode=ParseCMap(reader.DecodeStream(cmapStream));
        }
        if(type=="Type0"&&toUnicode is null)throw new NotSupportedException("Type0 PDF fonts require a ToUnicode CMap for text extraction.");
        return new(type,toUnicode,codeSize);
    }

    private static string Map(PdfReader reader,FontInfo font,byte[] bytes)
    {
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
