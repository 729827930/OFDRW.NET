using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class PdfGlyphIsolationTests
{
    internal static readonly(string,Action)[] Cases=[
        ("PDF opaque and nonopaque reused glyphs keep independent bounded forms and identical original paths",Variants),
        ("PDF glyph isolation preserves searchable and stroked text paths without run grouping",StrokeAndSearch)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static byte[] Build(bool reverse=false,bool stroke=false)
    {
        var d=new FixedDocumentBuilder(new("glyph-isolation149"));var font=d.AddEmbeddedFont("Own explicit",SyntheticFont.Create());var p=d.AddPage();
        void Add(byte colorAlpha,byte objectAlpha)
        {
            p.AddPaintedText("AAA",new(10,10,50,20),font,8,stroke,true,style:new(Alpha:objectAlpha,FillColor:new([20,120,60],alpha:colorAlpha),LineWidth:stroke?.5:0));
        }
        if(reverse){Add(160,127);Add(255,255);}else{Add(255,255);Add(160,127);}Add(255,255);
        using var s=new MemoryStream();d.Write(s);s.Position=0;using var r=OfdReader.Open(s);return PdfExporter.Build(r);
    }
    static (string Dict,string Body)[] Streams(byte[] bytes)
    {
        var raw=Encoding.Latin1.GetString(bytes);var result=new List<(string,string)>();
        foreach(Match m in Regex.Matches(raw,@"\d+ 0 obj\n<< ([^\n]*) /Length (\d+) >>\nstream\n"))
        {
            var b=bytes.AsSpan(m.Index+m.Length,int.Parse(m.Groups[2].Value)).ToArray();
            if(m.Groups[1].Value.Contains("/FlateDecode")){using var input=new MemoryStream(b);using var z=new ZLibStream(input,CompressionMode.Decompress);using var o=new MemoryStream();z.CopyTo(o);b=o.ToArray();}
            result.Add((m.Groups[1].Value,Encoding.Latin1.GetString(b)));
        }
        return result.ToArray();
    }
    static void Variants()
    {
        foreach(var reverse in new[]{false,true})
        {
            var streams=Streams(Build(reverse));var forms=streams.Where(s=>s.Dict.Contains("/Subtype /Form")).ToArray();Eq(2,forms.Length);
            Eq(1,forms.Count(s=>s.Dict.Contains("/Group << /S /Transparency /CS /DeviceRGB /I true /K false >>")));
            Eq(forms[0].Body,forms[1].Body);Eq(true,forms[0].Body.EndsWith("f\n",StringComparison.Ordinal));
            Eq(true,forms.All(s=>s.Dict.Contains("/BBox [20 0 520 700]"))); // Synthetic A bounds are not expanded.
            Eq(9,Regex.Matches(string.Join('\n',streams.Select(s=>s.Body)),@"/Glyph\d+ Do").Count);
            Eq(true,streams.Any(s=>s.Body.Contains("BT 3 Tr")&&s.Body.Contains(" TJ")));
        }
    }
    static void StrokeAndSearch()
    {
        var streams=Streams(Build(stroke:true));Eq(0,streams.Count(s=>s.Dict.Contains("/Subtype /Form")));
        Eq(true,streams.Any(s=>s.Body.Contains("BT 3 Tr")&&s.Body.Contains(" TJ")));
        Eq(true,streams.Any(s=>s.Body.Contains("\nS\n")&&s.Body.Contains("\nf\n")));
        Eq(1,streams.Count(s=>s.Body.StartsWith("600 0 d0",StringComparison.Ordinal)));
    }
}
