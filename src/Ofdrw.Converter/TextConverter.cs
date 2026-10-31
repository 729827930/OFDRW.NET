using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using Ofdrw.Core;
using Ofdrw.Layout;

namespace Ofdrw.Converter;

public sealed record TextConversionOptions(FlowPage? Page=null,double FontSize=3,int MaxInputBytes=1024*1024,int MaxLines=10000);
public sealed record TextConversionResult(FlowResult Flow,IReadOnlyList<string> Encodings,IReadOnlyList<int> LinesPerInput);

/// <summary>Explicit licensed font, bounded Unicode input, one logical CR/LF/CRLF line per paragraph.
/// No platform encoding/font fallback, tab expansion, OCR, or complete Java mutable converter parity.</summary>
public static class TextConverter
{
    public static byte[] ReadInput(Stream source,int maxBytes=1024*1024)
    {
        ArgumentNullException.ThrowIfNull(source);if(maxBytes is<0 or>1024*1024)throw new ArgumentOutOfRangeException(nameof(maxBytes));
        using var output=new MemoryStream();var buffer=new byte[8192];
        while(true){var n=source.Read(buffer,0,(int)Math.Min(buffer.Length,maxBytes-output.Length+1));if(n==0)break;if(n>maxBytes-output.Length)throw new InvalidDataException("Text input byte budget exceeded.");output.Write(buffer,0,n);}return output.ToArray();
    }
    public static TextConversionResult Build(IReadOnlyList<ReadOnlyMemory<byte>> inputs,ReadOnlyMemory<byte> licensedFont,TextConversionOptions? options=null,DocumentInfo? info=null)
    {
        ArgumentNullException.ThrowIfNull(inputs);var o=options??new();var inputCount=inputs.Count;if(inputCount is<1 or>16||o.MaxInputBytes is<1 or>1024*1024||o.MaxLines is<1 or>10000||!double.IsFinite(o.FontSize)||o.FontSize is<.1 or>100)throw new ArgumentException("Invalid text conversion limits/font size.");
        var page=o.Page??new();var flow=new FlowDocument(page,info??new("00000000000000000000000000000000"));
        if(licensedFont.Length is<1 or>16*1024*1024)throw new InvalidDataException("Explicit font byte budget exceeded.");
        var fontSnapshot=licensedFont.ToArray();var lines=new List<string>();var encodings=new List<string>();var counts=new List<int>();long bytes=0;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);hash.AppendData(SHA256.HashData(fontSnapshot));hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new{page,o.FontSize}));
        for(var inputIndex=0;inputIndex<inputCount;inputIndex++)
        {
            var input=inputs[inputIndex];
            if(input.Length>o.MaxInputBytes-bytes)throw new InvalidDataException("Aggregate text input byte budget exceeded before snapshot.");bytes+=input.Length;var owned=input.ToArray();hash.AppendData(Encoding.ASCII.GetBytes(owned.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"));hash.AppendData(owned);
            var(text,encoding)=Decode(owned);encodings.Add(encoding);XmlConvert.VerifyXmlChars(text);if(text.Contains('\t'))throw new NotSupportedException("Plain text tab stops are unsupported; tabs are not silently expanded.");var before=lines.Count;var start=0;
            void Add(int end){if(lines.Count>=o.MaxLines)throw new InvalidDataException("Text logical line budget exceeded.");lines.Add(text[start..end]);}
            for(var i=0;i<text.Length;i++)if(text[i]is '\r'or'\n'){Add(i);if(text[i]=='\r'&&i+1<text.Length&&text[i+1]=='\n')i++;start=i+1;}
            if(start<text.Length)Add(text.Length);counts.Add(lines.Count-before);
        }
        if(lines.Count==0)throw new InvalidDataException("Empty text input has no logical lines; no fake page is generated.");
        if(info==null)flow=new FlowDocument(page,new(Convert.ToHexString(hash.GetHashAndReset())[..32],Creator:"OFDRW.NET Unicode text"));
        var font=flow.AddFont("Caller licensed font",fontSnapshot);foreach(var line in lines)flow.AddParagraph(line,new(font,Size:o.FontSize,After:0));
        return new(flow.Build(),encodings.AsReadOnly(),counts.AsReadOnly());
    }
    private static(string,string) Decode(byte[] bytes)
    {
        var b=bytes.AsSpan();if(b.StartsWith(new byte[]{255,254,0,0})||b.StartsWith(new byte[]{0,0,254,255}))throw new NotSupportedException("UTF32 input is unsupported.");
        if(b.StartsWith(new byte[]{255,254}))return(new UnicodeEncoding(false,false,true).GetString(b[2..]),"UTF16LE-BOM");
        if(b.StartsWith(new byte[]{254,255}))return(new UnicodeEncoding(true,false,true).GetString(b[2..]),"UTF16BE-BOM");
        var bom=b.StartsWith(new byte[]{239,187,191});return(new UTF8Encoding(false,true).GetString(bom?b[3..]:b),bom?"UTF8-BOM":"UTF8");
    }
}
