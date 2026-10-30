using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class FifthTests
{
    public static readonly (string Name,Action Run)[] Cases=
    [
        ("PDF contains real vector font programs Unicode maps paths and small images", VectorPdf),
        ("font Unicode notices retain audited copyright and license with bounded malformed names", FontNames),
        ("PDF rejects excessive document aliases before loading their parts", DocumentLimit),
        ("PDF classic xref offsets point at every exact object and have a valid trailer", Xref),
        ("PDF exports all OFD documents and supports an explicit document selection", MultipleDocuments),
        ("PDF failures leave stream and existing targets unchanged and retain ownership", AtomicFailure),
        ("PDF rejects signatures annotations actions unknown objects and properties", Unsupported),
        ("PDF rejects missing fonts no-subsetting flags and unsupported glyph mappings", FontFailures),
        ("PDF applies ApplicationBox and preserves bounded content and bleed hints", PageArea),
        ("PDF preserves tiny supported numbers and rejects underflow or degenerate pages", Numbers),
        ("quadratic and degenerate arc conversion preserves exact endpoints", Geometry),
        ("elliptical arc cubics stay within declared radial tolerance and sweep direction", Arc),
        ("PDF encodes over255 Unicode mappings without duplicating the same glyph program", FontShards),
        ("PNG RGBA encoding preserves alpha for isolated PDF image mask forms", Alpha),
        ("PDF clip union intersection curves and text are real transparency groups", Clips),
        ("PDF supports stroke caps joins dashes and preserves typed writer parameters", Strokes),
        ("JPEG structural reader rejects missing tables empty scans truncated and unsafe metadata", JpegBounds),
        ("encoded-image registration is bounded explicit and clones caller bytes", EncodedImages)
    ];
    private static OfdReader Open(FixedDocumentBuilder writer,Func<string,byte[],byte[]>? mutate=null)
    {
        using var stream=new MemoryStream();writer.Write(stream);stream.Position=0;
        if(mutate==null)return OfdReader.Open(stream);
        var package=new OfdPackageBuilder();using(var zip=new ZipArchive(stream,ZipArchiveMode.Read,true))foreach(var entry in zip.Entries){using var input=entry.Open();using var bytes=new MemoryStream();input.CopyTo(bytes);package.AddPart(entry.FullName,mutate(entry.FullName,bytes.ToArray()));}
        return Open(package);
    }
    private static OfdReader Open(OfdPackageBuilder package){using var bytes=new MemoryStream();package.Write(bytes);bytes.Position=0;return OfdReader.Open(bytes);}
    private static string Raw(byte[] bytes)=>Encoding.Latin1.GetString(bytes);
    private static IEnumerable<string> Streams(byte[] pdf)
    {
        var raw=Raw(pdf);
        foreach(Match m in Regex.Matches(raw,@"\d+ 0 obj\n<< ([^\n]*) /Length (\d+) >>\nstream\n"))
        {
            var length=int.Parse(m.Groups[2].Value,System.Globalization.CultureInfo.InvariantCulture);var data=pdf.AsSpan(m.Index+m.Length,length).ToArray();
            if(m.Groups[1].Value.Contains("/FlateDecode",StringComparison.Ordinal)){using var input=new MemoryStream(data);using var z=new ZLibStream(input,CompressionMode.Decompress);using var output=new MemoryStream();z.CopyTo(output);data=output.ToArray();}
            yield return Raw(data);
        }
    }
    private static FixedDocumentBuilder Basic(byte[]? font=null)
    {
        var d=new FixedDocumentBuilder(new DocumentInfo("pdf-test",Title:"Safe >> /OpenAction title"));var f=d.AddEmbeddedFont("Own test",font??SyntheticFont.Create());d.AddPage().AddText("AB",new Box(10,10,100,20),f,5);return d;
    }
    private static void VectorPdf()
    {
        using var reader=Open(FourthTests.Document());var pdf=PdfExporter.Build(reader);Equal(true,Raw(pdf).StartsWith("%PDF-1.7",StringComparison.Ordinal));Equal(true,Raw(pdf).Contains("/Subtype /Type3",StringComparison.Ordinal));Equal(true,Streams(pdf).Any(s=>s.Contains("<4E2D>",StringComparison.Ordinal)));Equal(true,Streams(pdf).Any(s=>s.Contains("<006600660069>",StringComparison.Ordinal)));Equal(true,Streams(pdf).Any(s=>s.Contains(" TJ",StringComparison.Ordinal)));Equal(true,Streams(pdf).Any(s=>s.Contains(" d0",StringComparison.Ordinal)));
        var directory=ThirdTests.AssetDirectory;Directory.CreateDirectory(directory);File.WriteAllBytes(Path.Combine(directory,"drawing.pdf"),pdf);
    }
    private static void FontNames()
    {
        var f=Ofdrw.Font.SfntFont.Load(FourthTests.CjkBytes);Equal("Ofdrw Test CJK",f.GetUnicodeName(1));Equal(true,f.GetUnicodeName(0)!.Contains("Adobe",StringComparison.Ordinal));Equal(true,f.GetUnicodeName(13)!.Contains("SIL Open Font License",StringComparison.Ordinal));
        var bad=FourthTests.WithTable(SyntheticFont.Create(),"name",[0,0,255,255,0,0]);Throws<InvalidDataException>(()=>Ofdrw.Font.SfntFont.Load(bad).GetUnicodeName(1));using var reader=Open(Basic(bad));Throws<InvalidDataException>(()=>PdfExporter.Build(reader));
    }
    private static void DocumentLimit()
    {
        var package=new OfdPackageBuilder().AddXml("OFD.xml",new OfdRoot(Enumerable.Range(0,129).Select(i=>new DocumentBody(new DocumentInfo(i.ToString(System.Globalization.CultureInfo.InvariantCulture)),"unread.xml"))).ToXml());
        using var reader=Open(package);Throws<InvalidDataException>(()=>PdfExporter.Build(reader));
    }
    private static void Xref()
    {
        using var reader=Open(Basic());var pdf=PdfExporter.Build(reader);var raw=Raw(pdf);var match=Regex.Match(raw,@"startxref\n(\d+)\n%%EOF");Equal(true,match.Success);var xref=int.Parse(match.Groups[1].Value);Equal(true,raw.AsSpan(xref).StartsWith("xref\n"));var lines=raw[xref..].Split('\n');var count=int.Parse(lines[1].Split(' ')[1]);
        for(var id=1;id<count;id++){var offset=int.Parse(lines[id+2][..10]);Equal(true,raw.AsSpan(offset).StartsWith($"{id} 0 obj\n"));}Equal(true,raw.Contains("/Root 1 0 R",StringComparison.Ordinal));
    }
    private static void MultipleDocuments()
    {
        var package=new OfdPackageBuilder().AddXml("OFD.xml",new OfdRoot([new(new DocumentInfo("a",Title:"A"),"D0.xml"),new(new DocumentInfo("b",Title:"B"),"D1.xml")]).ToXml())
            .AddXml("R.xml",OfdResources.CreateFonts([new(new OfdId(4),"Own",FontFile:"F.ttf")],".")).AddPart("F.ttf",SyntheticFont.Create());
        for(var i=0;i<2;i++)package.AddXml($"D{i}.xml",new OfdDocument(4,Box.A4,[new(new OfdId(1),$"P{i}.xml")],["R.xml"]).ToXml()).AddXml($"P{i}.xml",OfdPage.Create(new OfdId(2),[new(new OfdId(3),new Box(1,1,100,10),new OfdId(4),4,[new(i==0?"A":"B",0,4)])]).ToXml());
        using var reader=Open(package);Equal(true,Raw(PdfExporter.Build(reader)).Contains("/Count 2",StringComparison.Ordinal));Equal(true,Raw(PdfExporter.Build(reader,1)).Contains("/Count 1",StringComparison.Ordinal));Throws<ArgumentOutOfRangeException>(()=>PdfExporter.Build(reader,2));
    }
    private static void AtomicFailure()
    {
        var d=Basic();d.AddPage().AddText("Missing",Box.A4,d.AddFont("No fallback"),4);using var reader=Open(d);using var output=new MemoryStream();output.Write([1,2,3]);Throws<NotSupportedException>(()=>PdfExporter.Write(reader,output));Equal(true,output.ToArray().SequenceEqual(new byte[]{1,2,3}));Equal(true,output.CanWrite);
        var dir=Path.Combine(ThirdTests.AssetDirectory,"pdf-atomic");Directory.CreateDirectory(dir);var existing=Path.Combine(dir,"existing.pdf");File.WriteAllBytes(existing,[9]);Throws<IOException>(()=>PdfExporter.Write(reader,existing));Equal((byte)9,File.ReadAllBytes(existing)[0]);var target=Path.Combine(dir,"absent.pdf");Throws<NotSupportedException>(()=>PdfExporter.Write(reader,target));Equal(false,File.Exists(target));Equal(0,Directory.GetFiles(dir,"*.tmp").Length);
    }
    private static void Unsupported()
    {
        foreach(var part in new[]{"OFD.xml","Doc_0/Document.xml","Doc_0/Pages/Page_0/Content.xml"})
        {
            using var changed=RootMutation(Basic(),part,root=>root.Add(OfdXml.Element(part=="OFD.xml"?"Unknown":part.EndsWith("Document.xml",StringComparison.Ordinal)?"Annotations":"Actions")));
            Throws<NotSupportedException>(()=>PdfExporter.Build(changed));
        }
        using var unknown=RootMutation(Basic(),"Doc_0/Pages/Page_0/Content.xml",root=>root.Descendants(OfdXml.Namespace+"TextObject").Single().SetAttributeValue("ReadDirection",45));Throws<NotSupportedException>(()=>PdfExporter.Build(unknown));
        var parameters=Basic();var param=parameters.AddDrawingParameters(lineWidth:1);parameters.AddPage().AddPath(PathData.Parse("M 0 0 L 2 2"),Box.A4,style:new(DrawParameter:param));
        using var unknownParameter=RootMutation(parameters,"Doc_0/PublicRes.xml",root=>root.Descendants(OfdXml.Namespace+"DrawParam").Single().SetAttributeValue("FutureStyle",1));Throws<NotSupportedException>(()=>PdfExporter.Build(unknownParameter));
        using var signed=RootMutation(Basic(),"OFD.xml",root=>root.Element(OfdXml.Namespace+"DocBody")!.Add(OfdXml.Element("Signatures","S.xml")));Throws<NotSupportedException>(()=>PdfExporter.Build(signed));
    }
    private static OfdReader RootMutation(FixedDocumentBuilder d,string part,Action<XElement> change)=>Open(d,(path,bytes)=>{if(path!=part)return bytes;var doc=OfdXml.Parse(Encoding.UTF8.GetString(bytes));change(doc.Root!);return OfdXml.Serialize(doc);});
    private static void FontFailures()
    {
        using(var r=Open(Basic(SyntheticFont.Create(embeddingFlags:256))))Throws<NotSupportedException>(()=>PdfExporter.Build(r));
        foreach(var tag in new[]{"COLR","SVG ","CBDT","sbix"}){using var r=Open(Basic(FourthTests.WithTable(SyntheticFont.Create(),tag,[0])));Throws<NotSupportedException>(()=>PdfExporter.Build(r));}
        using var bad=RootMutation(Basic(),"Doc_0/Pages/Page_0/Content.xml",root=>root.Descendants(OfdXml.Namespace+"TextObject").Single().Add(OfdXml.Element("CGTransform",new XAttribute("CodePosition",0),new XAttribute("GlyphCount",2),OfdXml.Element("Glyphs","1 2"))));Throws<NotSupportedException>(()=>PdfExporter.Build(bad));
    }
    private static void PageArea()
    {
        using var application=RootMutation(Basic(),"Doc_0/Document.xml",root=>root.Descendants(OfdXml.Namespace+"PageArea").Single().Add(OfdXml.Element("ApplicationBox","1 2 30 40")));Equal(true,Streams(PdfExporter.Build(application)).Any(s=>s.Contains("1 2 30 40 re W n",StringComparison.Ordinal)));
        foreach(var kind in new[]{"ContentBox","BleedBox"})
        {
            using var reader=RootMutation(Basic(),"Doc_0/Document.xml",root=>root.Descendants(OfdXml.Namespace+"PageArea").Single().Add(OfdXml.Element(kind,"1 2 30 40")));Equal(true,Raw(PdfExporter.Build(reader)).Contains(kind=="ContentBox"?"/ArtBox":"/BleedBox",StringComparison.Ordinal));
            using var outside=RootMutation(Basic(),"Doc_0/Document.xml",root=>root.Descendants(OfdXml.Namespace+"PageArea").Single().Add(OfdXml.Element(kind,"3000 0 30 40")));Throws<NotSupportedException>(()=>PdfExporter.Build(outside));
        }
    }
    private static void Numbers()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new Box(0,0,1e-25,1));d.AddPage();using(var r=Open(d))Throws<NotSupportedException>(()=>PdfExporter.Build(r));
        var tiny=Basic();tiny.AddPage().AddPath(PathData.Parse("M 0 0 L 1 1"),Box.A4,style:new(Transform:new(1,1e-18,0,1,0,0)));using(var r=Open(tiny))Equal(true,Streams(PdfExporter.Build(r)).Any(s=>s.Contains("0.000000000000000001",StringComparison.Ordinal)));
        var under=Basic();under.AddPage().AddPath(PathData.Parse("M 0 0 L 1 1"),Box.A4,style:new(Transform:new(1,1e-100,0,1,0,0)));using(var r=Open(under))Throws<NotSupportedException>(()=>PdfExporter.Build(r));
    }
    private static void Geometry()
    {
        var q=PathGeometry.ToCubics(PathData.Parse("M 0 0 Q 6 6 12 0"));Equal(true,q.Commands[1].Operands.SequenceEqual(new double[]{4,4,8,4,12,0}));
        Equal("L",PathGeometry.ToCubics(PathData.Parse("M 0 0 A 0 2 0 0 1 3 4")).Commands[1].Operator);Equal(1,PathGeometry.ToCubics(PathData.Parse("M 1 1 A 5 5 0 1 1 1 1")).Commands.Count);
    }
    private static void Arc()
    {
        foreach(var sweep in new[]{0,1})
        {
            var path=PathGeometry.ToCubics(PathData.Parse($"M 10 0 A 10 10 0 0 {sweep} -10 0 A 10 10 0 0 {sweep} 10 0 C"));Equal(8,path.Commands.Count(c=>c.Operator=="B"));var x=10d;var y=0d;
            foreach(var command in path.Commands.Where(c=>c.Operator=="B")){var v=command.Operands;for(var i=0;i<=20;i++){var t=i/20d;var s=1-t;var px=s*s*s*x+3*s*s*t*v[0]+3*s*t*t*v[2]+t*t*t*v[4];var py=s*s*s*y+3*s*s*t*v[1]+3*s*t*t*v[3]+t*t*t*v[5];Equal(true,Math.Abs(Math.Sqrt(px*px+py*py)/10-1)<5e-6);}x=v[4];y=v[5];}Equal(10d,x);Equal(0d,y);
        }
    }
    private static void FontShards()
    {
        var d=Basic();using var reader=RootMutation(d,"Doc_0/Pages/Page_0/Content.xml",root=>
        {
            var t=root.Descendants(OfdXml.Namespace+"TextObject").Single();t.Elements(OfdXml.Namespace+"TextCode").Remove();t.SetAttributeValue("Size",1);t.SetAttributeValue("Boundary","10 10 180 20");var text=string.Concat(Enumerable.Range(0,260).Select(i=>char.ConvertFromUtf32(0x3400+i)));t.Add(OfdXml.Element("TextCode",new XAttribute("X",0),new XAttribute("Y",5),new XAttribute("DeltaX","g 259 0.6"),text));
            for(var i=0;i<260;i++)t.Add(OfdXml.Element("CGTransform",new XAttribute("CodePosition",i),OfdXml.Element("Glyphs",1)));
        });var pdf=PdfExporter.Build(reader);Equal(2,Regex.Matches(Raw(pdf),"/Subtype /Type3").Count);Equal(1,Streams(pdf).Count(s=>s.Contains(" d0",StringComparison.Ordinal)));
        Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"font-shards.pdf"),pdf);
    }
    private static void Alpha()
    {
        var data=PngEncoder.EncodeRgba(2,1,[255,0,0,128,0,255,0,128]);Equal((byte)6,data[25]);var d=new FixedDocumentBuilder(defaultPageBox:new Box(0,0,20,10));var id=d.AddEncodedImage(data,"PNG");d.AddPage().AddImage(id,new Box(0,0,20,10),new(Alpha:128,Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 10 0 L 10 10 L 0 10 C"))));using var r=Open(d);var pdf=PdfExporter.Build(r);Equal(true,Raw(pdf).Contains("/SMask",StringComparison.Ordinal));Equal(true,Raw(pdf).Contains("/Group << /S /Transparency /CS /DeviceRGB",StringComparison.Ordinal));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"alpha-clip.pdf"),pdf);
    }
    private static void Clips()
    {
        var d=Basic();var path=PathData.Parse("M 0 5 A 5 5 0 0 1 10 5 A 5 5 0 0 1 0 5 C");var clips=ClipSet.Polygon(path);var root=clips.ToXml();root.Element(OfdXml.Namespace+"Clip")!.Add(ClipSet.Polygon(path,new(1,0,0,1,5,0)).ToXml().Element(OfdXml.Namespace+"Clip")!.Element(OfdXml.Namespace+"Area"));d.AddPage().AddPath(path,new Box(20,20,20,20),stroke:false,fill:true,fillColor:new(255,0,0),style:new(Clips:new(root)));using var r=Open(d);Equal(true,Raw(PdfExporter.Build(r)).Contains("/SMask << /S /Alpha",StringComparison.Ordinal));
    }
    private static void Strokes()
    {
        var d=new FixedDocumentBuilder();var p=d.AddDrawingParameters(lineWidth:1,cap:"Round",join:"Bevel",dashPattern:[3,2],dashOffset:-1,miterLimit:4);d.AddPage().AddPath(PathData.Parse("M 0 0 L 20 10"),Box.A4,style:new(DrawParameter:p));using var r=Open(d);Equal(true,Streams(PdfExporter.Build(r)).Any(s=>s.Contains("1 w 1 J 2 j 4 M [3 2] 4 d",StringComparison.Ordinal)));Throws<ArgumentException>(()=>d.AddDrawingParameters(dashPattern:[0,0]));Throws<ArgumentException>(()=>d.AddDrawingParameters(cap:"Invalid"));
    }
    private static void JpegBounds()
    {
        foreach(var data in new[]{new byte[]{255,216,255,217},new byte[]{255,216,255,192,0,20,8},new byte[]{255,216,255,192,0,11,8,0,1,0,1,1,1,17,0,255,218,0,8,1,1,0,0,63,0,255,217}})Throws<InvalidDataException>(()=>JpegImageInfo.Read(data));
    }
    private static void EncodedImages()
    {
        var d=new FixedDocumentBuilder();Throws<NotSupportedException>(()=>d.AddEncodedImage([1,2,3],"WEBP"));Throws<InvalidDataException>(()=>d.AddEncodedImage([1,2,3],"TIFF"));Throws<InvalidDataException>(()=>d.AddEncodedImage([1,2,3],"PNG"));var png=PngEncoder.EncodeRgb(1,1,[1,2,3]);var clone=(byte[])png.Clone();var id=d.AddEncodedImage(png,"PNG");png[0]=0;d.AddPage().AddImage(id,Box.A4);using var r=Open(d);Equal(true,r.GetResources().ReadImageData(id).SequenceEqual(clone));
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
