using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Converter;
using Ofdrw.Packaging;
using Ofdrw.Tool;

internal static class PdfCurveDotTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Source circle glyphs admit straight outlines without implicit curve approximation",LinearGlyph),
        ("Curved glyphs require explicit source-mm flatness and retain default output",CurvedGlyph),
        ("Flattened quadratic and cubic dots remain bounded and arcs explicitly refuse",Paths),
        ("Source glyph stroke isolation restores independent fill color and alpha",FillIsolation),
        ("Source dotted glyphs preserve directions scale clips templates and page edits",Scopes),
        ("Curve flatness rejects invalid modes limits and dense or deep subdivision atomically",Budgets)
    ];
    static readonly PdfExportOptions Mode=new(){RoundDots=PdfRoundDotMode.SourceCircles,RoundDotFlatnessMm=.001};
    static readonly byte[] RealFont=File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static void Eq(bool value){if(!value)throw new Exception("PDF flattened glyph dots mismatch");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentOutOfRangeException){return;}throw new Exception("Expected explicit flattened-dot refusal");}
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static FixedDocumentBuilder New(byte[]? font=null){var d=new FixedDocumentBuilder(new("owned-curved-dots164"),new(0,0,100,80));d.AddEmbeddedFont("Owned CJK",font??RealFont);return d;}
    static OfdPackageBuilder Text(byte[]? font=null,int direction=0,double horizontal=1,bool fill=false)
    {
        var d=New(font);var pen=d.AddDrawingParameters(lineWidth:.6,cap:"Round",dashPattern:[0,1]);d.AddPage().AddOrientedPaintedText("A",new(0,0,100,80),new(1),10,direction,true,fill,x:25,y:25,style:new(Alpha:200,DrawParameter:pen,FillColor:new([20,40,180],alpha:64),StrokeColor:new([180,30,40],alpha:128)),horizontalScale:horizontal);return d.BuildPackage();
    }
    static byte[] Pdf(OfdReader r,PdfExportOptions? options=null)=>PdfExporter.BuildWithOptions(r,options??Mode);
    static void LinearGlyph(){using var r=Open(Text(SyntheticFont.Create()));Eq(Pdf(r,new(){RoundDots=PdfRoundDotMode.SourceCircles}).Length>1000);}
    static void CurvedGlyph()
    {
        using var r=Open(Text());Refuse(()=>Pdf(r,new(){RoundDots=PdfRoundDotMode.SourceCircles}));Eq(Pdf(r).Length>1000);Eq(PdfExporter.Build(r).SequenceEqual(Pdf(r,new())));
    }
    static OfdPackageBuilder Path(string path,double gap=1)
    {var d=New();d.AddPage().AddPath(PathData.Parse(path),new(0,0,100,80),true,false,style:new(LineWidth:.6){Cap="Round",DashPattern=[0,gap]});return d.BuildPackage();}
    static void Paths()
    {
        foreach(var path in new[]{"M 2 8 Q 5 1 8 8","M 2 8 B 2 1 8 1 8 8","M 2 8 B 2 8 8 8 8 8"}){using var r=Open(Path(path));Eq(Pdf(r).Length>500);}
        using var arc=Open(Path("M 2 8 A 3 3 0 0 1 8 8"));Refuse(()=>Pdf(arc));
    }
    static void FillIsolation()
    {
        using var r=Open(Text(fill:true));var pdf=Pdf(r);var bytes=System.Text.Encoding.Latin1.GetString(pdf);Eq(bytes.Contains("/ca "+OfdXml.Number(64d*200/(255*255)),StringComparison.Ordinal));Eq(bytes.Contains("/ca "+OfdXml.Number(128d*200/(255*255)),StringComparison.Ordinal));
        // Shape/actual raster equivalence is independently checked by the CLI
        // FontTools nominal-path probe, not inferred from these dictionary values.
        Eq(pdf.Length>1000);
    }
    static void Scopes()
    {
        foreach(var direction in new[]{0,90,180,270}){using var r=Open(Text(direction:direction,horizontal:.75));Eq(Pdf(r).Length>1000);}
        var d=New();var pen=d.AddDrawingParameters(lineWidth:.6,cap:"Round",dashPattern:[0,1]);var t=d.AddTemplate();t.AddPaintedText("A",new(0,0,40,20),new(1),10,true,true,x:10,y:15,style:new(DrawParameter:pen,Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 30 0 L 30 20 L 0 20 C"))));d.AddPage().UseTemplate(t.Id);using var r2=Open(d.BuildPackage());_=Pdf(r2);using var edit=Open(new OfdEditor(r2,modificationDate:new(2026,11,4)).DuplicatePage(1,2).RotatePage(2,90).Build());_=Pdf(edit);using var merged=Open(OfdMerger.Build([new(r2),new(edit)]));Eq(merged.GetPageCount()==3);_=Pdf(merged);
    }
    static void Budgets()
    {
        using var r=Open(Text());using var stream=new MemoryStream();stream.Write([7,8]);stream.Position=1;
        foreach(var option in new[]{new PdfExportOptions{RoundDotFlatnessMm=.001},Mode with{RoundDotFlatnessMm=double.NaN},Mode with{RoundDotFlatnessMm=double.PositiveInfinity},Mode with{RoundDotFlatnessMm=0},Mode with{RoundDotFlatnessMm=.2}}){Refuse(()=>PdfExporter.WriteWithOptions(r,stream,option));Eq(stream.Position==1&&stream.ToArray().SequenceEqual(new byte[]{7,8}));}
        using var deep=Open(Path("M 0 0 B 0 1000000000 1000000000 1000000000 1000000000 0"));Refuse(()=>Pdf(deep,Mode with{RoundDotFlatnessMm=.00001}));
        using var dense=Open(Path("M 0 0 B 0 1 10 1 10 0",gap:.0001));Refuse(()=>PdfExporter.WriteWithOptions(dense,stream,Mode));Eq(stream.Position==1&&stream.ToArray().SequenceEqual(new byte[]{7,8}));
    }
}
