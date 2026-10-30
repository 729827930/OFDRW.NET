using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class SixtySecondTests
{
    internal static readonly (string Name,Action Run)[] Cases=
    [
        ("CharDirection matches Java exact quarter-turn and ASCII trim-empty semantics",Lexical),
        ("CharDirection font Y inversion HScale and clockwise matrices are exact",Matrices),
        ("CharDirection read write snapshot and zero JSON compatibility remain explicit",Model),
        ("direction writer invalid choices preserve page IDs and original zero bytes",Atomic),
        ("rotated glyph rendering equals independently rotated ordinary object controls",Pixels),
        ("rotated text replacement checks actual glyph hull before mutating source",Replacement),
        ("rotated text source baselines do not rotate and share existing extraction budgets",Baselines),
        ("rotated templates nested vectors and page edit merge retain identity and Unicode",Composition),
        ("PDF oriented glyph variants share finite group budgets and fail without partial writes",GlyphFonts)
    ];
    private static void Lexical()
    {foreach(var s in new string?[]{null,""," ","\t\r\n","\u0000\u001f"})Eq(0,TextOrientation.Parse(s));foreach(var a in new[]{0,90,180,270})Eq(a,TextOrientation.Parse(a.ToString()));foreach(var s in new[]{"45","360","-90","90.0"," 90 ","+90","\u00a0","\u3000","\ud800"})Throws(()=>TextOrientation.Parse(s));}
    private static void Matrices()
    {var origin=new Point(10,20);var values=new[]{new Point(11,17),new Point(13,21),new Point(9,23),new Point(7,19)};var i=0;foreach(var a in new[]{0,90,180,270})Eq(values[i++],TextOrientation.GlyphMatrix(a,1,.5,origin).Transform(new(2,3)));Throws(()=>TextOrientation.GlyphMatrix(45,1,1,origin));Throws(()=>TextOrientation.GlyphMatrix(0,0,1,origin));}
    private static OfdReader Open(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static FixedDocumentBuilder Builder()=>new(new("owned-direction62"),new(0,0,50,40));
    private static OfdPackageBuilder Source(int angle,bool control=false)
    {var d=Builder();var f=d.AddEmbeddedFont("Owned",SyntheticFont.Create());var p=d.AddPage();if(!control)p.AddOrientedText("AB",new(0,0,50,40),f,10,angle,15,15,advances:[15],horizontalScale:.5);else{var rotation=angle switch{0=>new AffineMatrix(1,0,0,1,0,0),90=>new(0,1,-1,0,0,0),180=>new(-1,0,0,-1,0,0),_=>new(0,-1,1,0,0,0)};p.AddText("A",new(0,0,50,40),f,10,0,0,style:new(Transform:rotation.Then(new(1,0,0,1,15,15))),horizontalScale:.5);p.AddText("B",new(0,0,50,40),f,10,0,0,style:new(Transform:rotation.Then(new(1,0,0,1,30,15))),horizontalScale:.5);}return d.BuildPackage();}
    private static void Model()
    {using var r=Open(Source(90));Eq(90,r.GetPage(1).TextObjects.Single().CharDirection);var xml=r.GetPage(1).ToXml();xml.Descendants(OfdXml.Namespace+"TextObject").Single().SetAttributeValue("CharDirection",270);Eq(90,r.GetPage(1).TextObjects.Single().CharDirection);using var zero=Open(Source(0));Eq(false,System.Text.Json.JsonSerializer.Serialize(zero.GetPage(1).TextObjects).Contains("CharDirection"));Eq(false,zero.GetPage(1).ToXml().Descendants(OfdXml.Namespace+"TextObject").Single().Attributes().Any(a=>a.Name.LocalName=="CharDirection"));}
    private static void Atomic()
    {var d=Builder();var f=d.AddEmbeddedFont("Owned",SyntheticFont.Create());var p=d.AddPage();Throws(()=>p.AddOrientedText("A",new(0,0,50,40),f,5,45));p.AddText("A",new(0,0,50,40),f,5);using var r=Open(d.BuildPackage());var plain=Builder();var pf=plain.AddEmbeddedFont("Owned",SyntheticFont.Create());plain.AddPage().AddText("A",new(0,0,50,40),pf,5);using var c=Open(plain.BuildPackage());Eq(r.GetPage(1).TextObjects.Single().Id,c.GetPage(1).TextObjects.Single().Id);Eq(true,PdfExporter.Build(r).SequenceEqual(PdfExporter.Build(c)));}
    private static void Pixels()
    {foreach(var a in new[]{0,90,180,270}){using var r=Open(Source(a));using var c=Open(Source(a,true));Eq(true,PageRasterizer.Render(r,1,100,80).SequenceEqual(PageRasterizer.Render(c,1,100,80)));Eq(true,PdfExporter.Build(r).Length>100);}}
    private static void Replacement()
    {foreach(var a in new[]{90,180,270}){using var r=Open(Source(a));var id=r.GetPage(1).TextObjects.Single().Id;var edit=new OfdEditor(r,modificationDate:new(2026,10,30));edit.ReplaceText(1,id,"BA");using var outp=Open(edit.Build());Eq(a,outp.GetPage(1).TextObjects.Single().CharDirection);Eq("BA",string.Concat(outp.GetPageText(1)));_ = PageRasterizer.Render(outp,1,100,80);_ = PdfExporter.Build(outp);Throws(()=>edit.ReplaceText(1,id,new string('A',100)));}}
    private static void Baselines()
    {using var r=Open(Source(270));var hits=r.GetPageTextInRegion(1,new(14,14,2,2));Eq("A",hits.Single().Text);Eq(new Point(15,15),hits.Single().Characters.Single().Baseline);Throws(()=>r.GetPageTextInRegion(1,new(0,0,50,40),limits:new(MaxScalars:1)));}
    private static void Composition()
    {var d=Builder();var f=d.AddEmbeddedFont("Owned",SyntheticFont.Create());var t=d.AddTemplate();t.AddBlock(b=>b.AddOrientedText("A",new(0,0,50,40),f,5,90,15,15));var v=d.AddComposite(20,20,b=>b.AddOrientedText("B",new(0,0,20,20),f,5,180,5,5));d.AddPage().UseTemplate(t.Id).AddComposite(v,new(20,10,20,20));using var r=Open(d.BuildPackage());using var edit=Open(new OfdEditor(r,modificationDate:new(2026,10,30)).DuplicatePage(1,2).RotatePage(2,90).Build());using var merge=Open(OfdMerger.Build([new(r),new(edit)]));Eq(3,merge.GetPageCount());for(var p=1;p<=3;p++){_ = PageRasterizer.Render(merge,p,100,80);}_ = PdfExporter.Build(merge);Eq("AB",string.Concat(merge.GetPageTextInRegion(1,new(0,0,50,40),includeTemplatesAndComposites:true).Select(h=>h.Text)));}
    private static void GlyphFonts()
    {
        OfdPackageBuilder Make(int count){var d=Builder();var f=d.AddEmbeddedFont("Owned",SyntheticFont.Create());var p=d.AddPage();for(var i=0;i<count;i++)p.AddOrientedText("A",new(0,0,50,40),f,2,90,10,10,horizontalScale:.5+i*.001);return d.BuildPackage();}
        using var accepted=Open(Make(254));Eq(true,PdfExporter.Build(accepted).Length>100);
        using var refused=Open(Make(256));using var output=new MemoryStream();output.WriteByte(42);Throws(()=>PdfExporter.Write(refused,output));Eq(true,output.ToArray().SequenceEqual(new byte[]{42}));
    }
    private static void Eq<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a},actual {b}");}
    private static void Throws(Action f){try{f();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException){return;}throw new Exception("Expected direction refusal.");}
}
