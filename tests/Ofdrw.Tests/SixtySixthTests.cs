using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class SixtySixthTests
{
    internal static readonly(string Name,Action Run)[] Cases=
    [
        ("ReadDirection four-value lexical metadata keeps old glyph orientation separate",Lexical),
        ("positioned writer copies exact two-axis scalar gaps without automatic advances",Writer),
        ("positioned writer invalid fonts text gaps and coordinates preserve next identity",Atomic),
        ("all sixteen reading and character choices retain explicit native positions",Pixels),
        ("reading metadata preserves source anchors and scalar selection budgets",Anchors),
        ("reading text page quarter-turn copy merge retains font XML and Unicode",Composition),
        ("nonzero reading text replacement refuses before mutation and legacy zero remains",Replacement),
        ("absent and ASCII-empty reading direction keep original zero PDF body bytes",Defaults),
        ("reading-frame Type3 variants retain shared font-group and atomic output budgets",FontBudget)
    ];
    private static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdPackageBuilder Copy(OfdReader r){var p=new OfdPackageBuilder();foreach(var n in r.Parts)p.AddPart(n,r.ReadPart(n));return p;}
    private static OfdPackageBuilder Changed(OfdReader r,XDocument xml){var p=new OfdPackageBuilder();foreach(var n in r.Parts)p.AddPart(n,n==r.GetPagePath(1)?OfdXml.Serialize(xml):r.ReadPart(n));return p;}
    private static FixedDocumentBuilder Builder()=>new(new("owned-reading66-unit"),new(0,0,60,50));
    private static OfdReader Source(int reading=90,int character=0,bool includeReading=true)
    {
        var d=Builder();var f=d.AddEmbeddedFont("Owned",SyntheticFont.Create());d.AddPage().AddPositionedText("AB",new(0,0,60,50),f,4,new(20,20),[3],[7],reading,character,horizontalScale:.75);using var r=Open(d.BuildPackage());if(includeReading)return Open(Copy(r));
        var xml=r.GetPage(1).ToXml();xml.Descendants(OfdXml.Namespace+"TextObject").Single().Attribute("ReadDirection")?.Remove();return Open(Changed(r,xml));
    }
    private static void Lexical()
    {
        foreach(var s in new string?[]{null,""," \t\r\n","\0\u001f"})Eq(0,TextOrientation.ParseReading(s));foreach(var a in new[]{0,90,180,270})Eq(a,TextOrientation.ParseReading(a.ToString()));foreach(var s in new[]{"45","360","-90","90.0"," 90 ","+90","\u00a0","\ud800"})Refuse(()=>TextOrientation.ParseReading(s));
        using var r=Source(90,270);var t=r.GetPage(1).TextObjects.Single();Eq(90,t.ReadDirection);Eq(270,t.CharDirection);var xml=r.GetPage(1).ToXml();xml.Descendants(OfdXml.Namespace+"TextObject").Single().SetAttributeValue("ReadDirection",180);Eq(90,t.ReadDirection);using var zero=Source(0);Eq(false,JsonSerializer.Serialize(zero.GetPage(1).TextObjects).Contains("ReadDirection"));
    }
    private static void Writer()
    {
        var d=Builder();var f=d.AddEmbeddedFont("Owned",SyntheticFont.Create());var dx=new[]{-3d};var dy=new[]{7d};d.AddPage().AddPositionedText("AB",new(0,0,60,50),f,4,new(20,20),dx,dy,270,90);dx[0]=999;dy[0]=999;using var r=Open(d.BuildPackage());var t=r.GetPage(1).TextObjects.Single();Eq("-3",t.Codes[0].DeltaX);Eq("7",t.Codes[0].DeltaY);Eq(20d,t.Codes[0].X);Eq(20d,t.Codes[0].Y);Eq(270,t.ReadDirection);
    }
    private static void Atomic()
    {
        var d=Builder();var f=d.AddEmbeddedFont("Owned",SyntheticFont.Create());var p=d.AddPage();
        Refuse(()=>p.AddPositionedText("AB",new(0,0,60,50),f,4,new(20,20),[],[1],90));Refuse(()=>p.AddPositionedText("AB",new(0,0,60,50),f,4,new(20,20),[0],[double.NaN],90));Refuse(()=>p.AddPositionedText("AB",new(0,0,60,50),f,4,new(1e9,20),[1],[1],90));Refuse(()=>p.AddPositionedText("\ud800",new(0,0,60,50),f,4,new(20,20),[],[],90));Refuse(()=>p.AddPositionedText("\u0301",new(0,0,60,50),f,4,new(20,20),[],[],90));Refuse(()=>p.AddPositionedText("AB",new(0,0,60,50),f,4,new(20,20),[0],[1],45));Refuse(()=>p.AddPositionedText("文",new(0,0,60,50),f,4,new(20,20),[],[],90));
        p.AddPositionedText("AB",new(0,0,60,50),f,4,new(20,20),[3],[7],90,horizontalScale:.75);using var r=Open(d.BuildPackage());using var expected=Source();Eq(expected.GetPage(1).TextObjects.Single().Id,r.GetPage(1).TextObjects.Single().Id);Exact(PdfExporter.Build(expected),PdfExporter.Build(r));
        var external=Builder();var installed=external.AddFont("Unresolved");Refuse(()=>external.AddPage().AddPositionedText("A",new(0,0,60,50),installed,4,new(20,20),[],[],90));
    }
    private static void Pixels()
    {foreach(var reading in new[]{0,90,180,270})foreach(var character in new[]{0,90,180,270}){using var actual=Source(reading,character);using var control=Source(reading,character,false);Exact(PageRasterizer.Render(actual,1,120,100),PageRasterizer.Render(control,1,120,100));Exact(PdfExporter.Build(actual),PdfExporter.Build(control));}}
    private static void Anchors()
    {foreach(var reading in new[]{0,90,180,270}){using var r=Source(reading,270);var hit=r.GetPageTextInRegion(1,new(19,19,10,15)).Single();Eq("AB",hit.Text);Eq(new Point(20,20),hit.Characters[0].Baseline);Eq(new Point(23,27),hit.Characters[1].Baseline);Eq("B",r.GetPageTextInRegion(1,new(23,27,1,1)).Single().Text);Refuse(()=>r.GetPageTextInRegion(1,new(0,0,60,50),limits:new(MaxScalars:1)));}}
    private static void Composition()
    {
        using var r=Source(270,180);using var edit=Open(new OfdEditor(r,modificationDate:new(2026,10,30)).DuplicatePage(1,2).RotatePage(2,90).Build());using var merge=Open(OfdMerger.Build([new(r),new(edit)]));Eq(3,merge.GetPageCount());for(var n=1;n<=3;n++){Eq(270,merge.GetPage(n).TextObjects.Single().ReadDirection);Eq("AB",string.Concat(merge.GetPageText(n)));_ = PageRasterizer.Render(merge,n,120,100);}_=PdfExporter.Build(merge);
    }
    private static void Replacement()
    {using var r=Source();var before=Copy(r);Refuse(()=>new OfdEditor(r,modificationDate:new(2026,10,30)).ReplaceText(1,r.GetPage(1).TextObjects.Single().Id,"BA"));using var saved=Open(before);Exact(PdfExporter.Build(r),PdfExporter.Build(saved));using var legacy=Source(0);Refuse(()=>new OfdEditor(legacy).ReplaceText(1,legacy.GetPage(1).TextObjects.Single().Id,"BA"));}
    private static void Defaults()
    {
        using var r=Source(0);var xml=r.GetPage(1).ToXml();xml.Descendants(OfdXml.Namespace+"TextObject").Single().SetAttributeValue("ReadDirection"," \t\r\n");using var empty=Open(Changed(r,xml));Exact(PdfExporter.Build(r),PdfExporter.Build(empty));Eq(0,empty.GetPage(1).TextObjects.Single().ReadDirection);
        xml.Descendants(OfdXml.Namespace+"TextObject").Single().SetAttributeValue("ReadDirection","45");Refuse(()=>{using var invalid=Open(Changed(r,xml));_=invalid.GetPage(1);});
    }
    private static void FontBudget()
    {
        OfdPackageBuilder Make(int n){var d=Builder();var f=d.AddEmbeddedFont("Owned",SyntheticFont.Create());var page=d.AddPage();for(var i=0;i<n;i++)page.AddPositionedText("AA",new(0,0,60,50),f,2,new(10,10),[0],[1],90,horizontalScale:.5+i*.001);return d.BuildPackage();}
        using var accepted=Open(Make(254));_=PdfExporter.Build(accepted);using var refused=Open(Make(256));using var target=new MemoryStream();target.WriteByte(43);Refuse(()=>PdfExporter.Write(refused,target));Exact([43],target.ToArray());
    }
    private static void Refuse(Action f){try{f();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException){return;}throw new Exception("Expected explicit refusal");}
    private static void Eq<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}, actual {b}");}
    private static void Exact(byte[]a,byte[]b){if(!a.SequenceEqual(b))throw new Exception("Original bytes differ");}
}
